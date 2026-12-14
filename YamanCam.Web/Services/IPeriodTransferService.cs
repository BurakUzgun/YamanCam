using YamanCam.Web.Models;

namespace YamanCam.Web.Services;

public interface IPeriodTransferService
{
    /// <summary>Bağlı olunan (kaynak) veritabanının adı.</summary>
    string SourceDatabase { get; }

    /// <summary>Devir tarihinden önceki hareketlerden devredilecek stok ve hesap bakiyelerini hesaplar.</summary>
    Task<AppPeriodTransferPreview> BuildPreviewAsync(DateTime transferDate, int balanceAccountId, string? excludedAccountCodes);

    /// <summary>Hedef veritabanının var olup olmadığını ve içeriğini özetler.</summary>
    Task<(bool Exists, string Status)> GetTargetStatusAsync(string targetDatabase, CancellationToken cancellationToken = default);

    /// <summary>Hedef veritabanını hazırlar, tanımları kopyalar ve devir belgelerini yazar.</summary>
    Task<List<string>> ExecuteAsync(string targetDatabase, AppPeriodTransferPreview preview, CancellationToken cancellationToken = default);
}
