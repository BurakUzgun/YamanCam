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
    Task<AppAccountStatementViewModel?> BuildStatementAsync(int accountId, DateTime? startDate, DateTime? endDate, int? workPlaceId = null);

    /// <summary>
    /// Birden çok hesabın ekstresini tek seferde hazırlar (hareketler bir kez okunur).
    /// <paramref name="workPlaceId"/> verilirse yalnızca o şubenin hareketleri (devir dahil) alınır.
    /// Sonuç, <paramref name="accountIds"/> sırasıyla döner; bulunamayan hesaplar atlanır.
    /// </summary>
    Task<List<AppAccountStatementViewModel>> BuildStatementsAsync(IReadOnlyList<int> accountIds, DateTime? startDate, DateTime? endDate, int? workPlaceId = null);

    /// <summary>Hesap kodu önekine göre (alt hesaplar dahil) TL bakiyeleri.</summary>
    Task<Dictionary<int, decimal>> BuildBalancesAsync();
}
