using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YamanCam.Web.Models;

/// <summary>
/// Yönetim Gideri Dağıtımı satırı: bir üretim fişi satırının aldığı gider payı. Stok
/// hareketlerinde mamül için, üretim tarihinde, miktarı sıfır "Yönetim Gideri Payı" üretir.
/// </summary>
[Table("App_OverheadDistributionLine")]
public class AppOverheadDistributionLine
{
    [Key]
    public int RecId { get; set; }

    public int DistributionId { get; set; }

    public int LineNo { get; set; }

    /// <summary>Payın dağıtıldığı üretim fişi.</summary>
    public int ProductionVoucherId { get; set; }

    /// <summary>Üretim fişinin Üretim Tarihi (maliyet hareketi bu tarihte oluşur).</summary>
    public DateTime ProductionDate { get; set; }

    public int RawMaterialStockId { get; set; }

    public int ProductStockId { get; set; }

    [Column(TypeName = "decimal(28,10)")]
    public decimal RawMaterialQuantity { get; set; }

    /// <summary>Hammaddenin birim ağırlığı (Üretim Ağırlığı; yoksa 1).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal UnitWeight { get; set; }

    /// <summary>Dağıtım anahtarı: RawMaterialQuantity x UnitWeight.</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal TotalWeight { get; set; }

    /// <summary>Satırın gider payı (mamül maliyetine eklenen tutar).</summary>
    [Column(TypeName = "decimal(28,10)")]
    public decimal Amount { get; set; }

    public DateTime? CreatedDate { get; set; }

    [ForeignKey(nameof(DistributionId))]
    public AppOverheadDistribution? Distribution { get; set; }

    [ForeignKey(nameof(ProductionVoucherId))]
    public AppProductionVoucher? ProductionVoucher { get; set; }

    [ForeignKey(nameof(RawMaterialStockId))]
    public AppStock? RawMaterialStock { get; set; }

    [ForeignKey(nameof(ProductStockId))]
    public AppStock? ProductStock { get; set; }
}
