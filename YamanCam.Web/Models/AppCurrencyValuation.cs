using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Kur Değerlemesi. Değerleme tarihindeki kurlarla dövizli hesapların döviz bakiyeleri TL'ye
/// çevrilir; TL bakiyeyle arasındaki fark kur farkı gelir/gider hesabına bir Mahsup Fişi ile
/// aktarılır. Oluşturulan fiş JournalVoucherId ile bağlıdır.
/// </summary>
[Table("App_CurrencyValuation")]
public class AppCurrencyValuation
{
    [Key]
    public int RecId { get; set; }

    public DateTime ValuationDate { get; set; }

    /// <summary>Kur farkı geliri hesabı (ör. 646).</summary>
    public int GainAccountId { get; set; }

    /// <summary>Kur farkı gideri hesabı (ör. 656).</summary>
    public int LossAccountId { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    public int? JournalVoucherId { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(GainAccountId))]
    public AppAccountPlan? GainAccount { get; set; }

    [ForeignKey(nameof(LossAccountId))]
    public AppAccountPlan? LossAccount { get; set; }

    [ForeignKey(nameof(JournalVoucherId))]
    public AppJournalVoucher? JournalVoucher { get; set; }

    public List<AppCurrencyValuationRate> Rates { get; set; } = new();
}

[Table("App_CurrencyValuationRate")]
public class AppCurrencyValuationRate
{
    [Key]
    public int RecId { get; set; }

    public int ValuationId { get; set; }

    [StringLength(3)]
    public string CurrencyCode { get; set; } = string.Empty;

    [Column(TypeName = "decimal(28,10)")]
    public decimal ExchangeRate { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(ValuationId))]
    public AppCurrencyValuation? Valuation { get; set; }
}
