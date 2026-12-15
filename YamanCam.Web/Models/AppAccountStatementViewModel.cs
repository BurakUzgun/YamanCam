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
}

/// <summary>Raporlar > Cari Raporlar > Cari Extre ekranı.</summary>
public class AppAccountStatementReportViewModel
{
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public string? WorkPlaceName { get; set; }

    /// <summary>Cari Adı: tek hesap seçimi. Seçilirse aralık alanları dikkate alınmaz.</summary>
    public int? AccountId { get; set; }

    /// <summary>Cari Başlangıç / Cari Bitiş: hesap kodu aralığı.</summary>
    public int? AccountStartId { get; set; }
    public int? AccountEndId { get; set; }

    /// <summary>Rapor çalıştırıldı mı (filtre formu gönderildi mi).</summary>
    public bool HasRun { get; set; }

    /// <summary>Rapor Türü: Cari Ekstre Detay / Cari Ekstre Özet (eski CariEkstre.fr3).</summary>
    public string ReportType { get; set; } = AppAccountStatementReportTypes.Detail;

    public bool IsSummary => ReportType == AppAccountStatementReportTypes.Summary;

    public List<AppAccountStatementViewModel> Statements { get; set; } = new();

    public decimal TotalOpening => Statements.Sum(x => x.OpeningBalance);
    public decimal TotalDebit => Statements.Sum(x => x.TotalDebit);
    public decimal TotalCredit => Statements.Sum(x => x.TotalCredit);
    public decimal TotalClosing => Statements.Sum(x => x.ClosingBalance);

    public List<SelectListItem> AccountOptions { get; set; } = new();
    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();

    /// <summary>
    /// Dönem hareketlerinin şube + hesap + döviz başına toplamı (Özet türü). Eski rapordaki
    /// gibi devir içermez; Bakiye dönem içi Borç - Alacak farkıdır.
    /// </summary>
    public List<AppAccountStatementSummaryRow> BuildSummaryRows() =>
        Statements
            .SelectMany(s => s.Items.Select(i => new { s, i }))
            .GroupBy(x => new
            {
                WorkPlace = x.i.WorkPlaceName ?? "-",
                x.s.AccountCode,
                x.s.AccountName,
                Currency = string.IsNullOrWhiteSpace(x.i.CurrencyCode) ? "TRY" : x.i.CurrencyCode.Trim().ToUpperInvariant()
            })
            .Select(g => new AppAccountStatementSummaryRow
            {
                WorkPlaceName = g.Key.WorkPlace,
                AccountCode = g.Key.AccountCode,
                AccountName = g.Key.AccountName,
                CurrencyCode = g.Key.Currency,
                Debit = g.Sum(x => x.i.DebitAmount),
                Credit = g.Sum(x => x.i.CreditAmount),
                CurrencyDebit = g.Sum(x => x.i.CurrencyDebitAmount),
                CurrencyCredit = g.Sum(x => x.i.CurrencyCreditAmount)
            })
            .OrderBy(x => x.WorkPlaceName, StringComparer.CurrentCulture)
            .ThenBy(x => x.AccountCode, StringComparer.Ordinal)
            .ThenBy(x => x.CurrencyCode, StringComparer.Ordinal)
            .ToList();

    /// <summary>Dönem hareketlerinin şube (ve döviz) bazında ara toplamları.</summary>
    public List<AppAccountStatementSummaryRow> BuildBranchTotals() =>
        BuildSummaryRows()
            .GroupBy(x => new { x.WorkPlaceName, x.CurrencyCode })
            .Select(g => new AppAccountStatementSummaryRow
            {
                WorkPlaceName = g.Key.WorkPlaceName,
                CurrencyCode = g.Key.CurrencyCode,
                Debit = g.Sum(x => x.Debit),
                Credit = g.Sum(x => x.Credit),
                CurrencyDebit = g.Sum(x => x.CurrencyDebit),
                CurrencyCredit = g.Sum(x => x.CurrencyCredit)
            })
            .ToList();
}

public static class AppAccountStatementReportTypes
{
    public const string Detail = "Cari Ekstre Detay";
    public const string Summary = "Cari Ekstre Özet";

    public static readonly string[] All = { Detail, Summary };
}

public class AppAccountStatementSummaryRow
{
    public string WorkPlaceName { get; set; } = "-";
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = "TRY";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal Balance => Debit - Credit;
    public decimal CurrencyDebit { get; set; }
    public decimal CurrencyCredit { get; set; }
    public decimal CurrencyBalance => CurrencyDebit - CurrencyCredit;
    public bool IsTry => CurrencyCode == "TRY" || CurrencyCode == "TL";
}
