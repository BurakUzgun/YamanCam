using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

/// <summary>Randıman raporunda dönemlerin nasıl gruplanacağı.</summary>
public static class AppProductionReportPeriods
{
    public const string Total = "Toplam";
    public const string Month = "Aylık";
    public const string Quarter = "3 Aylık";

    public static readonly string[] All = { Total, Month, Quarter };
}

/// <summary>Üretim fişlerinden okunan tek satır (rapor hesapları için sade hali).</summary>
public class AppProductionReportLine
{
    public DateTime ProductionDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public int RawMaterialStockId { get; set; }
    public int ProductStockId { get; set; }
    public decimal RawMaterialQuantity { get; set; }
    public decimal RawMaterialNetAmount { get; set; }
    public decimal WasteRate { get; set; }
    public decimal ProductQuantity { get; set; }
}

public class AppProductionYieldReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public string Period { get; set; } = AppProductionReportPeriods.Quarter;

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<AppProductionYieldPeriodViewModel> Periods { get; set; } = new();
    public AppProductionYieldRowViewModel Total { get; set; } = new();
}

public class AppProductionYieldPeriodViewModel
{
    public string Label { get; set; } = string.Empty;
    public DateTime PeriodStart { get; set; }
    public List<AppProductionYieldRowViewModel> Rows { get; set; } = new();
    public AppProductionYieldRowViewModel Total { get; set; } = new();
}

public class AppProductionYieldRowViewModel
{
    public string RawMaterialName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? UnitCode { get; set; }
    public int VoucherLineCount { get; set; }

    /// <summary>Üretime sevk edilen hammadde miktarı.</summary>
    public decimal RawMaterialQuantity { get; set; }

    /// <summary>Elde edilen net üretim (mamul) miktarı.</summary>
    public decimal ProductQuantity { get; set; }

    /// <summary>Fişlerde tanımlı fire oranlarına göre beklenen fire miktarı.</summary>
    public decimal ExpectedWasteQuantity { get; set; }

    public decimal WasteQuantity => RawMaterialQuantity - ProductQuantity;

    /// <summary>Randıman (%) = Net Üretim / Sevk Edilen x 100.</summary>
    public decimal? YieldRate => RawMaterialQuantity == 0 ? null : ProductQuantity / RawMaterialQuantity * 100m;

    public decimal? WasteRate => RawMaterialQuantity == 0 ? null : WasteQuantity / RawMaterialQuantity * 100m;

    /// <summary>Fişlerdeki fire oranlarının miktar ağırlıklı ortalaması (%).</summary>
    public decimal? ExpectedWasteRate => RawMaterialQuantity == 0 ? null : ExpectedWasteQuantity / RawMaterialQuantity * 100m;
}

/// <summary>Dönem Sonu Birim Üretim Maliyet raporunun türleri (eski iki Fr3).</summary>
public static class AppProductionCostReportTypes
{
    /// <summary>DonemSonuStokUretim.Fr3: satır başına 5 gider türü sütunu.</summary>
    public const string Expenses = "Gider Dağılımı";

    /// <summary>DonemSonuStokUretimTüm.Fr3: Yönetim Giderleri + Üretim (hammadde) Giderleri + Toplam.</summary>
    public const string All = "Tümü";

    public static readonly string[] Types = { Expenses, All };
}

/// <summary>Hesap planı Özel Kod'una göre gider türleri (eski Maliyet1..Maliyet5).</summary>
public static class AppProductionExpenseTypes
{
    public static readonly (string Code, string Name)[] Items =
    {
        ("Maliyet1", "İşçilik"),
        ("Maliyet2", "Enerji"),
        ("Maliyet3", "Su"),
        ("Maliyet4", "Genel Üretim"),
        ("Maliyet5", "Amortisman")
    };
}

public class AppProductionCostReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public string? WorkPlaceName { get; set; }
    public string ReportType { get; set; } = AppProductionCostReportTypes.Expenses;
    public bool HasRun { get; set; }

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();

    /// <summary>Gider türü (Maliyet1..5) başına şubenin dönemdeki borç toplamı.</summary>
    public decimal[] ExpenseTotals { get; set; } = new decimal[5];

    /// <summary>Gider hesapları (dökümü).</summary>
    public List<AppProductionCostExpenseViewModel> Expenses { get; set; } = new();

    /// <summary>
    /// Yönetim Gideri Dağıtımı ile mamül maliyetine zaten yazılmış gider hareketlerinin borç
    /// toplamı. Çift sayılmasın diye bu rapordaki dağıtıma katılmaz.
    /// </summary>
    public decimal ExcludedDistributedExpense { get; set; }

    public decimal TotalWeight { get; set; }
    public List<AppProductionCostLineViewModel> Lines { get; set; } = new();

    public decimal TotalExpense => ExpenseTotals.Sum();
}

public class AppProductionCostExpenseViewModel
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string ExpenseType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

/// <summary>Bir üretim fişi satırı ve aldığı gider payları.</summary>
public class AppProductionCostLineViewModel
{
    public DateTime ProductionDate { get; set; }
    public string VoucherNo { get; set; } = string.Empty;
    public string RawMaterialName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? ProductUnitCode { get; set; }
    public decimal RawMaterialQuantity { get; set; }
    public decimal ProductQuantity { get; set; }

    /// <summary>Dağıtım anahtarı: hammadde miktarı x hammaddenin Üretim Ağırlığı (yoksa 1).</summary>
    public decimal Weight { get; set; }
    public decimal SharePercent { get; set; }

    /// <summary>Maliyet1..Maliyet5 payları.</summary>
    public decimal[] Expenses { get; set; } = new decimal[5];

    /// <summary>Hammadde maliyeti (üretim satırındaki hammadde tutarı).</summary>
    public decimal RawMaterialCost { get; set; }

    /// <summary>Yönetim Gideri Dağıtımı ile bu satıra stoğa yazılmış pay.</summary>
    public decimal PostedOverhead { get; set; }

    public decimal ExpenseTotal => Expenses.Sum();
    public decimal ManagementTotal => ExpenseTotal + PostedOverhead;
    public decimal Total => ManagementTotal + RawMaterialCost;
    public decimal? UnitCost => ProductQuantity == 0 ? null : Total / ProductQuantity;
}
