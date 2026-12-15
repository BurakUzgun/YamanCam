using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

[Table("App_PurchaseInvoiceLine")]
public class AppPurchaseInvoiceLine
{
    [Key]
    public int RecId { get; set; }

    public int InvoiceId { get; set; }

    public int LineNo { get; set; }

    public int StockId { get; set; }

    /// <summary>Satır birimi (varsayılanı stok kartındaki birim). Bilgi amaçlıdır;
    /// miktar stok birimi üzerinden değerlendirilir.</summary>
    public int? StockUnitId { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal Quantity { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal UnitPrice { get; set; }

    /// <summary>Satır indirim oranı (%). Birim fiyata uygulanır.</summary>
    [Column(TypeName = "decimal(13,10)")]
    public decimal DiscountRate { get; set; }

    /// <summary>Satır indirim tutarı (döviz): Miktar x Birim Fiyat x İndirim % / 100.
    /// NetAmount indirim düşülmüş tutardır.</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal DiscountAmount { get; set; }

    [Column(TypeName = "decimal(13,10)")]
    public decimal VatRate { get; set; }

    public int? WithholdingDefinitionId { get; set; }

    [Column(TypeName = "decimal(13,10)")]
    public decimal WithholdingRate { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal VatAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal WithholdingAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal NetVatAmount { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalAmount { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(InvoiceId))]
    public AppPurchaseInvoice? Invoice { get; set; }

    [ForeignKey(nameof(StockId))]
    public AppStock? Stock { get; set; }

    [ForeignKey(nameof(StockUnitId))]
    public AppStockUnit? StockUnit { get; set; }

    [ForeignKey(nameof(WithholdingDefinitionId))]
    public AppVatWithholdingDefinition? WithholdingDefinition { get; set; }
}
