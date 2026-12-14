namespace YamanCam.Web.Services;

public interface IDatabaseBootstrapService
{
    Task EnsureInitializedIfNeededAsync(CancellationToken cancellationToken = default);

    /// <summary>Şema betiğini verilen bağlantıdaki veritabanına uygular (dönem devri).</summary>
    Task ApplySchemaAsync(string connectionString, CancellationToken cancellationToken = default);
}
