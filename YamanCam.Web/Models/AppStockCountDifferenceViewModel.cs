namespace YamanCam.Web.Models;

/// <summary>
/// Sayım Farkı ekranı: sayım kaydının bitiş tarihi itibarıyla şubedeki sistem bakiyesi
/// ile sayılan miktarı karşılaştırır. Fark = Sayılan - Sistem; negatif fark Sayım Eksiği
/// (Stok Çıkış Fişi), pozitif fark Sayım Fazlası (Stok Açılış Fişi) olarak işlenir.
/// </summary>
public class AppStockCountDifferenceViewModel
{
    public int CountId { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string? WorkPlaceName { get; set; }

    /// <summary>Sayım kaydında olmayan ama sistemde bakiyesi olan stoklar sayılan = 0 kabul edilir.</summary>
    public bool IncludeUncounted { get; set; }

    public int? DifferenceIssueId { get; set; }
    public string? DifferenceIssueNo { get; set; }
    public int? DifferenceOpeningId { get; set; }
    public string? DifferenceOpeningNo { get; set; }

    public List<AppStockCountDifferenceRowViewModel> Rows { get; set; } = new();

    public decimal TotalShortageAmount => Rows.Where(x => x.Difference < 0).Sum(x => x.DifferenceAmount);
    public decimal TotalSurplusAmount => Rows.Where(x => x.Difference > 0).Sum(x => x.DifferenceAmount);
    public int ShortageCount => Rows.Count(x => x.Difference < 0);
    public int SurplusCount => Rows.Count(x => x.Difference > 0);
}

public class AppStockCountDifferenceRowViewModel
{
    public int StockId { get; set; }
    public string StockCode { get; set; } = string.Empty;
    public string StockName { get; set; } = string.Empty;
    public int? StockUnitId { get; set; }
    public string? StockUnitCode { get; set; }

    /// <summary>Sayım kaydında bu stok için satır var mı.</summary>
    public bool IsCounted { get; set; }

    public decimal SystemQuantity { get; set; }
    public decimal CountQuantity { get; set; }
    public decimal Difference { get; set; }

    /// <summary>Bitiş tarihi itibarıyla şubedeki yürüyen ortalama birim maliyet.</summary>
    public decimal UnitCost { get; set; }

    public decimal DifferenceAmount => Difference * UnitCost;
}
