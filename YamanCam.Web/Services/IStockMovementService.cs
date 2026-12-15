using YamanCam.Web.Models;

namespace YamanCam.Web.Services;

public interface IStockMovementService
{
    /// <summary>
    /// Stok hareketlerini hesaplar. <paramref name="stockId"/> verilmezse tüm stokların
    /// hareketleri döner (raporlar için).
    /// </summary>
    Task<List<AppStockDetailLineViewModel>> BuildMovementsAsync(int? stockId = null);

    /// <summary>
    /// Stoğun verilen şubedeki, <paramref name="asOfDate"/> günü sonu itibarıyla bakiye
    /// miktarını ve yürüyen ortalama birim maliyetini döner. Bakiye sıfırlanmışsa son bilinen
    /// birim maliyet kullanılır. <paramref name="exclude"/> ile hesaba katılmayacak hareketler
    /// (ör. düzeltilen fişin kendi satırları) verilebilir.
    /// </summary>
    Task<StockUnitCostInfo> GetUnitCostAsync(
        int stockId,
        int workPlaceId,
        DateTime asOfDate,
        Func<AppStockDetailLineViewModel, bool>? exclude = null);
}

/// <summary>Şube bazında bakiye miktarı ve yürüyen ortalama birim maliyet.</summary>
public sealed record StockUnitCostInfo(decimal Quantity, decimal UnitCost);
