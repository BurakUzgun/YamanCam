using System.Data;
using System.Text.RegularExpressions;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Services;

/// <summary>
/// Dönem Devri: bağlı olunan (kaynak) yıl veritabanındaki tanımları ve kapanış bakiyelerini
/// yeni yıl veritabanına aktarır.
///   1. Hedef veritabanı yoksa aynı SQL sunucusunda oluşturulur, şema betiği uygulanır.
///   2. Tanım tabloları (şirket, şube, kullanıcı, yetki, ayar, KDV, hesap planı, stok grubu,
///      birimi, stok kartı, üretim tanımı) aynı RecId'lerle kopyalanır. Hedefte aynı RecId
///      zaten varsa satır atlanır (hedefte yapılan değişiklikler korunur); kodu farklıysa
///      (başka bir kayıt) işlem hiçbir şey yazılmadan durdurulur.
///   3. Devir tarihinden önceki hareketlerden:
///      - her şube için bir "Devir Girişi" Stok Açılış Fişi (kalan miktar x yürüyen ortalama
///        maliyet; StockMovementService),
///      - her döviz cinsi için bir açılış Mahsup Fişi (hesap TL ve döviz bakiyeleri;
///        AccountMovementService) yazılır. Faturalar tek taraflı olduğundan ve gelir/gider
///        hesapları devredilmediğinden oluşan borç/alacak farkı Devir Fark Hesabı'na yazılır.
///   Belge numaraları "DEVIR-" ile başlar. Devir tekrar çalıştırılırsa hedefteki DEVIR
///   belgeleri silinip yeniden yazılır; hedefe girilmiş diğer kayıtlara dokunulmaz.
/// </summary>
public class PeriodTransferService : IPeriodTransferService
{
    public const string VoucherPrefix = "DEVIR-";
    public const string SpecialCode = "DONEM-DEVRI";

    /// <summary>Kopyalanan tanım tabloları ve çakışma kontrolünde kullanılan kod sütunu.</summary>
    private static readonly (string Table, string? CodeColumn)[] MasterTables =
    {
        ("App_Company", null),
        ("App_WorkPlace", "WorkPlaceCode"),
        ("App_User", "Code"),
        ("App_UserWorkPlace", null),
        ("App_UserRight", null),
        ("App_Setting", null),
        ("App_VatDefinition", null),
        ("App_VatWithholdingDefinition", null),
        ("App_AccountPlan", "AccountCode"),
        ("App_StockGroup", null),
        ("App_StockUnit", null),
        ("App_StockExtraInfo", "InfoName"),
        ("App_Stock", "StockCode"),
        ("App_ProductionDefinition", null)
    };

    private static readonly Regex DatabaseNamePattern = new("^[A-Za-z0-9_]{1,100}$", RegexOptions.Compiled);

    private readonly ApplicationDbContext _context;
    private readonly IStockMovementService _stockMovementService;
    private readonly IAccountMovementService _accountMovementService;
    private readonly ISqlConnectionSettingsService _sqlSettingsService;
    private readonly IDatabaseBootstrapService _bootstrapService;

    public PeriodTransferService(
        ApplicationDbContext context,
        IStockMovementService stockMovementService,
        IAccountMovementService accountMovementService,
        ISqlConnectionSettingsService sqlSettingsService,
        IDatabaseBootstrapService bootstrapService)
    {
        _context = context;
        _stockMovementService = stockMovementService;
        _accountMovementService = accountMovementService;
        _sqlSettingsService = sqlSettingsService;
        _bootstrapService = bootstrapService;
    }

    public string SourceDatabase => _sqlSettingsService.GetSettings().Database ?? string.Empty;

    public static bool IsValidDatabaseName(string? name) => name is not null && DatabaseNamePattern.IsMatch(name);

    public async Task<AppPeriodTransferPreview> BuildPreviewAsync(DateTime transferDate, int balanceAccountId, string? excludedAccountCodes)
    {
        transferDate = transferDate.Date;

        /* Stoklar */
        var stocks = await _context.AppStocks.AsNoTracking()
            .Select(x => new { x.RecId, x.StockCode, x.StockName, x.StockUnitId })
            .ToDictionaryAsync(x => x.RecId);
        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToDictionaryAsync(x => x.RecId);

        var stockMovements = await _stockMovementService.BuildMovementsAsync();
        var stockLines = BuildStockLines(stockMovements, transferDate);
        foreach (var line in stockLines)
        {
            if (stocks.TryGetValue(line.StockId, out var stock))
            {
                line.StockCode = stock.StockCode;
                line.StockName = stock.StockName;
                line.StockUnitId = stock.StockUnitId;
            }

            if (line.WorkPlaceId.HasValue && workPlaces.TryGetValue(line.WorkPlaceId.Value, out var workPlace))
            {
                line.WorkPlaceCode = workPlace.WorkPlaceCode;
                line.WorkPlaceName = workPlace.WorkPlaceName;
            }
        }

        /* Hesaplar */
        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName, x.CurrencyCode })
            .ToDictionaryAsync(x => x.RecId);

        var balances = (await _accountMovementService.BuildMovementsAsync())
            .Where(x => x.Date < transferDate && accounts.ContainsKey(x.AccountId))
            .GroupBy(x => x.AccountId)
            .Select(g =>
            {
                var account = accounts[g.Key];
                var currency = AccountMovementService.IsTry(account.CurrencyCode) ? "TRY" : account.CurrencyCode.Trim().ToUpperInvariant();
                return new AppPeriodTransferAccountBalance
                {
                    AccountId = g.Key,
                    AccountCode = account.AccountCode,
                    AccountName = account.AccountName,
                    CurrencyCode = currency,
                    TryBalance = g.Sum(x => x.DebitAmount - x.CreditAmount),
                    CurrencyBalance = currency == "TRY"
                        ? 0m
                        : g.Where(x => string.Equals(x.CurrencyCode, currency, StringComparison.OrdinalIgnoreCase))
                            .Sum(x => x.CurrencyDebitAmount - x.CurrencyCreditAmount)
                };
            })
            .ToList();

        var excludedCodes = ProductionReportCalculator.ParseCodes(excludedAccountCodes);
        var excluded = balances.Where(x => excludedCodes.Any(c => AccountMovementService.IsInScope(c, x.AccountCode))).ToList();
        var included = balances.Except(excluded).ToList();

        var balanceAccount = accounts.TryGetValue(balanceAccountId, out var b)
            ? new AppPeriodTransferAccountBalance { AccountId = b.RecId, AccountCode = b.AccountCode, AccountName = b.AccountName }
            : new AppPeriodTransferAccountBalance { AccountId = balanceAccountId };

        return new AppPeriodTransferPreview
        {
            TransferDate = transferDate,
            StockLines = stockLines
                .OrderBy(x => x.WorkPlaceCode)
                .ThenBy(x => x.StockCode, StringComparer.Ordinal)
                .ToList(),
            Vouchers = BuildAccountVouchers(included, balanceAccount, transferDate.Year),
            ExcludedBalance = excluded.Sum(x => x.TryBalance),
            ExcludedAccountCount = excluded.Count(x => x.TryBalance != 0)
        };
    }

    /// <summary>
    /// Devir tarihinden önceki stok hareketlerinden stok + şube bazında kalan miktarı ve
    /// yürüyen ortalama birim maliyeti bulur. Bakiye sıfırsa satır üretilmez.
    /// </summary>
    public static List<AppPeriodTransferStockLine> BuildStockLines(IEnumerable<AppStockDetailLineViewModel> movements, DateTime transferDate)
    {
        var result = new List<AppPeriodTransferStockLine>();
        foreach (var group in movements.Where(x => x.TransactionDate < transferDate).GroupBy(x => (x.StockId, x.WorkPlaceId)))
        {
            var lines = StockMovementService.OrderLines(group);
            StockMovementService.ComputeRunningTotals(lines);
            var last = lines[^1];
            if (last.BalanceQuantity == 0)
            {
                continue;
            }

            /* Bakiye sıfırdan geçtiyse son bilinen birim maliyet kullanılır. */
            var unitCost = last.RunningUnitCost != 0
                ? last.RunningUnitCost
                : lines.LastOrDefault(x => x.RunningUnitCost != 0)?.RunningUnitCost ?? 0m;

            result.Add(new AppPeriodTransferStockLine
            {
                StockId = group.Key.StockId,
                WorkPlaceId = group.Key.WorkPlaceId == 0 ? null : group.Key.WorkPlaceId,
                WorkPlaceName = string.IsNullOrWhiteSpace(last.WorkPlaceName) ? "-" : last.WorkPlaceName,
                Quantity = last.BalanceQuantity,
                UnitCost = unitCost,
                Amount = Math.Round(last.BalanceQuantity * unitCost, 2, MidpointRounding.AwayFromZero)
            });
        }

        return result;
    }

    /// <summary>
    /// Hesap bakiyelerinden döviz cinsi başına bir açılış mahsup fişi kurar. Dövizli hesap
    /// döviz bakiyesi varsa kendi döviz fişine (TL ve döviz tutarı ayrı ayrı korunarak),
    /// yoksa TRY fişine yazılır. Her fişin TL farkı Devir Fark Hesabı satırıyla kapatılır.
    /// </summary>
    public static List<AppPeriodTransferVoucher> BuildAccountVouchers(
        IEnumerable<AppPeriodTransferAccountBalance> balances,
        AppPeriodTransferAccountBalance balanceAccount,
        int year)
    {
        var vouchers = new List<AppPeriodTransferVoucher>();
        var groups = balances
            .Where(x => x.TryBalance != 0 || x.CurrencyBalance != 0)
            .GroupBy(x => x.CurrencyCode != "TRY" && x.CurrencyBalance != 0 ? x.CurrencyCode : "TRY")
            .OrderBy(g => g.Key == "TRY" ? 0 : 1)
            .ThenBy(g => g.Key);

        foreach (var group in groups)
        {
            var isTry = group.Key == "TRY";
            var voucher = new AppPeriodTransferVoucher
            {
                VoucherNo = $"{VoucherPrefix}{year}-{group.Key}",
                CurrencyCode = group.Key
            };

            foreach (var balance in group.OrderBy(x => x.AccountCode, StringComparer.Ordinal))
            {
                var currency = isTry ? balance.TryBalance : balance.CurrencyBalance;
                voucher.Lines.Add(new AppPeriodTransferAccountLine
                {
                    AccountId = balance.AccountId,
                    AccountCode = balance.AccountCode,
                    AccountName = balance.AccountName,
                    DebitAmount = Math.Max(balance.TryBalance, 0m),
                    CreditAmount = Math.Max(-balance.TryBalance, 0m),
                    CurrencyDebitAmount = Math.Max(currency, 0m),
                    CurrencyCreditAmount = Math.Max(-currency, 0m)
                });
            }

            /* Fiş kuru bilgi amaçlıdır: TL toplamı / döviz toplamı. */
            var absTry = voucher.Lines.Sum(x => x.DebitAmount + x.CreditAmount);
            var absCurrency = voucher.Lines.Sum(x => x.CurrencyDebitAmount + x.CurrencyCreditAmount);
            voucher.ExchangeRate = isTry || absCurrency == 0 ? 1m : Math.Round(absTry / absCurrency, 6, MidpointRounding.AwayFromZero);

            var diff = voucher.TotalDebit - voucher.TotalCredit;
            if (diff != 0)
            {
                var currencyDiff = isTry ? diff : Math.Round(diff / voucher.ExchangeRate, 2, MidpointRounding.AwayFromZero);
                voucher.Lines.Add(new AppPeriodTransferAccountLine
                {
                    AccountId = balanceAccount.AccountId,
                    AccountCode = balanceAccount.AccountCode,
                    AccountName = balanceAccount.AccountName,
                    IsBalancing = true,
                    DebitAmount = diff < 0 ? -diff : 0m,
                    CreditAmount = diff > 0 ? diff : 0m,
                    CurrencyDebitAmount = currencyDiff < 0 ? -currencyDiff : 0m,
                    CurrencyCreditAmount = currencyDiff > 0 ? currencyDiff : 0m
                });
            }

            vouchers.Add(voucher);
        }

        return vouchers;
    }

    public async Task<(bool Exists, string Status)> GetTargetStatusAsync(string targetDatabase, CancellationToken cancellationToken = default)
    {
        if (!IsValidDatabaseName(targetDatabase))
        {
            return (false, "Geçersiz veritabanı adı.");
        }

        await using var master = new SqlConnection(BuildConnectionString("master"));
        await master.OpenAsync(cancellationToken);
        if (!await DatabaseExistsAsync(master, targetDatabase, cancellationToken))
        {
            return (false, $"{targetDatabase} veritabanı yok; devirde aynı sunucuda oluşturulacak.");
        }

        await using var target = new SqlConnection(BuildConnectionString(targetDatabase));
        await target.OpenAsync(cancellationToken);

        async Task<int> CountAsync(string table, string where = "1=1")
        {
            var sql = $"IF OBJECT_ID(N'dbo.{table}', N'U') IS NULL SELECT 0 ELSE SELECT COUNT(*) FROM dbo.[{table}] WHERE {where}";
            await using var cmd = new SqlCommand(sql, target);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
        }

        var stockCount = await CountAsync("App_Stock");
        var accountCount = await CountAsync("App_AccountPlan");
        var transferDocs = await CountAsync("App_StockOpening", $"VoucherNo LIKE N'{VoucherPrefix}%'")
            + await CountAsync("App_JournalVoucher", $"VoucherNo LIKE N'{VoucherPrefix}%'");
        var otherDocs = await CountAsync("App_JournalVoucher", $"VoucherNo NOT LIKE N'{VoucherPrefix}%'")
            + await CountAsync("App_PurchaseInvoice")
            + await CountAsync("App_SalesInvoice")
            + await CountAsync("App_StockOpening", $"VoucherNo NOT LIKE N'{VoucherPrefix}%'")
            + await CountAsync("App_StockIssue")
            + await CountAsync("App_ProductionVoucher");

        return (true, $"{targetDatabase} veritabanı mevcut: {stockCount} stok kartı, {accountCount} hesap, "
            + $"{transferDocs} önceki devir belgesi (yenilenecek), {otherDocs} yeni dönem belgesi (korunacak).");
    }

    public async Task<List<string>> ExecuteAsync(string targetDatabase, AppPeriodTransferPreview preview, CancellationToken cancellationToken = default)
    {
        if (!IsValidDatabaseName(targetDatabase))
        {
            throw new InvalidOperationException("Geçersiz hedef veritabanı adı.");
        }

        if (string.Equals(targetDatabase, SourceDatabase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Hedef veritabanı, bağlı olunan veritabanıyla aynı olamaz.");
        }

        var messages = new List<string>();

        /* 1. Veritabanı + şema */
        bool created;
        await using (var master = new SqlConnection(BuildConnectionString("master")))
        {
            await master.OpenAsync(cancellationToken);
            created = !await DatabaseExistsAsync(master, targetDatabase, cancellationToken);
            if (created)
            {
                await using var cmd = new SqlCommand($"CREATE DATABASE [{targetDatabase}]", master) { CommandTimeout = 300 };
                await cmd.ExecuteNonQueryAsync(cancellationToken);
                messages.Add($"{targetDatabase} veritabanı oluşturuldu.");
            }
        }

        var targetConnectionString = BuildConnectionString(targetDatabase);
        await _bootstrapService.ApplySchemaAsync(targetConnectionString, cancellationToken);
        messages.Add("Şema uygulandı.");

        /* 2. Tanımlar */
        await using (var source = new SqlConnection(BuildConnectionString(SourceDatabase)))
        await using (var target = new SqlConnection(targetConnectionString))
        {
            await source.OpenAsync(cancellationToken);
            await target.OpenAsync(cancellationToken);

            if (created)
            {
                /* Bootstrap boş veritabanına varsayılan "Center" kullanıcısını ekleyebilir; kullanıcılar
                   kaynaktan aynı RecId'lerle geleceği için silinir. */
                await using var cmd = new SqlCommand("DELETE FROM dbo.App_User", target);
                await cmd.ExecuteNonQueryAsync(cancellationToken);

                /* Şema betiği varsayılan küsurat ayarlarını da ekler; şirketin kendi ayarları
                   kaynaktan aynı RecId'lerle kopyalanacağı için varsayılanlar silinir. */
                await using var settingCmd = new SqlCommand("DELETE FROM dbo.App_Setting", target);
                await settingCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            messages.AddRange(await CopyMasterTablesAsync(source, target, cancellationToken));
        }

        /* 3. Devir belgeleri */
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(targetConnectionString).Options;
        await using (var targetContext = new ApplicationDbContext(options))
        {
            messages.AddRange(await WriteDocumentsAsync(targetContext, preview, cancellationToken));
        }

        return messages;
    }

    /// <summary>
    /// Tanım tablolarını kaynaktan hedefe RecId'leri koruyarak kopyalar. Önce tüm tablolarda
    /// kod çakışması aranır; çakışma varsa hiçbir satır yazılmaz.
    /// </summary>
    private static async Task<List<string>> CopyMasterTablesAsync(SqlConnection source, SqlConnection target, CancellationToken cancellationToken)
    {
        var plans = new List<(string Table, DataTable Rows, int Skipped)>();
        var conflicts = new List<string>();

        foreach (var (table, codeColumn) in MasterTables)
        {
            var sourceRows = new DataTable();
            await using (var cmd = new SqlCommand($"SELECT * FROM dbo.[{table}]", source) { CommandTimeout = 300 })
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
            {
                sourceRows.Load(reader);
            }

            var existing = new Dictionary<int, string?>();
            var codeSelect = codeColumn is null ? "NULL" : $"[{codeColumn}]";
            await using (var cmd = new SqlCommand($"SELECT RecId, {codeSelect} FROM dbo.[{table}]", target))
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    existing[reader.GetInt32(0)] = reader.IsDBNull(1) ? null : Convert.ToString(reader.GetValue(1));
                }
            }

            var toInsert = sourceRows.Clone();
            var skipped = 0;
            foreach (DataRow row in sourceRows.Rows)
            {
                var recId = Convert.ToInt32(row["RecId"]);
                if (!existing.TryGetValue(recId, out var targetCode))
                {
                    toInsert.ImportRow(row);
                    continue;
                }

                skipped++;
                if (codeColumn is not null)
                {
                    var sourceCode = row[codeColumn] == DBNull.Value ? null : Convert.ToString(row[codeColumn]);
                    if (!string.Equals(sourceCode?.Trim(), targetCode?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        conflicts.Add($"{table} RecId={recId}: kaynakta '{sourceCode}', hedefte '{targetCode}'");
                    }
                }
            }

            plans.Add((table, toInsert, skipped));
        }

        if (conflicts.Count > 0)
        {
            throw new InvalidOperationException(
                "Hedef veritabanında aynı RecId ile farklı kayıtlar var; devir yapılmadı. "
                + string.Join("; ", conflicts.Take(10))
                + (conflicts.Count > 10 ? $" ... (+{conflicts.Count - 10})" : string.Empty));
        }

        var messages = new List<string>();
        foreach (var (table, rows, skipped) in plans)
        {
            if (rows.Rows.Count > 0)
            {
                using var bulk = new SqlBulkCopy(target, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, null)
                {
                    DestinationTableName = $"dbo.[{table}]",
                    BulkCopyTimeout = 600
                };

                foreach (DataColumn column in rows.Columns)
                {
                    bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                }

                await bulk.WriteToServerAsync(rows, cancellationToken);

                /* Kimlik sayacı, kopyalanan en büyük RecId'nin gerisinde kalmasın. */
                await using var reseed = new SqlCommand($"DBCC CHECKIDENT ('dbo.[{table}]')", target);
                await reseed.ExecuteNonQueryAsync(cancellationToken);
            }

            messages.Add($"{table}: {rows.Rows.Count} kayıt kopyalandı{(skipped > 0 ? $", {skipped} kayıt hedefte zaten vardı" : string.Empty)}.");
        }

        return messages;
    }

    /// <summary>
    /// Hedefteki önceki DEVIR belgelerini siler, önizlemedeki stok açılış ve mahsup fişlerini
    /// yazar. Hedef bağlamı veritabanından bağımsızdır (test edilebilir).
    /// </summary>
    public static async Task<List<string>> WriteDocumentsAsync(ApplicationDbContext target, AppPeriodTransferPreview preview, CancellationToken cancellationToken = default)
    {
        var transaction = target.Database.IsRelational() ? await target.Database.BeginTransactionAsync(cancellationToken) : null;
        try
        {
            var oldOpenings = await target.AppStockOpenings
                .Include(x => x.Lines)
                .Where(x => x.VoucherNo.StartsWith(VoucherPrefix) && x.TransactionType == AppStockOpeningTransactionTypes.DevirGirisi)
                .ToListAsync(cancellationToken);
            var oldVouchers = await target.AppJournalVouchers
                .Include(x => x.Lines)
                .Where(x => x.VoucherNo.StartsWith(VoucherPrefix) && x.VoucherType == AppJournalVoucherTypes.Mahsup)
                .ToListAsync(cancellationToken);

            foreach (var opening in oldOpenings)
            {
                target.RemoveRange(opening.Lines);
                target.Remove(opening);
            }

            foreach (var voucher in oldVouchers)
            {
                target.RemoveRange(voucher.Lines);
                target.Remove(voucher);
            }

            /* Benzersiz belge no indeksleri nedeniyle silme ve ekleme ayrı kaydedilir. */
            await target.SaveChangesAsync(cancellationToken);

            var date = preview.TransferDate.Date;
            var year = date.Year;
            var now = DateTime.UtcNow;
            var usedNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in preview.StockLines.GroupBy(x => x.WorkPlaceId))
            {
                var first = group.First();
                var suffix = !string.IsNullOrWhiteSpace(first.WorkPlaceCode) ? first.WorkPlaceCode.Trim()
                    : group.Key.HasValue ? group.Key.Value.ToString() : "GENEL";
                var voucherNo = $"{VoucherPrefix}{year}-{suffix}";
                if (!usedNos.Add(voucherNo))
                {
                    voucherNo = $"{voucherNo}-{group.Key}";
                    usedNos.Add(voucherNo);
                }

                var opening = new AppStockOpening
                {
                    VoucherNo = voucherNo,
                    VoucherDate = date,
                    WorkPlaceId = group.Key,
                    TransactionType = AppStockOpeningTransactionTypes.DevirGirisi,
                    SpecialCode = SpecialCode,
                    IsActive = true,
                    CreatedDate = now
                };

                var lineNo = 1;
                foreach (var line in group.OrderBy(x => x.StockCode, StringComparer.Ordinal))
                {
                    opening.Lines.Add(new AppStockOpeningLine
                    {
                        LineNo = lineNo++,
                        StockId = line.StockId,
                        StockUnitId = line.StockUnitId,
                        Quantity = line.Quantity,
                        UnitPrice = line.UnitCost,
                        TotalPrice = line.Amount,
                        CreatedDate = now
                    });
                }

                opening.TotalAmount = opening.Lines.Sum(x => x.TotalPrice);
                target.AppStockOpenings.Add(opening);
            }

            foreach (var source in preview.Vouchers)
            {
                var voucher = new AppJournalVoucher
                {
                    VoucherType = AppJournalVoucherTypes.Mahsup,
                    VoucherNo = source.VoucherNo,
                    VoucherDate = date,
                    CurrencyCode = source.CurrencyCode,
                    ExchangeRate = source.ExchangeRate,
                    Description = $"{year - 1} dönemi devir (açılış) fişi",
                    IsActive = true,
                    CreatedDate = now
                };

                var lineNo = 1;
                foreach (var line in source.Lines)
                {
                    voucher.Lines.Add(new AppJournalVoucherLine
                    {
                        LineNo = lineNo++,
                        AccountId = line.AccountId,
                        Description = line.IsBalancing ? "Devir farkı" : "Dönem devri",
                        DebitAmount = line.DebitAmount,
                        CreditAmount = line.CreditAmount,
                        CurrencyDebitAmount = line.CurrencyDebitAmount,
                        CurrencyCreditAmount = line.CurrencyCreditAmount,
                        CreatedDate = now
                    });
                }

                /* Fiş başlığı toplamları fiş dövizindedir (fiş ekranıyla aynı). */
                voucher.TotalDebit = source.TotalCurrencyDebit;
                voucher.TotalCredit = source.TotalCurrencyCredit;
                target.AppJournalVouchers.Add(voucher);
            }

            await target.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            var messages = new List<string>();
            if (oldOpenings.Count + oldVouchers.Count > 0)
            {
                messages.Add($"Önceki devir belgeleri silindi: {oldOpenings.Count} stok açılış, {oldVouchers.Count} mahsup fişi.");
            }

            messages.Add($"Stok devri: {preview.StockLines.Select(x => x.WorkPlaceId).Distinct().Count()} şube için {preview.StockLines.Count} satır ({preview.StockTotalAmount:N2} TL).");
            messages.Add($"Hesap devri: {string.Join(", ", preview.Vouchers.Select(x => $"{x.VoucherNo} ({x.Lines.Count} satır)"))}.");
            return messages;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private string BuildConnectionString(string database)
    {
        var builder = new SqlConnectionStringBuilder(_sqlSettingsService.BuildConnectionString())
        {
            InitialCatalog = database
        };
        return builder.ConnectionString;
    }

    private static async Task<bool> DatabaseExistsAsync(SqlConnection master, string name, CancellationToken cancellationToken)
    {
        await using var cmd = new SqlCommand("SELECT DB_ID(@name)", master);
        cmd.Parameters.AddWithValue("@name", name);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is not null && result != DBNull.Value;
    }
}
