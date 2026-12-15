using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Yönetim Gideri Stok Dağıtımı (eski sistemde yongiddagstok + BlgcVW_YONMALIYET).
/// Seçilen şube ve tarih aralığında, kodu verilen öneklerle başlayan gider hesaplarının
/// (varsayılan 730) o şubeye ait borç toplamı, aynı aralıktaki üretim satırlarına KG payına
/// göre dağıtılır. KG = hammadde miktarı x hammaddenin Üretim Ağırlığı (ağırlık yoksa 1).
/// Her satır, mamül stoğuna miktarı sıfır olan bir "Yönetim Gideri Payı" maliyet hareketi
/// üretir; böylece mamülün yürüyen ortalama maliyetine eklenir.
/// Satırlar kayıt anındaki değerlerle saklanır; sonradan değişen üretim/gider kayıtları
/// ancak "Yeniden Hesapla" ile yansır.
/// </summary>
[Table("App_OverheadDistribution")]
public class AppOverheadDistribution
{
    [Key]
    public int RecId { get; set; }

    public int WorkPlaceId { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    /// <summary>Gider hesap kodu önekleri, virgülle ayrılmış (ör. "730").</summary>
    [StringLength(200)]
    public string AccountCodes { get; set; } = "730";

    /// <summary>Dağıtılan gider toplamı (şubenin aralıktaki borç toplamı).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalExpense { get; set; }

    /// <summary>Dağıtım anahtarı toplamı (üretim satırlarının KG toplamı).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalWeight { get; set; }

    /// <summary>KG başına gider (TotalExpense / TotalWeight).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal UnitExpense { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary>İşlemin yapıldığı (son hesaplandığı) an.</summary>
    public DateTime ProcessDate { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(WorkPlaceId))]
    public AppWorkPlace? WorkPlace { get; set; }

    public List<AppOverheadDistributionLine> Lines { get; set; } = new();
}
