using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

/// <summary>
/// Stok Hareketleri Raporu: seçilen tarih aralığındaki hareketleri stok + şube
/// kırılımında, dönem başı devir satırı ve yürüyen bakiye/maliyet ile listeler.
/// </summary>
public class AppStockMovementReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public int? StockGroupId { get; set; }
    public int? StockId { get; set; }
    public string? TransactionType { get; set; }

    /// <summary>Özet: hareketler listelenmez; şube + stok başına toplamlar (eski "... Özet" türleri).</summary>
    public bool Summary { get; set; }

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<SelectListItem> StockGroupOptions { get; set; } = new();
    public List<SelectListItem> StockOptions { get; set; } = new();
    public List<SelectListItem> TransactionTypeOptions { get; set; } = new();

    public List<AppStockMovementReportGroupViewModel> Groups { get; set; } = new();

    public int LineCount => Groups.Sum(g => g.Lines.Count);
    public decimal TotalIn => Groups.Sum(g => g.TotalIn);
    public decimal TotalOut => Groups.Sum(g => g.TotalOut);
    public decimal TotalNetAmount => Groups.Sum(g => g.TotalNetAmount);
}

public class AppStockMovementReportGroupViewModel
{
    public int StockId { get; set; }
    public string StockCode { get; set; } = string.Empty;
    public string StockName { get; set; } = string.Empty;
    public string? StockUnitCode { get; set; }
    public int WorkPlaceId { get; set; }
    public string WorkPlaceName { get; set; } = string.Empty;

    /// <summary>Başlangıç tarihinden önceki hareketlerden gelen devir miktarı.</summary>
    public decimal OpeningQuantity { get; set; }

    /// <summary>Başlangıç tarihi itibarıyla yürüyen ortalama birim maliyet.</summary>
    public decimal OpeningUnitCost { get; set; }

    public List<AppStockDetailLineViewModel> Lines { get; set; } = new();

    public decimal TotalIn => Lines.Where(x => x.Quantity > 0).Sum(x => x.Quantity);
    public decimal TotalOut => Lines.Where(x => x.Quantity < 0).Sum(x => -x.Quantity);
    public decimal TotalNetAmount => Lines.Sum(x => x.NetAmount);
    public decimal ClosingQuantity => Lines.Count > 0 ? Lines[^1].BalanceQuantity : OpeningQuantity;
    public decimal ClosingUnitCost => Lines.Count > 0 ? Lines[^1].RunningUnitCost : OpeningUnitCost;
}

/// <summary>
/// Stok Durum Raporu: Excel'deki dönem sonu stok tablosunun karşılığı.
/// Devir + Alış + Üretim Girişi + Diğer Giriş - Satış - Üretime Sarf - Diğer Çıkış = Kalan.
/// </summary>
public class AppStockStatusReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public int? StockGroupId { get; set; }
    public bool ByWorkPlace { get; set; }
    public bool ShowEmpty { get; set; }

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<SelectListItem> StockGroupOptions { get; set; } = new();

    public List<AppStockStatusReportRowViewModel> Rows { get; set; } = new();

    public decimal TotalOpeningAmount => Rows.Sum(x => x.OpeningAmount);
    public decimal TotalClosingAmount => Rows.Sum(x => x.ClosingAmount);
}

public class AppStockStatusReportRowViewModel
{
    public int StockId { get; set; }
    public string StockCode { get; set; } = string.Empty;
    public string StockName { get; set; } = string.Empty;
    public string StockGroupName { get; set; } = string.Empty;
    public string? StockUnitCode { get; set; }
    public string? WorkPlaceName { get; set; }

    public decimal OpeningQuantity { get; set; }
    public decimal OpeningAmount { get; set; }

    /// <summary>Alış - Alış İade.</summary>
    public decimal PurchaseQuantity { get; set; }

    /// <summary>Üretim fişinden giren mamul.</summary>
    public decimal ProductionInQuantity { get; set; }

    /// <summary>Transfer Giriş.</summary>
    public decimal OtherInQuantity { get; set; }

    /// <summary>Satış - Satış İade (pozitif gösterilir).</summary>
    public decimal SalesQuantity { get; set; }

    /// <summary>Üretim fişinde tüketilen hammadde (pozitif gösterilir).</summary>
    public decimal ProductionOutQuantity { get; set; }

    /// <summary>Çıkış Fişi + Transfer Çıkış (pozitif gösterilir).</summary>
    public decimal OtherOutQuantity { get; set; }

    public decimal ClosingQuantity { get; set; }
    public decimal ClosingAmount { get; set; }

    public decimal UnitCost => ClosingQuantity != 0 ? ClosingAmount / ClosingQuantity : 0m;

    public bool HasAnyValue =>
        OpeningQuantity != 0 || OpeningAmount != 0 || PurchaseQuantity != 0 || ProductionInQuantity != 0
        || OtherInQuantity != 0 || SalesQuantity != 0 || ProductionOutQuantity != 0 || OtherOutQuantity != 0
        || ClosingQuantity != 0 || ClosingAmount != 0;

    public void Add(AppStockStatusReportRowViewModel other)
    {
        OpeningQuantity += other.OpeningQuantity;
        OpeningAmount += other.OpeningAmount;
        PurchaseQuantity += other.PurchaseQuantity;
        ProductionInQuantity += other.ProductionInQuantity;
        OtherInQuantity += other.OtherInQuantity;
        SalesQuantity += other.SalesQuantity;
        ProductionOutQuantity += other.ProductionOutQuantity;
        OtherOutQuantity += other.OtherOutQuantity;
        ClosingQuantity += other.ClosingQuantity;
        ClosingAmount += other.ClosingAmount;
    }
}
