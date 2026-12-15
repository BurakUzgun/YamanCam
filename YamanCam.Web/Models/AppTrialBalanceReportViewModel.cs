namespace YamanCam.Web.Models;

/// <summary>
/// Mizan raporu. Her hesap, kodu kendi koduyla başlayan alt hesapların hareketlerini de
/// kapsar. Faturalar muhasebe fişi üretmediğinden yalnızca cari tarafına yansır; bu yüzden
/// mizan genel toplamında borç ve alacak eşit olmayabilir (cari mizanı).
/// </summary>
public class AppTrialBalanceReportViewModel
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? MaxLevel { get; set; }
    public bool ShowZero { get; set; }
    public int? WorkPlaceId { get; set; }

    /// <summary>Hesap kodu aralığı başlangıcı (dahil).</summary>
    public string? CodeFrom { get; set; }

    /// <summary>Hesap kodu aralığı bitişi (dahil, alt hesaplarıyla birlikte).</summary>
    public string? CodeTo { get; set; }

    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> WorkPlaceOptions { get; set; } = new();

    public List<int> LevelOptions { get; set; } = new();
    public List<AppTrialBalanceRowViewModel> Rows { get; set; } = new();

    /// <summary>Genel toplam: tüm hareketlerin toplamı (üst/alt hesaplar iki kez sayılmaz).</summary>
    public AppTrialBalanceRowViewModel Total { get; set; } = new();
}

public class AppTrialBalanceRowViewModel
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public int Level { get; set; }
    public bool IsGroup { get; set; }
    public string? CurrencyCode { get; set; }

    public decimal PeriodDebit { get; set; }
    public decimal PeriodCredit { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }

    public decimal Balance => TotalDebit - TotalCredit;
    public decimal DebitBalance => Balance > 0 ? Balance : 0m;
    public decimal CreditBalance => Balance < 0 ? -Balance : 0m;

    /// <summary>Hesap dövizindeki bakiye (yalnızca dövizli hesaplar, hesap dövizindeki hareketler).</summary>
    public decimal? CurrencyBalance { get; set; }

    public bool HasAnyValue => PeriodDebit != 0 || PeriodCredit != 0 || TotalDebit != 0 || TotalCredit != 0;
}
