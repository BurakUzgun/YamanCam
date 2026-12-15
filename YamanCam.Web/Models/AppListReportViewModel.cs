using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

/// <summary>
/// Eski sistemdeki liste raporları (Alış / Satış / Gümrük Nakliye Faturaları, Mahsup /
/// Tahsilat / Tediye Fişleri): şube gruplu, şube ara toplamlı, yazdırılabilir.
/// </summary>
public static class AppListReportKinds
{
    public const string Purchase = "alis";
    public const string Sales = "satis";
    public const string Freight = "nakliye";
    public const string Journal = "mahsup";
    public const string Receipt = "tahsilat";
    public const string Payment = "tediye";

    public static readonly (string Kind, string Title)[] All =
    {
        (Purchase, "Alış Faturaları"),
        (Sales, "Satış Faturaları"),
        (Freight, "Gümrük Nakliye Faturaları"),
        (Journal, "Mahsup Fişleri"),
        (Receipt, "Tahsilat Fişleri"),
        (Payment, "Tediye Fişleri")
    };

    public static bool IsInvoice(string kind) => kind is Purchase or Sales or Freight;

    public static string TitleOf(string kind) => All.FirstOrDefault(x => x.Kind == kind).Title ?? "Liste Raporu";
}

public class AppListReportViewModel
{
    public string Kind { get; set; } = AppListReportKinds.Purchase;
    public string Title => AppListReportKinds.TitleOf(Kind);
    public bool IsInvoice => AppListReportKinds.IsInvoice(Kind);

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? WorkPlaceId { get; set; }
    public string? WorkPlaceName { get; set; }

    public List<SelectListItem> WorkPlaceOptions { get; set; } = new();
    public List<AppListReportRowViewModel> Rows { get; set; } = new();
}

public class AppListReportRowViewModel
{
    public DateTime Date { get; set; }
    public string WorkPlaceName { get; set; } = "-";
    public string DocumentNo { get; set; } = string.Empty;
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Faturalar: Matrah / Net KDV / Genel Tutar (TL).</summary>
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }

    /// <summary>Fişler: Borç / Alacak (TL).</summary>
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
