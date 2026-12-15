namespace YamanCam.Web.Models;

/// <summary>
/// Bir hesabın tek bir hareketi (fiş satırı ya da fatura). TL tutarlar DebitAmount /
/// CreditAmount, belge dövizindeki tutarlar CurrencyDebitAmount / CurrencyCreditAmount.
/// </summary>
public class AppAccountMovement
{
    public int AccountId { get; set; }
    public DateTime Date { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public string SourceController { get; set; } = string.Empty;
    public int SourceRecId { get; set; }
    public int SourceLineNo { get; set; }
    public string DocumentNo { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public int? WorkPlaceId { get; set; }
    public string? WorkPlaceName { get; set; }
    public string? Description { get; set; }

    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }

    public string CurrencyCode { get; set; } = "TRY";
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal CurrencyDebitAmount { get; set; }
    public decimal CurrencyCreditAmount { get; set; }
}

public static class AppAccountMovementSources
{
    public const string Journal = "Mahsup Fişi";
    public const string Payment = "Tediye Fişi";
    public const string Receipt = "Tahsilat Fişi";
    public const string Purchase = "Alış Faturası";
    public const string PurchaseReturn = "Alış İade Faturası";
    public const string Sales = "Satış Faturası";
    public const string SalesReturn = "Satış İade Faturası";
    public const string Freight = "Gümrük Nakliye Faturası";

    public static readonly string[] All = { Journal, Payment, Receipt, Purchase, PurchaseReturn, Sales, SalesReturn, Freight };

    public static string FromVoucherType(string voucherType) => voucherType switch
    {
        AppJournalVoucherTypes.Tediye => Payment,
        AppJournalVoucherTypes.Tahsilat => Receipt,
        _ => Journal
    };

    public static string ControllerFor(string sourceType) => sourceType switch
    {
        Payment => "AppPaymentVouchers",
        Receipt => "AppReceiptVouchers",
        Purchase => "AppPurchaseInvoices",
        PurchaseReturn => "AppPurchaseReturnInvoices",
        Sales => "AppSalesInvoices",
        SalesReturn => "AppSalesReturnInvoices",
        Freight => "AppCustomsFreightInvoices",
        _ => "AppJournalVouchers"
    };
}
