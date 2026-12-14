using YamanCam.Web.Models;

namespace YamanCam.Web.Services;

public interface IAccountMovementService
{
    /// <summary>
    /// Hesap hareketlerini (fişler + faturalar) döndürür. <paramref name="accountIds"/>
    /// verilmezse tüm hesapların hareketleri döner.
    /// </summary>
    Task<List<AppAccountMovement>> BuildMovementsAsync(IReadOnlyCollection<int>? accountIds = null);

    /// <summary>
    /// Hesap ekstresini (devir + tarih aralığındaki hareketler, TL ve döviz yürüyen bakiye)
    /// hazırlar. Üst hesapta alt hesapların hareketleri de dahildir. Hesap yoksa null.
    /// </summary>
    Task<AppAccountStatementViewModel?> BuildStatementAsync(int accountId, DateTime? startDate, DateTime? endDate);

    /// <summary>Hesap kodu önekine göre (alt hesaplar dahil) TL bakiyeleri.</summary>
    Task<Dictionary<int, decimal>> BuildBalancesAsync();
}
