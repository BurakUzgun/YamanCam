using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

public class AppAccountStatementItemViewModel
{
    public DateTime VoucherDate { get; set; }
    public string VoucherType { get; set; } = string.Empty;
    public string VoucherTypeLabel { get; set; } = string.Empty;
    public string VoucherControllerName { get; set; } = string.Empty;
    public int VoucherRecId { get; set; }
    public string VoucherNo { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? WorkPlaceName { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public decimal RunningBalance { get; set; }

    public string CurrencyCode { get; set; } = "TRY";
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal CurrencyDebitAmount { get; set; }
    public decimal CurrencyCreditAmount { get; set; }

    /// <summary>
    /// Hesabın döviz cinsinden yürüyen bakiyesi (yalnızca hesap dövizindeki hareketler
    /// toplanır). Hesap TRY ise null.
    /// </summary>
    public decimal? RunningCurrencyBalance { get; set; }
}

public class AppAccountStatementViewModel
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public bool IsGroupAccount { get; set; }

    /// <summary>Hesap kartındaki döviz (TRY değilse döviz bakiyesi gösterilir).</summary>
    public string? AccountCurrencyCode { get; set; }
    public bool HasCurrencyBalance { get; set; }

    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    /// <summary>Başlangıç tarihinden önceki hareketlerin bakiyesi (devir).</summary>
    public decimal OpeningBalance { get; set; }
    public decimal OpeningCurrencyBalance { get; set; }

    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public decimal ClosingBalance { get; set; }

    public decimal TotalCurrencyDebit { get; set; }
    public decimal TotalCurrencyCredit { get; set; }
    public decimal ClosingCurrencyBalance { get; set; }

    public IReadOnlyList<AppAccountStatementItemViewModel> Items { get; set; } = Array.Empty<AppAccountStatementItemViewModel>();

    /// <summary>
    /// true: Raporlar > Cari Extre ekranından açıldı (hesap seçimi formda).
    /// false: Hesap Planı listesindeki Extre butonundan açıldı.
    /// </summary>
    public bool IsReportMode { get; set; }
    public List<SelectListItem> AccountOptions { get; set; } = new();
}
