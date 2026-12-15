using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Stok Ek Bilgiler tanımı (eski sistemdeki STOKEKBILGI). Stok kartında Ek Bilgi
/// alanında seçilir; stokları serbest bir ölçüte göre (ör. şube, kullanım yeri) işaretlemek için kullanılır.
/// </summary>
[Table("App_StockExtraInfo")]
public class AppStockExtraInfo
{
    [Key]
    public int RecId { get; set; }

    [StringLength(50)]
    public string InfoName { get; set; } = string.Empty;

    [StringLength(200)]
    public string? Description { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedDate { get; set; }
}
