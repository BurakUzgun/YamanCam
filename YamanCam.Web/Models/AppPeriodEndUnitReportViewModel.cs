using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

/// <summary>
/// Dönem Sonu Raporu Birim (eski DonemSonuStokBirim.Fr3) ve Birim Eksiler
/// (DonemSonuStokBirimEksiler.Fr3). Şube + stok başına adet ve KG olarak:
/// Devir + Üretim + Satış + Transfer = Bakiye. Eski rapordaki gibi dönem içi açılış,
/// çıkış, sayım, birleştirme vb. fişler bakiyeye girmez (devirde ise tüm hareketler vardır).
/// </summary>
public class AppPeriodEndUnitReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public int? StockGroupId { get; set; }

    /// <summary>Stok kartındaki Tür (varsayılan "Mamul"; boşsa tüm stoklar).</summary>
    public string? StockType { get; set; } = "Mamul";

    /// <summary>Yalnızca KG bakiyesi eksi olanlar (Birim Eksiler raporu).</summary>
    public bool NegativesOnly { get; set; }

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<SelectListItem> StockGroupOptions { get; set; } = new();
    public List<AppPeriodEndUnitRowViewModel> Rows { get; set; } = new();
}

public class AppPeriodEndUnitRowViewModel
{
    public string WorkPlaceName { get; set; } = string.Empty;
    public string StockCode { get; set; } = string.Empty;
    public string StockName { get; set; } = string.Empty;
    public string? UnitCode { get; set; }

    /// <summary>Birim ağırlık (Üretim Ağırlığı; yoksa 1).</summary>
    public decimal Weight { get; set; } = 1m;

    public decimal OpeningQuantity { get; set; }
    public decimal ProductionQuantity { get; set; }
    public decimal SalesQuantity { get; set; }
    public decimal TransferQuantity { get; set; }
    public decimal BalanceQuantity => OpeningQuantity + ProductionQuantity + SalesQuantity + TransferQuantity;

    public decimal OpeningKg => OpeningQuantity * Weight;
    public decimal ProductionKg => ProductionQuantity * Weight;
    public decimal SalesKg => SalesQuantity * Weight;
    public decimal TransferKg => TransferQuantity * Weight;
    public decimal BalanceKg => BalanceQuantity * Weight;
}
