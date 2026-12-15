using YamanCam.Web.Data;
using YamanCam.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Services;

/// <summary>
/// Stok hareketlerinin (Açılış, Alış, Nakliye Maliyeti, İadeler, Satış, Çıkış, Transfer,
/// Üretim) fiş/fatura satırlarından hesaplandığı ortak servis. Stok Detay ekranı ile
/// Stok Hareketleri ve Stok Durum raporları aynı hesaplamayı kullanır.
/// </summary>
public class StockMovementService : IStockMovementService
{
    private readonly ApplicationDbContext _context;

    public StockMovementService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Stok hareketlerini Açılış Fişi, Alış Faturası, Alış İade Faturası, Satış Faturası,
    /// Satış İade Faturası, Stok Çıkış Fişi, Şubeler Arası Transfer Fişi ve Stok Ürün
    /// Üretim Fişi satırlarından hesaplar. Satış, Alış İade ve Çıkış Fişi satırları
    /// stoktan çıkışı ifade ettiği için miktar ve tutar negatif tutulur. Satış İade
    /// Faturası stoğa geri giriş olduğu için Alış ile aynı mantıkla (pozitif
    /// miktar/tutar), Alış İade Faturası ise stoktan çıkış olduğu için Satış ile aynı
    /// mantıkla (negatif miktar/tutar) ele alınır. Transfer fişleri çıkan şubede negatif,
    /// giren şubede pozitif olmak üzere iki ayrı hareket üretir. Üretim Fişi satırları da
    /// benzer şekilde iki ayrı hareket üretir: tüketilen hammadde negatif (Çıkış Fişi
    /// mantığı), üretilen mamül pozitif (Alış mantığı).
    ///
    /// Gümrük Nakliye Faturası maliyet dağıtımı iki ayrı mekanizmayla çalışır:
    /// (1) Geriye dönük uyumluluk: eski kayıtlarda LinkedPurchaseInvoiceId ile bir alış
    /// faturasına bağlanmış nakliye faturalarının net tutarı, o alış faturasının
    /// satırlarına net tutar payı oranında dağıtılıp Alış satırının birim fiyatına/net
    /// tutarına dahil edilir (bkz. "Alış" bloğu). (2) Güncel akış: nakliye faturası artık
    /// doğrudan malzeme (App_CustomsFreightInvoiceMaterial: Stok + Miktar) seçimiyle
    /// girilir; bu durumda faturanın net tutarı, faturadaki malzemelerin miktar payı
    /// oranında ilgili stoklara dağıtılır ve miktarı değiştirmeyen (Quantity = 0), yalnızca
    /// maliyet havuzunu artıran ayrı bir "Nakliye Maliyeti" hareketi olarak eklenir (bkz.
    /// ComputeRunningTotals). Bir fatura pratikte ya eski alanı ya da yeni malzeme
    /// listesini kullanacağından iki mekanizma aynı faturada çakışmaz.
    ///
    /// Fatura kaynaklı satırların (Alış, Alış İade, Satış, Satış İade, Nakliye Maliyeti)
    /// hareket tarihi olarak faturanın üzerinde yazan Fatura Tarihi (InvoiceDate) değil,
    /// ayrı girilen İşlem Tarihi (TransactionDate) kullanılır; yürüyen ortalama maliyet
    /// hesabı (ComputeRunningTotals) bu tarihe göre sıralanır.
    /// </summary>
    public async Task<List<AppStockDetailLineViewModel>> BuildMovementsAsync(int? stockId = null)
    {
        var movements = new List<AppStockDetailLineViewModel>();

        var openingLines = await _context.AppStockOpeningLines
            .AsNoTracking()
            .Include(l => l.Opening).ThenInclude(o => o!.WorkPlace)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Opening != null && l.Opening.IsActive != false)
            .ToListAsync();

        foreach (var line in openingLines)
        {
            var opening = line.Opening!;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = opening.WorkPlaceId ?? 0,
                WorkPlaceName = opening.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = opening.VoucherDate,
                DocumentNo = opening.VoucherNo,
                TransactionType = AppStockMovementTypes.Opening,
                AccountName = opening.TransactionType,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = line.TotalPrice,
                CurrencyCode = "TRY",
                ExchangeRate = 1m,
                CurrencyUnitPrice = line.UnitPrice,
                CurrencyNetAmount = line.TotalPrice,
                SourceRecId = opening.RecId
            });
        }

        var purchaseLines = await _context.AppPurchaseInvoiceLines
            .AsNoTracking()
            .Include(l => l.Invoice).ThenInclude(i => i!.WorkPlace)
            .Include(l => l.Invoice).ThenInclude(i => i!.Account)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Invoice != null && l.Invoice.IsActive != false && l.Invoice.IsReturn != true)
            .ToListAsync();

        var purchaseInvoiceIds = purchaseLines.Select(l => l.InvoiceId).Distinct().ToList();

        var freightByInvoice = await _context.AppCustomsFreightInvoices
            .AsNoTracking()
            .Where(f => f.LinkedPurchaseInvoiceId != null
                && purchaseInvoiceIds.Contains(f.LinkedPurchaseInvoiceId.Value)
                && f.IsActive != false)
            .GroupBy(f => f.LinkedPurchaseInvoiceId!.Value)
            .Select(g => new { InvoiceId = g.Key, TotalFreight = g.Sum(x => x.NetAmount) })
            .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalFreight);

        var invoiceNetTotals = purchaseLines
            .GroupBy(l => l.InvoiceId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.NetAmount));

        foreach (var line in purchaseLines)
        {
            var invoice = line.Invoice!;
            var invoiceNetTotal = invoiceNetTotals.TryGetValue(line.InvoiceId, out var netTotal) ? netTotal : 0m;
            var freightTotal = freightByInvoice.TryGetValue(line.InvoiceId, out var freight) ? freight : 0m;
            var allocatedFreight = invoiceNetTotal != 0 && freightTotal != 0
                ? Math.Round(line.NetAmount / invoiceNetTotal * freightTotal, 10)
                : 0m;

            var effectiveNetAmount = line.NetAmount + allocatedFreight;
            var effectiveUnitPrice = line.Quantity != 0 ? effectiveNetAmount / line.Quantity : line.UnitPrice;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = invoice.WorkPlaceId ?? 0,
                WorkPlaceName = invoice.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = invoice.TransactionDate,
                DocumentNo = invoice.InvoiceNo,
                TransactionType = AppStockMovementTypes.Purchase,
                AccountName = invoice.Account?.AccountName,
                Quantity = line.Quantity,
                UnitPrice = effectiveUnitPrice,
                NetAmount = effectiveNetAmount,
                CurrencyCode = invoice.CurrencyCode,
                ExchangeRate = invoice.ExchangeRate,
                CurrencyUnitPrice = invoice.ExchangeRate != 0 ? effectiveUnitPrice / invoice.ExchangeRate : effectiveUnitPrice,
                CurrencyNetAmount = invoice.ExchangeRate != 0 ? effectiveNetAmount / invoice.ExchangeRate : effectiveNetAmount,
                SourceRecId = invoice.RecId
            });
        }

        var materialFreightRows = await _context.AppCustomsFreightInvoiceMaterials
            .AsNoTracking()
            .Include(m => m.Invoice).ThenInclude(i => i!.WorkPlace)
            .Where(m => (stockId == null || m.StockId == stockId) && m.Invoice != null && m.Invoice.IsActive != false)
            .ToListAsync();

        if (materialFreightRows.Count > 0)
        {
            var freightInvoiceIds = materialFreightRows.Select(m => m.InvoiceId).Distinct().ToList();

            var freightInvoiceTotalQuantities = await _context.AppCustomsFreightInvoiceMaterials
                .AsNoTracking()
                .Where(m => freightInvoiceIds.Contains(m.InvoiceId))
                .GroupBy(m => m.InvoiceId)
                .Select(g => new { InvoiceId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalQuantity);

            foreach (var material in materialFreightRows)
            {
                var invoice = material.Invoice!;
                var invoiceTotalQuantity = freightInvoiceTotalQuantities.TryGetValue(material.InvoiceId, out var totalQty) ? totalQty : 0m;
                var allocatedFreight = invoiceTotalQuantity != 0
                    ? Math.Round(material.Quantity / invoiceTotalQuantity * invoice.NetAmount, 10)
                    : 0m;

                if (allocatedFreight == 0m)
                {
                    continue;
                }

                movements.Add(new AppStockDetailLineViewModel
                {
                    StockId = material.StockId,
                    WorkPlaceId = invoice.WorkPlaceId ?? 0,
                    WorkPlaceName = invoice.WorkPlace?.WorkPlaceName ?? "-",
                    TransactionDate = invoice.TransactionDate,
                    DocumentNo = invoice.InvoiceNo,
                    TransactionType = AppStockMovementTypes.FreightCost,
                    AccountName = invoice.InvoiceKind,
                    Quantity = 0m,
                    UnitPrice = 0m,
                    NetAmount = allocatedFreight,
                    CurrencyCode = invoice.CurrencyCode,
                    ExchangeRate = invoice.ExchangeRate,
                    CurrencyUnitPrice = 0m,
                    CurrencyNetAmount = invoice.ExchangeRate != 0 ? allocatedFreight / invoice.ExchangeRate : allocatedFreight,
                    SourceRecId = invoice.RecId
                });
            }
        }

        /* Alış İade Faturası: stoktan çıkış olduğu için Satış ile aynı mantıkla
           (negatif miktar, o ana kadarki ortalama maliyet üzerinden düşülen tutar)
           ele alınır. Gümrük Nakliye tarzı bir maliyet dağıtımı söz konusu değildir. */
        var purchaseReturnLines = await _context.AppPurchaseInvoiceLines
            .AsNoTracking()
            .Include(l => l.Invoice).ThenInclude(i => i!.WorkPlace)
            .Include(l => l.Invoice).ThenInclude(i => i!.Account)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Invoice != null && l.Invoice.IsActive != false && l.Invoice.IsReturn == true)
            .ToListAsync();

        foreach (var line in purchaseReturnLines)
        {
            var invoice = line.Invoice!;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = invoice.WorkPlaceId ?? 0,
                WorkPlaceName = invoice.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = invoice.TransactionDate,
                DocumentNo = invoice.InvoiceNo,
                TransactionType = AppStockMovementTypes.PurchaseReturn,
                AccountName = invoice.Account?.AccountName,
                Quantity = -line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = -line.NetAmount,
                CurrencyCode = invoice.CurrencyCode,
                ExchangeRate = invoice.ExchangeRate,
                CurrencyUnitPrice = invoice.ExchangeRate != 0 ? line.UnitPrice / invoice.ExchangeRate : line.UnitPrice,
                CurrencyNetAmount = invoice.ExchangeRate != 0 ? -line.NetAmount / invoice.ExchangeRate : -line.NetAmount,
                SourceRecId = invoice.RecId
            });
        }

        var salesLines = await _context.AppSalesInvoiceLines
            .AsNoTracking()
            .Include(l => l.Invoice).ThenInclude(i => i!.WorkPlace)
            .Include(l => l.Invoice).ThenInclude(i => i!.Account)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Invoice != null && l.Invoice.IsActive != false && l.Invoice.IsReturn != true)
            .ToListAsync();

        foreach (var line in salesLines)
        {
            var invoice = line.Invoice!;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = invoice.WorkPlaceId ?? 0,
                WorkPlaceName = invoice.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = invoice.TransactionDate,
                DocumentNo = invoice.InvoiceNo,
                TransactionType = AppStockMovementTypes.Sales,
                AccountName = invoice.Account?.AccountName,
                Quantity = -line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = -line.NetAmount,
                CurrencyCode = invoice.CurrencyCode,
                ExchangeRate = invoice.ExchangeRate,
                CurrencyUnitPrice = invoice.ExchangeRate != 0 ? line.UnitPrice / invoice.ExchangeRate : line.UnitPrice,
                CurrencyNetAmount = invoice.ExchangeRate != 0 ? -line.NetAmount / invoice.ExchangeRate : -line.NetAmount,
                SourceRecId = invoice.RecId
            });
        }

        /* Satış İade Faturası: stoğa geri giriş oldugu için Alış ile aynı mantıkla
           (pozitif miktar, maliyet havuzuna eklenen net tutar) ele alınır. Gümrük
           Nakliye tarzı bir maliyet dağıtımı söz konusu değildir. */
        var salesReturnLines = await _context.AppSalesInvoiceLines
            .AsNoTracking()
            .Include(l => l.Invoice).ThenInclude(i => i!.WorkPlace)
            .Include(l => l.Invoice).ThenInclude(i => i!.Account)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Invoice != null && l.Invoice.IsActive != false && l.Invoice.IsReturn == true)
            .ToListAsync();

        foreach (var line in salesReturnLines)
        {
            var invoice = line.Invoice!;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = invoice.WorkPlaceId ?? 0,
                WorkPlaceName = invoice.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = invoice.TransactionDate,
                DocumentNo = invoice.InvoiceNo,
                TransactionType = AppStockMovementTypes.SalesReturn,
                AccountName = invoice.Account?.AccountName,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = line.NetAmount,
                CurrencyCode = invoice.CurrencyCode,
                ExchangeRate = invoice.ExchangeRate,
                CurrencyUnitPrice = invoice.ExchangeRate != 0 ? line.UnitPrice / invoice.ExchangeRate : line.UnitPrice,
                CurrencyNetAmount = invoice.ExchangeRate != 0 ? line.NetAmount / invoice.ExchangeRate : line.NetAmount,
                SourceRecId = invoice.RecId
            });
        }

        var issueLines = await _context.AppStockIssueLines
            .AsNoTracking()
            .Include(l => l.Issue).ThenInclude(i => i!.WorkPlace)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Issue != null && l.Issue.IsActive != false)
            .ToListAsync();

        foreach (var line in issueLines)
        {
            var issue = line.Issue!;

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = issue.WorkPlaceId ?? 0,
                WorkPlaceName = issue.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = issue.VoucherDate,
                DocumentNo = issue.VoucherNo,
                TransactionType = AppStockMovementTypes.Issue,
                AccountName = issue.TransactionType,
                Quantity = -line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = -line.TotalPrice,
                CurrencyCode = "TRY",
                ExchangeRate = 1m,
                CurrencyUnitPrice = line.UnitPrice,
                CurrencyNetAmount = -line.TotalPrice,
                SourceRecId = issue.RecId
            });
        }

        var transferLines = await _context.AppStockTransferLines
            .AsNoTracking()
            .Include(l => l.Transfer).ThenInclude(t => t!.InWorkPlace)
            .Include(l => l.Transfer).ThenInclude(t => t!.OutWorkPlace)
            .Where(l => (stockId == null || l.StockId == stockId) && l.Transfer != null && l.Transfer.IsActive != false)
            .ToListAsync();

        foreach (var line in transferLines)
        {
            var transfer = line.Transfer!;
            var inWorkPlaceName = transfer.InWorkPlace?.WorkPlaceName ?? "-";
            var outWorkPlaceName = transfer.OutWorkPlace?.WorkPlaceName ?? "-";

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = transfer.OutWorkPlaceId ?? 0,
                WorkPlaceName = outWorkPlaceName,
                TransactionDate = transfer.VoucherDate,
                DocumentNo = transfer.VoucherNo,
                TransactionType = AppStockMovementTypes.TransferOut,
                AccountName = $"→ {inWorkPlaceName}",
                Quantity = -line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = -line.TotalPrice,
                CurrencyCode = "TRY",
                ExchangeRate = 1m,
                CurrencyUnitPrice = line.UnitPrice,
                CurrencyNetAmount = -line.TotalPrice,
                SourceRecId = transfer.RecId
            });

            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.StockId,
                WorkPlaceId = transfer.InWorkPlaceId ?? 0,
                WorkPlaceName = inWorkPlaceName,
                TransactionDate = transfer.VoucherDate,
                DocumentNo = transfer.VoucherNo,
                TransactionType = AppStockMovementTypes.TransferIn,
                AccountName = $"← {outWorkPlaceName}",
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                NetAmount = line.TotalPrice,
                CurrencyCode = "TRY",
                ExchangeRate = 1m,
                CurrencyUnitPrice = line.UnitPrice,
                CurrencyNetAmount = line.TotalPrice,
                SourceRecId = transfer.RecId
            });
        }

        /* Üretim Fişi: hammadde tüketimi Çıkış Fişi ile aynı mantıkla (negatif
           miktar/tutar), üretilen mamül ise Alış ile aynı mantıkla (pozitif
           miktar/tutar) ele alınır. Tarih olarak fişin Üretim Tarihi kullanılır. */
        var productionLines = await _context.AppProductionVoucherLines
            .AsNoTracking()
            .Include(l => l.Voucher).ThenInclude(v => v!.WorkPlace)
            .Include(l => l.RawMaterialStock)
            .Include(l => l.ProductStock)
            .Where(l => l.Voucher != null && l.Voucher.IsActive != false
                && (stockId == null || l.RawMaterialStockId == stockId || l.ProductStockId == stockId))
            .ToListAsync();

        foreach (var line in productionLines)
        {
            var voucher = line.Voucher!;

            /* Belirli bir stok istendiğinde hammadde ve mamul aynı stoksa yalnızca
               hammadde (çıkış) hareketi üretilir; tüm stoklar istendiğinde ikisi de üretilir. */
            var includeRaw = stockId == null || line.RawMaterialStockId == stockId;
            var includeProduct = stockId == null || (!includeRaw && line.ProductStockId == stockId);

            if (includeRaw)
            {
                movements.Add(new AppStockDetailLineViewModel
                {
                    StockId = line.RawMaterialStockId,
                    WorkPlaceId = voucher.WorkPlaceId ?? 0,
                    WorkPlaceName = voucher.WorkPlace?.WorkPlaceName ?? "-",
                    TransactionDate = voucher.ProductionDate,
                    DocumentNo = voucher.VoucherNo,
                    TransactionType = AppStockMovementTypes.ProductionOut,
                    AccountName = line.ProductStock != null ? $"→ {line.ProductStock.StockName}" : null,
                    Quantity = -line.RawMaterialQuantity,
                    UnitPrice = line.RawMaterialUnitPrice,
                    NetAmount = -line.RawMaterialNetAmount,
                    CurrencyCode = "TRY",
                    ExchangeRate = 1m,
                    CurrencyUnitPrice = line.RawMaterialUnitPrice,
                    CurrencyNetAmount = -line.RawMaterialNetAmount,
                    SourceRecId = voucher.RecId
                });
            }

            if (includeProduct)
            {
                movements.Add(new AppStockDetailLineViewModel
                {
                    StockId = line.ProductStockId,
                    WorkPlaceId = voucher.WorkPlaceId ?? 0,
                    WorkPlaceName = voucher.WorkPlace?.WorkPlaceName ?? "-",
                    TransactionDate = voucher.ProductionDate,
                    DocumentNo = voucher.VoucherNo,
                    TransactionType = AppStockMovementTypes.ProductionIn,
                    AccountName = line.RawMaterialStock != null ? $"← {line.RawMaterialStock.StockName}" : null,
                    Quantity = line.ProductQuantity,
                    UnitPrice = line.ProductUnitPrice,
                    NetAmount = line.ProductNetAmount,
                    CurrencyCode = "TRY",
                    ExchangeRate = 1m,
                    CurrencyUnitPrice = line.ProductUnitPrice,
                    CurrencyNetAmount = line.ProductNetAmount,
                    SourceRecId = voucher.RecId
                });
            }
        }

        /* Stokları Birleştir: kaynak stoğun birleştirme günü sonundaki şube bakiyesi,
           kayıtlı yürüyen ortalama maliyetle hedef stoğa aktarılır. */
        var mergeLines = await _context.AppStockMergeLines
            .AsNoTracking()
            .Include(l => l.Merge).ThenInclude(m => m!.WorkPlace)
            .Include(l => l.SourceStock)
            .Include(l => l.TargetStock)
            .Where(l => l.Merge != null && l.Merge.IsActive != false
                && (stockId == null || l.SourceStockId == stockId || l.TargetStockId == stockId))
            .ToListAsync();

        foreach (var line in mergeLines)
        {
            var merge = line.Merge!;
            var documentNo = $"BRL-{merge.RecId}";

            if (stockId == null || line.SourceStockId == stockId)
            {
                movements.Add(new AppStockDetailLineViewModel
                {
                    StockId = line.SourceStockId,
                    WorkPlaceId = merge.WorkPlaceId ?? 0,
                    WorkPlaceName = merge.WorkPlace?.WorkPlaceName ?? "-",
                    TransactionDate = merge.PeriodDate,
                    DocumentNo = documentNo,
                    TransactionType = AppStockMovementTypes.MergeOut,
                    AccountName = line.TargetStock != null ? $"→ {line.TargetStock.StockName}" : null,
                    Quantity = -line.Quantity,
                    UnitPrice = line.UnitCost,
                    NetAmount = -line.TotalAmount,
                    CurrencyCode = "TRY",
                    ExchangeRate = 1m,
                    CurrencyUnitPrice = line.UnitCost,
                    CurrencyNetAmount = -line.TotalAmount,
                    SourceRecId = merge.RecId
                });
            }

            if (stockId == null || line.TargetStockId == stockId)
            {
                movements.Add(new AppStockDetailLineViewModel
                {
                    StockId = line.TargetStockId,
                    WorkPlaceId = merge.WorkPlaceId ?? 0,
                    WorkPlaceName = merge.WorkPlace?.WorkPlaceName ?? "-",
                    TransactionDate = merge.PeriodDate,
                    DocumentNo = documentNo,
                    TransactionType = AppStockMovementTypes.MergeIn,
                    AccountName = line.SourceStock != null ? $"← {line.SourceStock.StockName}" : null,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitCost,
                    NetAmount = line.TotalAmount,
                    CurrencyCode = "TRY",
                    ExchangeRate = 1m,
                    CurrencyUnitPrice = line.UnitCost,
                    CurrencyNetAmount = line.TotalAmount,
                    SourceRecId = merge.RecId
                });
            }
        }

        /* Yönetim Gideri Dağıtımı: üretim satırının gider payı, mamül stoğuna üretim
           tarihinde miktarı sıfır bir maliyet hareketi olarak eklenir (Nakliye Maliyeti
           gibi). Üretim fişi silinmişse pay da hesaba katılmaz. */
        var overheadLines = await _context.AppOverheadDistributionLines
            .AsNoTracking()
            .Include(l => l.Distribution).ThenInclude(d => d!.WorkPlace)
            .Include(l => l.RawMaterialStock)
            .Where(l => l.Distribution != null && l.Distribution.IsActive != false
                && l.ProductionVoucher != null && l.ProductionVoucher.IsActive != false
                && (stockId == null || l.ProductStockId == stockId))
            .ToListAsync();

        foreach (var line in overheadLines)
        {
            var distribution = line.Distribution!;
            movements.Add(new AppStockDetailLineViewModel
            {
                StockId = line.ProductStockId,
                WorkPlaceId = distribution.WorkPlaceId,
                WorkPlaceName = distribution.WorkPlace?.WorkPlaceName ?? "-",
                TransactionDate = line.ProductionDate,
                DocumentNo = $"YGD-{distribution.RecId}",
                TransactionType = AppStockMovementTypes.OverheadCost,
                AccountName = line.RawMaterialStock != null ? $"← {line.RawMaterialStock.StockName}" : null,
                Quantity = 0m,
                UnitPrice = 0m,
                NetAmount = line.Amount,
                CurrencyCode = "TRY",
                ExchangeRate = 1m,
                CurrencyUnitPrice = 0m,
                CurrencyNetAmount = line.Amount,
                SourceRecId = distribution.RecId
            });
        }

        return movements;
    }

    /// <summary>
    /// Bakiye Adet ve Yürüyen Maliyet'i, verilen satır listesi üzerinde baştan sona
    /// kümülatif olarak hesaplar. Her şube kendi maliyet havuzunu taşıdığından bu metot
    /// şube bazında (tek bir şubenin, tarih sırasına göre sıralanmış hareketleri) çağrılır;
    /// böylece bir transfer fişi diğer şubelerin ortalama maliyetini etkilemez. Giriş
    /// satırlarında (Açılış, Alış, Transfer Giriş) satırın kendi net tutarı maliyete
    /// eklenir; çıkış satırlarında (Satış, Çıkış Fişi, Transfer Çıkış) çıkan miktar, o ana
    /// kadarki hareketli ağırlıklı ortalama birim maliyet üzerinden düşülür (satış fiyatı
    /// maliyeti etkilemez). Miktarı sıfır olan satırlar (ör. Nakliye Maliyeti) miktarı
    /// değiştirmeden net tutarını doğrudan maliyet havuzuna ekler; böylece bakiye adet
    /// aynı kalır, yürüyen ortalama birim maliyet artar.
    /// </summary>
    public async Task<StockUnitCostInfo> GetUnitCostAsync(
        int stockId,
        int workPlaceId,
        DateTime asOfDate,
        Func<AppStockDetailLineViewModel, bool>? exclude = null)
    {
        var endExclusive = asOfDate.Date.AddDays(1);
        var movements = (await BuildMovementsAsync(stockId))
            .Where(x => x.StockId == stockId && x.WorkPlaceId == workPlaceId && x.TransactionDate < endExclusive)
            .Where(x => exclude == null || !exclude(x));

        var lines = OrderLines(movements);
        if (lines.Count == 0)
        {
            return new StockUnitCostInfo(0m, 0m);
        }

        ComputeRunningTotals(lines);
        var last = lines[^1];
        var unitCost = last.RunningUnitCost != 0
            ? last.RunningUnitCost
            : lines.LastOrDefault(x => x.RunningUnitCost != 0)?.RunningUnitCost ?? 0m;

        return new StockUnitCostInfo(last.BalanceQuantity, unitCost);
    }

    /// <summary>
    /// Hareketleri Stok Detay ekranındaki sırayla dizer: tarih, aynı gün içinde önce
    /// girişler sonra çıkışlar (bkz. AppStockMovementTypes.GetSortOrder), sonra kaynak kayıt.
    /// </summary>
    public static List<AppStockDetailLineViewModel> OrderLines(IEnumerable<AppStockDetailLineViewModel> lines)
    {
        return lines
            .OrderBy(x => x.TransactionDate)
            .ThenBy(x => AppStockMovementTypes.GetSortOrder(x.TransactionType))
            .ThenBy(x => x.SourceRecId)
            .ToList();
    }

    public static void ComputeRunningTotals(List<AppStockDetailLineViewModel> lines)
    {
        decimal runningQuantity = 0;
        decimal runningCostValue = 0;

        foreach (var line in lines)
        {
            if (line.Quantity > 0)
            {
                runningCostValue += line.NetAmount;
                runningQuantity += line.Quantity;
            }
            else if (line.Quantity < 0)
            {
                var unitCostBefore = runningQuantity != 0 ? runningCostValue / runningQuantity : 0m;
                runningCostValue += line.Quantity * unitCostBefore;
                runningQuantity += line.Quantity;
            }
            else
            {
                runningCostValue += line.NetAmount;
            }

            line.BalanceQuantity = runningQuantity;
            line.RunningUnitCost = runningQuantity != 0 ? runningCostValue / runningQuantity : 0m;
        }
    }
}
