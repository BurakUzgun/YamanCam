using YamanCam.Web.Models;

namespace YamanCam.Web.Services;

public interface IStockMovementService
{
    /// <summary>
    /// Stok hareketlerini hesaplar. <paramref name="stockId"/> verilmezse tüm stokların
    /// hareketleri döner (raporlar için).
    /// </summary>
    Task<List<AppStockDetailLineViewModel>> BuildMovementsAsync(int? stockId = null);
}
