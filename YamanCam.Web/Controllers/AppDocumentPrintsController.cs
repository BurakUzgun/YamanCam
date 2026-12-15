using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Belge çıktıları (sade A4, tarayıcıdan yazdır / PDF). Yetki, belgenin kendi ekranının
/// Görüntüleme hakkına göre verilir; bu ekranın ayrı bir yetkisi yoktur.
/// Desteklenen türler: alis, alis-iade, satis, satis-iade, nakliye, acilis, cikis,
/// transfer, sayim, mahsup, tahsilat, tediye.
/// </summary>
public class AppDocumentPrintsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;

    private string _qty = "N4";
    private string _price = "N4";
    private string _amount = "N2";
    private string _rate = "N4";

    public AppDocumentPrintsController(
        ApplicationDbContext context,
        IUserRightService userRightService,
        IAppSettingService appSettingService)
    {
        _context = context;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
    }

    private static readonly Dictionary<string, string> ScreenOf = new()
    {
        ["alis"] = "AppPurchaseInvoices",
        ["alis-iade"] = "AppPurchaseReturnInvoices",
        ["satis"] = "AppSalesInvoices",
        ["satis-iade"] = "AppSalesReturnInvoices",
        ["nakliye"] = "AppCustomsFreightInvoices",
        ["acilis"] = "AppStockOpenings",
        ["cikis"] = "AppStockIssues",
        ["transfer"] = "AppStockTransfers",
        ["sayim"] = "AppStockCounts",
        ["mahsup"] = "AppJournalVouchers",
        ["tahsilat"] = "AppReceiptVouchers",
        ["tediye"] = "AppPaymentVouchers"
    };

    [HttpGet]
    public async Task<IActionResult> Index(string type, int id)
    {
        type = (type ?? string.Empty).Trim().ToLowerInvariant();
        if (!ScreenOf.TryGetValue(type, out var screen))
        {
            return NotFound();
        }

        if (!await _userRightService.HasScreenAccessAsync(User, screen, ScreenActionType.View))
        {
            return RedirectToAction("Index", "Home");
        }

        var kusurat = await _appSettingService.GetKusuratMapAsync();
        _qty = NumberFormatHelper.Format(NumberFormatHelper.Get(kusurat, "Belge Çıktısı Miktar", 4));
        _price = NumberFormatHelper.Format(NumberFormatHelper.Get(kusurat, "Belge Çıktısı Birim Fiyat", 4));
        _amount = NumberFormatHelper.Format(NumberFormatHelper.Get(kusurat, "Belge Çıktısı Tutar", 2));
        _rate = NumberFormatHelper.Format(NumberFormatHelper.Get(kusurat, "Belge Çıktısı Kur", 4));

        var vm = type switch
        {
            "alis" or "alis-iade" => await PurchaseAsync(id, type == "alis-iade"),
            "satis" or "satis-iade" => await SalesAsync(id, type == "satis-iade"),
            "nakliye" => await FreightAsync(id),
            "acilis" => await OpeningAsync(id),
            "cikis" => await IssueAsync(id),
            "transfer" => await TransferAsync(id),
            "sayim" => await CountAsync(id),
            _ => await VoucherAsync(id, type)
        };

        return vm is null ? NotFound() : View(vm);
    }

    private string Q(decimal v) => v.ToString(_qty, CultureInfo.InvariantCulture);
    private string P(decimal v) => v.ToString(_price, CultureInfo.InvariantCulture);
    private string A(decimal v) => v.ToString(_amount, CultureInfo.InvariantCulture);
    private string R(decimal v) => v.ToString(_rate, CultureInfo.InvariantCulture);
    private static string D(DateTime v) => v.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    private static string StockText(AppStock? s) => s is null ? "-" : $"{s.StockCode} - {s.StockName}";

    private static List<string> PartyOf(AppAccountPlan? a)
    {
        if (a is null)
        {
            return new List<string>();
        }

        var lines = new List<string> { $"{a.AccountCode} - {a.AccountName}" };
        if (!string.IsNullOrWhiteSpace(a.Address)) lines.Add(a.Address!);
        var city = string.Join(" / ", new[] { a.City, a.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (city.Length > 0) lines.Add(city);
        if (!string.IsNullOrWhiteSpace(a.Tax) || !string.IsNullOrWhiteSpace(a.TaxNo)) lines.Add($"V.D.: {a.Tax}  V.No: {a.TaxNo}");
        if (!string.IsNullOrWhiteSpace(a.Tel)) lines.Add($"Tel: {a.Tel}");
        return lines;
    }

    private static readonly AppPrintColumn[] InvoiceColumns =
    {
        new("#"), new("Stok"), new("Birim"), new("Miktar", true), new("Birim Fiyat", true), new("İnd. %", true),
        new("İndirim", true), new("Tutar", true), new("KDV %", true), new("KDV", true), new("Toplam", true)
    };

    private AppPrintDocumentViewModel InvoiceModel(
        string title, string invoiceNo, DateTime invoiceDate, DateTime transactionDate, bool? isActive,
        AppCompany? company, AppWorkPlace? workPlace, AppAccountPlan? account, string? specialCode, string? description,
        string currency, decimal rate, IEnumerable<dynamic> lines,
        decimal discount, decimal net, decimal vat, decimal withholding, decimal netVat, decimal total, decimal totalTry)
    {
        var vm = new AppPrintDocumentViewModel
        {
            Title = title,
            DocumentNo = invoiceNo,
            IsCancelled = isActive == false,
            PartyLines = PartyOf(account),
            Columns = InvoiceColumns.ToList(),
            Note = description
        };
        vm.HeaderFields.Add(("Fatura No", invoiceNo));
        vm.HeaderFields.Add(("Fatura Tarihi", D(invoiceDate)));
        vm.HeaderFields.Add(("İşlem Tarihi", D(transactionDate)));
        vm.HeaderFields.Add(("Şirket", company?.CompanyName));
        vm.HeaderFields.Add(("Şube", workPlace?.WorkPlaceName));
        vm.HeaderFields.Add(("Özel Kod", specialCode));
        vm.HeaderFields.Add(("Döviz / Kur", currency == "TRY" ? "TRY" : $"{currency} / {R(rate)}"));

        var i = 1;
        foreach (var l in lines)
        {
            AppStock? stock = l.Stock;
            AppStockUnit? unit = l.StockUnit;
            vm.Rows.Add(new[]
            {
                (i++).ToString(CultureInfo.InvariantCulture),
                StockText(stock) + (string.IsNullOrWhiteSpace((string?)l.Description) ? "" : $" ({l.Description})"),
                unit?.UnitCode ?? stock?.StockUnit?.UnitCode ?? "",
                Q((decimal)l.Quantity), P((decimal)l.UnitPrice), ((decimal)l.DiscountRate).ToString("0.##", CultureInfo.InvariantCulture),
                A((decimal)l.DiscountAmount), A((decimal)l.NetAmount), ((decimal)l.VatRate).ToString("0.##", CultureInfo.InvariantCulture),
                A((decimal)l.NetVatAmount), A((decimal)l.TotalAmount)
            });
        }

        if (discount != 0) vm.Totals.Add(("İndirim", A(discount)));
        vm.Totals.Add(("Matrah", A(net)));
        vm.Totals.Add(("KDV", A(vat)));
        if (withholding != 0)
        {
            vm.Totals.Add(("Tevkifat", A(withholding)));
            vm.Totals.Add(("Net KDV", A(netVat)));
        }

        vm.Totals.Add(($"Genel Toplam ({currency})", A(total)));
        if (currency != "TRY") vm.Totals.Add(("Genel Toplam (TL)", A(totalTry)));
        vm.Signatures.AddRange(new[] { "Teslim Eden", "Teslim Alan" });
        return vm;
    }

    private async Task<AppPrintDocumentViewModel?> PurchaseAsync(int id, bool isReturn)
    {
        var x = await _context.AppPurchaseInvoices.AsNoTracking()
            .Include(i => i.Company).Include(i => i.WorkPlace).Include(i => i.Account)
            .FirstOrDefaultAsync(i => i.RecId == id && i.IsReturn == isReturn);
        if (x is null) return null;
        var lines = await _context.AppPurchaseInvoiceLines.AsNoTracking()
            .Include(l => l.Stock).ThenInclude(s => s!.StockUnit).Include(l => l.StockUnit)
            .Where(l => l.InvoiceId == id).OrderBy(l => l.LineNo).ToListAsync();
        return InvoiceModel(isReturn ? "ALIŞ İADE FATURASI" : "ALIŞ FATURASI", x.InvoiceNo, x.InvoiceDate, x.TransactionDate, x.IsActive,
            x.Company, x.WorkPlace, x.Account, x.SpecialCode, x.Description, x.CurrencyCode, x.ExchangeRate, lines,
            x.DiscountAmount, x.NetAmount, x.VatAmount, x.WithholdingAmount, x.NetVatAmount, x.TotalAmount, x.TotalAmountTRY);
    }

    private async Task<AppPrintDocumentViewModel?> SalesAsync(int id, bool isReturn)
    {
        var x = await _context.AppSalesInvoices.AsNoTracking()
            .Include(i => i.Company).Include(i => i.WorkPlace).Include(i => i.Account)
            .FirstOrDefaultAsync(i => i.RecId == id && i.IsReturn == isReturn);
        if (x is null) return null;
        var lines = await _context.AppSalesInvoiceLines.AsNoTracking()
            .Include(l => l.Stock).ThenInclude(s => s!.StockUnit).Include(l => l.StockUnit)
            .Where(l => l.InvoiceId == id).OrderBy(l => l.LineNo).ToListAsync();
        return InvoiceModel(isReturn ? "SATIŞ İADE FATURASI" : "SATIŞ FATURASI", x.InvoiceNo, x.InvoiceDate, x.TransactionDate, x.IsActive,
            x.Company, x.WorkPlace, x.Account, x.SpecialCode, x.Description, x.CurrencyCode, x.ExchangeRate, lines,
            x.DiscountAmount, x.NetAmount, x.VatAmount, x.WithholdingAmount, x.NetVatAmount, x.TotalAmount, x.TotalAmountTRY);
    }

    private async Task<AppPrintDocumentViewModel?> FreightAsync(int id)
    {
        var x = await _context.AppCustomsFreightInvoices.AsNoTracking()
            .Include(i => i.WorkPlace).Include(i => i.Account).Include(i => i.LinkedPurchaseInvoice)
            .FirstOrDefaultAsync(i => i.RecId == id);
        if (x is null) return null;
        var vm = new AppPrintDocumentViewModel
        {
            Title = "GÜMRÜK / NAKLİYE FATURASI",
            DocumentNo = x.InvoiceNo,
            IsCancelled = x.IsActive == false,
            PartyLines = PartyOf(x.Account)
        };
        vm.HeaderFields.Add(("Fatura No", x.InvoiceNo));
        vm.HeaderFields.Add(("Fatura Tarihi", D(x.InvoiceDate)));
        vm.HeaderFields.Add(("İşlem Tarihi", D(x.TransactionDate)));
        vm.HeaderFields.Add(("Şube", x.WorkPlace?.WorkPlaceName));
        vm.HeaderFields.Add(("Fatura Türü", x.InvoiceKind));
        vm.HeaderFields.Add(("Özel Kod", x.SpecialCode));
        vm.HeaderFields.Add(("Bağlı Alış Faturası", x.LinkedPurchaseInvoice?.InvoiceNo));
        vm.HeaderFields.Add(("Döviz / Kur", x.CurrencyCode == "TRY" ? "TRY" : $"{x.CurrencyCode} / {R(x.ExchangeRate)}"));
        vm.Totals.Add(("Matrah", A(x.NetAmount)));
        vm.Totals.Add(("KDV", A(x.VatAmount)));
        if (x.WithholdingAmount != 0)
        {
            vm.Totals.Add(("Tevkifat", A(x.WithholdingAmount)));
            vm.Totals.Add(("Net KDV", A(x.NetVatAmount)));
        }

        vm.Totals.Add(("Genel Toplam (TL)", A(x.TotalAmount)));
        if (x.CurrencyCode != "TRY") vm.Totals.Add(($"Döviz Tutar ({x.CurrencyCode})", A(x.CurrencyAmount)));
        return vm;
    }

    private AppPrintDocumentViewModel StockVoucherModel(
        string title, string no, DateTime date, string? workPlaceLabel, string? workPlace, string type, string? specialCode,
        bool? isActive, IEnumerable<(AppStock? Stock, AppStockUnit? Unit, decimal Qty, decimal Price, decimal Total)> lines, decimal total)
    {
        var vm = new AppPrintDocumentViewModel
        {
            Title = title,
            DocumentNo = no,
            IsCancelled = isActive == false,
            Columns = new List<AppPrintColumn> { new("#"), new("Stok"), new("Birim"), new("Miktar", true), new("Birim Fiyat", true), new("Tutar", true) }
        };
        vm.HeaderFields.Add(("Evrak No", no));
        vm.HeaderFields.Add(("Tarih", D(date)));
        vm.HeaderFields.Add((workPlaceLabel ?? "Şube", workPlace));
        vm.HeaderFields.Add(("İşlem Türü", type));
        vm.HeaderFields.Add(("Özel Kod", specialCode));
        var i = 1;
        foreach (var l in lines)
        {
            vm.Rows.Add(new[]
            {
                (i++).ToString(CultureInfo.InvariantCulture), StockText(l.Stock), l.Unit?.UnitCode ?? l.Stock?.StockUnit?.UnitCode ?? "",
                Q(l.Qty), P(l.Price), A(l.Total)
            });
        }

        vm.Totals.Add(("Toplam Miktar", Q(lines.Sum(x => x.Qty))));
        vm.Totals.Add(("Toplam Tutar", A(total)));
        vm.Signatures.AddRange(new[] { "Teslim Eden", "Teslim Alan" });
        return vm;
    }

    private async Task<AppPrintDocumentViewModel?> OpeningAsync(int id)
    {
        var x = await _context.AppStockOpenings.AsNoTracking().Include(v => v.WorkPlace)
            .Include(v => v.Lines).ThenInclude(l => l.Stock).ThenInclude(s => s!.StockUnit)
            .Include(v => v.Lines).ThenInclude(l => l.StockUnit)
            .FirstOrDefaultAsync(v => v.RecId == id);
        if (x is null) return null;
        return StockVoucherModel("STOK AÇILIŞ (GİRİŞ) FİŞİ", x.VoucherNo, x.VoucherDate, null, x.WorkPlace?.WorkPlaceName, x.TransactionType, x.SpecialCode,
            x.IsActive, x.Lines.OrderBy(l => l.LineNo).Select(l => (l.Stock, l.StockUnit, l.Quantity, l.UnitPrice, l.TotalPrice)).ToList(), x.TotalAmount);
    }

    private async Task<AppPrintDocumentViewModel?> IssueAsync(int id)
    {
        var x = await _context.AppStockIssues.AsNoTracking().Include(v => v.WorkPlace)
            .Include(v => v.Lines).ThenInclude(l => l.Stock).ThenInclude(s => s!.StockUnit)
            .Include(v => v.Lines).ThenInclude(l => l.StockUnit)
            .FirstOrDefaultAsync(v => v.RecId == id);
        if (x is null) return null;
        return StockVoucherModel("STOK ÇIKIŞ FİŞİ", x.VoucherNo, x.VoucherDate, null, x.WorkPlace?.WorkPlaceName, x.TransactionType, x.SpecialCode,
            x.IsActive, x.Lines.OrderBy(l => l.LineNo).Select(l => (l.Stock, l.StockUnit, l.Quantity, l.UnitPrice, l.TotalPrice)).ToList(), x.TotalAmount);
    }

    private async Task<AppPrintDocumentViewModel?> TransferAsync(int id)
    {
        var x = await _context.AppStockTransfers.AsNoTracking().Include(v => v.InWorkPlace).Include(v => v.OutWorkPlace)
            .Include(v => v.Lines).ThenInclude(l => l.Stock).ThenInclude(s => s!.StockUnit)
            .Include(v => v.Lines).ThenInclude(l => l.StockUnit)
            .FirstOrDefaultAsync(v => v.RecId == id);
        if (x is null) return null;
        var vm = StockVoucherModel("ŞUBELER ARASI TRANSFER FİŞİ", x.VoucherNo, x.VoucherDate, "Çıkan Şube", x.OutWorkPlace?.WorkPlaceName, x.TransactionType, x.SpecialCode,
            x.IsActive, x.Lines.OrderBy(l => l.LineNo).Select(l => (l.Stock, l.StockUnit, l.Quantity, l.UnitPrice, l.TotalPrice)).ToList(), x.TotalAmount);
        vm.HeaderFields.Insert(3, ("Giren Şube", x.InWorkPlace?.WorkPlaceName));
        return vm;
    }

    private async Task<AppPrintDocumentViewModel?> CountAsync(int id)
    {
        var x = await _context.AppStockCounts.AsNoTracking().Include(v => v.WorkPlace)
            .Include(v => v.Lines).ThenInclude(l => l.Stock).ThenInclude(s => s!.StockUnit)
            .FirstOrDefaultAsync(v => v.RecId == id);
        if (x is null) return null;
        var vm = new AppPrintDocumentViewModel
        {
            Title = "STOK SAYIM FİŞİ",
            DocumentNo = $"SAYIM-{x.RecId}",
            IsCancelled = x.IsActive == false,
            Columns = new List<AppPrintColumn> { new("#"), new("Stok"), new("Birim"), new("Sayım Miktarı", true) }
        };
        vm.HeaderFields.Add(("Sayım Aralığı", $"{D(x.StartDate)} - {D(x.EndDate)}"));
        vm.HeaderFields.Add(("Şube", x.WorkPlace?.WorkPlaceName));
        var i = 1;
        foreach (var l in x.Lines.OrderBy(l => l.LineNo))
        {
            vm.Rows.Add(new[] { (i++).ToString(CultureInfo.InvariantCulture), StockText(l.Stock), l.Stock?.StockUnit?.UnitCode ?? "", Q(l.CountQuantity) });
        }

        vm.Totals.Add(("Satır Sayısı", x.Lines.Count.ToString(CultureInfo.InvariantCulture)));
        vm.Signatures.AddRange(new[] { "Sayımı Yapan", "Kontrol Eden" });
        return vm;
    }

    private async Task<AppPrintDocumentViewModel?> VoucherAsync(int id, string type)
    {
        var voucherType = type switch
        {
            "tahsilat" => AppJournalVoucherTypes.Tahsilat,
            "tediye" => AppJournalVoucherTypes.Tediye,
            _ => AppJournalVoucherTypes.Mahsup
        };
        var x = await _context.AppJournalVouchers.AsNoTracking().Include(v => v.Company).Include(v => v.WorkPlace)
            .Include(v => v.Lines).ThenInclude(l => l.Account)
            .FirstOrDefaultAsync(v => v.RecId == id && v.VoucherType == voucherType);
        if (x is null) return null;
        var isTry = AccountMovementService.IsTry(x.CurrencyCode);
        var vm = new AppPrintDocumentViewModel
        {
            Title = $"{voucherType.ToUpper(CultureInfo.GetCultureInfo("tr-TR"))} FİŞİ",
            DocumentNo = x.VoucherNo,
            IsCancelled = x.IsActive == false,
            Note = x.Description,
            Columns = isTry
                ? new List<AppPrintColumn> { new("#"), new("Hesap"), new("Açıklama"), new("Borç", true), new("Alacak", true) }
                : new List<AppPrintColumn> { new("#"), new("Hesap"), new("Açıklama"), new($"D.Borç ({x.CurrencyCode})", true), new($"D.Alacak ({x.CurrencyCode})", true), new("Borç", true), new("Alacak", true) }
        };
        vm.HeaderFields.Add(("Fiş No", x.VoucherNo));
        vm.HeaderFields.Add(("Tarih", D(x.VoucherDate)));
        vm.HeaderFields.Add(("Şirket", x.Company?.CompanyName));
        vm.HeaderFields.Add(("Şube", x.WorkPlace?.WorkPlaceName));
        if (!isTry) vm.HeaderFields.Add(("Döviz / Kur", $"{x.CurrencyCode} / {R(x.ExchangeRate)}"));
        var i = 1;
        foreach (var l in x.Lines.OrderBy(l => l.LineNo))
        {
            var account = l.Account is null ? "-" : $"{l.Account.AccountCode} - {l.Account.AccountName}";
            vm.Rows.Add(isTry
                ? new[] { (i++).ToString(CultureInfo.InvariantCulture), account, l.Description ?? "", A(l.DebitAmount), A(l.CreditAmount) }
                : new[] { (i++).ToString(CultureInfo.InvariantCulture), account, l.Description ?? "", A(l.CurrencyDebitAmount), A(l.CurrencyCreditAmount), A(l.DebitAmount), A(l.CreditAmount) });
        }

        vm.Totals.Add(("Toplam Borç", A(x.Lines.Sum(l => l.DebitAmount))));
        vm.Totals.Add(("Toplam Alacak", A(x.Lines.Sum(l => l.CreditAmount))));
        vm.Signatures.AddRange(type == "mahsup" ? new[] { "Hazırlayan", "Onaylayan" } : new[] { "Teslim Eden", "Teslim Alan" });
        return vm;
    }
}
