using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Stokları Birleştir işleminin bir satırı: kaynak stoğun birleştirme tarihindeki şube
/// bakiyesi (miktar + yürüyen ortalama maliyet), stok kartındaki Birleştirme Kodu'nda
/// (MergeStockId) gösterilen hedef stoğa aktarılır. Stok hareketlerinde kaynak için
/// "Birleştirme Çıkış", hedef için "Birleştirme Giriş" satırı üretir.
/// </summary>
[Table("App_StockMergeLine")]
public class AppStockMergeLine
{
    [Key]
    public int RecId { get; set; }

    public int MergeId { get; set; }

    public int LineNo { get; set; }

    /// <summary>Birleştirilen (bakiyesi sıfırlanan) stok.</summary>
    public int SourceStockId { get; set; }

    /// <summary>Bakiyenin aktarıldığı stok (kaynak stoğun MergeStockId'si).</summary>
    public int TargetStockId { get; set; }

    /// <summary>Aktarılan miktar (kaynak stoğun birleştirme tarihindeki bakiyesi).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal Quantity { get; set; }

    /// <summary>Kaynak stoğun birleştirme tarihindeki yürüyen ortalama birim maliyeti.</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal UnitCost { get; set; }

    /// <summary>Aktarılan maliyet tutarı (Quantity x UnitCost).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalAmount { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(MergeId))]
    public AppStockMerge? Merge { get; set; }

    [ForeignKey(nameof(SourceStockId))]
    public AppStock? SourceStock { get; set; }

    [ForeignKey(nameof(TargetStockId))]
    public AppStock? TargetStock { get; set; }
}
