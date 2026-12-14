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

/// <summary>Üretim maliyet raporunda giderlerin mamullere dağıtım anahtarı.</summary>
public static class AppProductionCostKeys
{
    /// <summary>Hammadde sarf değeri (Excel MLYT "Dağıtım Anahtarı").</summary>
    public const string RawMaterialValue = "Hammadde Sarf Değeri";

    /// <summary>Üretilen mamul miktarı.</summary>
    public const string ProducedQuantity = "Üretilen Miktar";

    public static readonly string[] All = { RawMaterialValue, ProducedQuantity };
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

public class AppProductionCostReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }

    /// <summary>Üretim gideri hesap kodu önekleri, virgülle ayrılmış (ör. "720,730").</summary>
    public string ExpenseAccountCodes { get; set; } = "720,730";

    public string DistributionKey { get; set; } = AppProductionCostKeys.RawMaterialValue;

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<AppProductionCostExpenseViewModel> Expenses { get; set; } = new();
    public List<AppProductionCostRowViewModel> Rows { get; set; } = new();

    public decimal TotalExpense => Expenses.Sum(x => x.Amount);
    public decimal TotalRawMaterialQuantity => Rows.Sum(x => x.RawMaterialQuantity);
    public decimal TotalRawMaterialCost => Rows.Sum(x => x.RawMaterialCost);
    public decimal TotalProducedQuantity => Rows.Sum(x => x.ProducedQuantity);
    public decimal TotalDistributedExpense => Rows.Sum(x => x.DistributedExpense);
    public decimal TotalCost => Rows.Sum(x => x.TotalCost);
}

public class AppProductionCostExpenseViewModel
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;

    /// <summary>Dönem içi net gider (borç - alacak).</summary>
    public decimal Amount { get; set; }
}

public class AppProductionCostRowViewModel
{
    public int ProductStockId { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? UnitCode { get; set; }

    public decimal RawMaterialQuantity { get; set; }
    public decimal RawMaterialCost { get; set; }
    public decimal ProducedQuantity { get; set; }

    /// <summary>Dağıtım anahtarındaki payı (%).</summary>
    public decimal SharePercent { get; set; }
    public decimal DistributedExpense { get; set; }

    public decimal TotalCost => RawMaterialCost + DistributedExpense;
    public decimal? RawMaterialUnitCost => ProducedQuantity == 0 ? null : RawMaterialCost / ProducedQuantity;
    public decimal? ExpenseUnitCost => ProducedQuantity == 0 ? null : DistributedExpense / ProducedQuantity;
    public decimal? UnitCost => ProducedQuantity == 0 ? null : TotalCost / ProducedQuantity;
}
