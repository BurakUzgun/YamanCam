using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Sayım Kaydı başlığı. Bir şubede belirli bir dönem (başlangıç - bitiş tarihi) için
/// yapılan stok sayımını temsil eder. Satırlarda her stok için sayım miktarı tutulur.
/// Fiş üzerinde döviz/KDV/tutar yoktur. Yapı AppStockOpening / AppStockIssue ile aynıdır.
/// </summary>
[Table("App_StockCount")]
public class AppStockCount
{
    [Key]
    public int RecId { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    public int? WorkPlaceId { get; set; }

    /// <summary>Sayım farkından oluşturulan Sayım Eksiği (Stok Çıkış Fişi).</summary>
    public int? DifferenceIssueId { get; set; }

    /// <summary>Sayım farkından oluşturulan Sayım Fazlası (Stok Açılış Fişi).</summary>
    public int? DifferenceOpeningId { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(WorkPlaceId))]
    public AppWorkPlace? WorkPlace { get; set; }

    [ForeignKey(nameof(DifferenceIssueId))]
    public AppStockIssue? DifferenceIssue { get; set; }

    [ForeignKey(nameof(DifferenceOpeningId))]
    public AppStockOpening? DifferenceOpening { get; set; }

    public List<AppStockCountLine> Lines { get; set; } = new();
}
