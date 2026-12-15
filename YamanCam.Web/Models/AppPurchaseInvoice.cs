using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

[Table("App_PurchaseInvoice")]
public class AppPurchaseInvoice
{
    [Key]
    public int RecId { get; set; }

    [StringLength(50)]
    public string InvoiceNo { get; set; } = string.Empty;

    public DateTime InvoiceDate { get; set; }

    public DateTime TransactionDate { get; set; }

    public int? CompanyId { get; set; }

    public int? WorkPlaceId { get; set; }

    public int AccountId { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary>Özel Kod (eski sistemde FATURA.OzelKod1): faturayı gruplamak/işaretlemek için serbest metin.</summary>
    [StringLength(50)]
    public string? SpecialCode { get; set; }

    [StringLength(3)]
    public string CurrencyCode { get; set; } = "TRY";

    [Column(TypeName = "decimal(28,10)")]
    public decimal ExchangeRate { get; set; } = 1m;

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetAmount { get; set; }

    /// <summary>Satır indirimlerinin toplamı (döviz). NetAmount + DiscountAmount = brüt tutar.</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal DiscountAmount { get; set; }

    /// <summary>Satır indirimlerinin toplamı (TL).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal DiscountAmountTRY { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal VatAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal WithholdingAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetVatAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetAmountTRY { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal VatAmountTRY { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal WithholdingAmountTRY { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetVatAmountTRY { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalAmountTRY { get; set; }

    /// <summary>
    /// true ise bu kayıt Alış İade Faturası'dır (AppPurchaseReturnInvoicesController),
    /// aksi halde normal Alış Faturası'dır (AppPurchaseInvoicesController). Aynı
    /// tablo/alanları paylaşırlar, yalnızca bu bayrakla ayrılırlar.
    /// </summary>
    public bool IsReturn { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(CompanyId))]
    public AppCompany? Company { get; set; }

    [ForeignKey(nameof(WorkPlaceId))]
    public AppWorkPlace? WorkPlace { get; set; }

    [ForeignKey(nameof(AccountId))]
    public AppAccountPlan? Account { get; set; }

    public List<AppPurchaseInvoiceLine> Lines { get; set; } = new();
}
