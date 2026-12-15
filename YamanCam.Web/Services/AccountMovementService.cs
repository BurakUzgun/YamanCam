using YamanCam.Web.Data;
using YamanCam.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Services;

/// <summary>
/// Hesap (cari) hareketlerinin tek kaynağı. Cari Ekstre, Mizan ve Hesap Planı bakiyeleri
/// buradan hesaplanır.
///
/// Kaynaklar:
///   - Mahsup / Tediye / Tahsilat fişleri (App_JournalVoucherLine): satırın TL ve fiş
///     dövizindeki borç/alacak tutarları.
///   - Faturalar muhasebe fişi üretmediği için doğrudan okunur ve yalnızca fatura carisine
///     tek taraflı hareket olarak yansır (karşı hesap yoktur):
///       Alış Faturası          -> cari ALACAK (TotalAmountTRY / döviz TotalAmount)
///       Alış İade Faturası     -> cari BORÇ
///       Satış Faturası         -> cari BORÇ
///       Satış İade Faturası    -> cari ALACAK
///       Gümrük Nakliye Faturası -> cari ALACAK (TotalAmount TL / CurrencyAmount döviz)
///     Fatura hareket tarihi olarak Fatura Tarihi (InvoiceDate) kullanılır.
/// </summary>
public class AccountMovementService : IAccountMovementService
{
    private readonly ApplicationDbContext _context;

    public AccountMovementService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<AppAccountMovement>> BuildMovementsAsync(IReadOnlyCollection<int>? accountIds = null)
    {
        var ids = accountIds?.ToList();
        var all = ids is null;
        var movements = new List<AppAccountMovement>();

        var journalLines = await _context.AppJournalVoucherLines.AsNoTracking()
            .Where(l => (all || ids!.Contains(l.AccountId)) && l.Voucher != null && l.Voucher.IsActive != false)
            .Select(l => new
            {
                l.AccountId,
                l.LineNo,
                l.Voucher!.VoucherDate,
                l.Voucher.VoucherType,
                l.Voucher.RecId,
                l.Voucher.VoucherNo,
                CompanyName = l.Voucher.Company != null ? l.Voucher.Company.CompanyName : null,
                l.Voucher.WorkPlaceId,
                WorkPlaceName = l.Voucher.WorkPlace != null ? l.Voucher.WorkPlace.WorkPlaceName : null,
                LineDescription = l.Description,
                VoucherDescription = l.Voucher.Description,
                l.Voucher.CurrencyCode,
                l.Voucher.ExchangeRate,
                l.DebitAmount,
                l.CreditAmount,
                l.CurrencyDebitAmount,
                l.CurrencyCreditAmount
            })
            .ToListAsync();

        foreach (var l in journalLines)
        {
            movements.Add(new AppAccountMovement
            {
                AccountId = l.AccountId,
                Date = l.VoucherDate,
                SourceType = AppAccountMovementSources.FromVoucherType(l.VoucherType),
                SourceController = AppAccountMovementSources.ControllerFor(AppAccountMovementSources.FromVoucherType(l.VoucherType)),
                SourceRecId = l.RecId,
                SourceLineNo = l.LineNo,
                DocumentNo = l.VoucherNo,
                CompanyName = l.CompanyName,
                WorkPlaceId = l.WorkPlaceId,
                WorkPlaceName = l.WorkPlaceName,
                Description = l.LineDescription ?? l.VoucherDescription,
                DebitAmount = l.DebitAmount,
                CreditAmount = l.CreditAmount,
                CurrencyCode = string.IsNullOrWhiteSpace(l.CurrencyCode) ? "TRY" : l.CurrencyCode,
                ExchangeRate = l.ExchangeRate == 0 ? 1m : l.ExchangeRate,
                CurrencyDebitAmount = l.CurrencyDebitAmount,
                CurrencyCreditAmount = l.CurrencyCreditAmount
            });
        }

        var purchaseInvoices = await _context.AppPurchaseInvoices.AsNoTracking()
            .Where(x => (all || ids!.Contains(x.AccountId)) && x.IsActive != false)
            .Select(x => new
            {
                x.RecId,
                x.AccountId,
                x.InvoiceNo,
                x.InvoiceDate,
                x.IsReturn,
                x.Description,
                CompanyName = x.Company != null ? x.Company.CompanyName : null,
                x.WorkPlaceId,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                x.CurrencyCode,
                x.ExchangeRate,
                x.TotalAmount,
                x.TotalAmountTRY
            })
            .ToListAsync();

        foreach (var x in purchaseInvoices)
        {
            var source = x.IsReturn ? AppAccountMovementSources.PurchaseReturn : AppAccountMovementSources.Purchase;
            var isDebit = x.IsReturn;
            movements.Add(new AppAccountMovement
            {
                AccountId = x.AccountId,
                Date = x.InvoiceDate,
                SourceType = source,
                SourceController = AppAccountMovementSources.ControllerFor(source),
                SourceRecId = x.RecId,
                DocumentNo = x.InvoiceNo,
                CompanyName = x.CompanyName,
                WorkPlaceId = x.WorkPlaceId,
                WorkPlaceName = x.WorkPlaceName,
                Description = x.Description,
                DebitAmount = isDebit ? x.TotalAmountTRY : 0m,
                CreditAmount = isDebit ? 0m : x.TotalAmountTRY,
                CurrencyCode = string.IsNullOrWhiteSpace(x.CurrencyCode) ? "TRY" : x.CurrencyCode,
                ExchangeRate = x.ExchangeRate == 0 ? 1m : x.ExchangeRate,
                CurrencyDebitAmount = isDebit ? x.TotalAmount : 0m,
                CurrencyCreditAmount = isDebit ? 0m : x.TotalAmount
            });
        }

        var salesInvoices = await _context.AppSalesInvoices.AsNoTracking()
            .Where(x => (all || ids!.Contains(x.AccountId)) && x.IsActive != false)
            .Select(x => new
            {
                x.RecId,
                x.AccountId,
                x.InvoiceNo,
                x.InvoiceDate,
                x.IsReturn,
                x.Description,
                CompanyName = x.Company != null ? x.Company.CompanyName : null,
                x.WorkPlaceId,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                x.CurrencyCode,
                x.ExchangeRate,
                x.TotalAmount,
                x.TotalAmountTRY
            })
            .ToListAsync();

        foreach (var x in salesInvoices)
        {
            var source = x.IsReturn ? AppAccountMovementSources.SalesReturn : AppAccountMovementSources.Sales;
            var isDebit = !x.IsReturn;
            movements.Add(new AppAccountMovement
            {
                AccountId = x.AccountId,
                Date = x.InvoiceDate,
                SourceType = source,
                SourceController = AppAccountMovementSources.ControllerFor(source),
                SourceRecId = x.RecId,
                DocumentNo = x.InvoiceNo,
                CompanyName = x.CompanyName,
                WorkPlaceId = x.WorkPlaceId,
                WorkPlaceName = x.WorkPlaceName,
                Description = x.Description,
                DebitAmount = isDebit ? x.TotalAmountTRY : 0m,
                CreditAmount = isDebit ? 0m : x.TotalAmountTRY,
                CurrencyCode = string.IsNullOrWhiteSpace(x.CurrencyCode) ? "TRY" : x.CurrencyCode,
                ExchangeRate = x.ExchangeRate == 0 ? 1m : x.ExchangeRate,
                CurrencyDebitAmount = isDebit ? x.TotalAmount : 0m,
                CurrencyCreditAmount = isDebit ? 0m : x.TotalAmount
            });
        }

        var freightInvoices = await _context.AppCustomsFreightInvoices.AsNoTracking()
            .Where(x => (all || ids!.Contains(x.AccountId)) && x.IsActive != false)
            .Select(x => new
            {
                x.RecId,
                x.AccountId,
                x.InvoiceNo,
                x.InvoiceDate,
                x.InvoiceKind,
                x.WorkPlaceId,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                x.CurrencyCode,
                x.ExchangeRate,
                x.TotalAmount,
                x.CurrencyAmount
            })
            .ToListAsync();

        foreach (var x in freightInvoices)
        {
            var currencyCode = string.IsNullOrWhiteSpace(x.CurrencyCode) ? "TRY" : x.CurrencyCode;
            movements.Add(new AppAccountMovement
            {
                AccountId = x.AccountId,
                Date = x.InvoiceDate,
                SourceType = AppAccountMovementSources.Freight,
                SourceController = AppAccountMovementSources.ControllerFor(AppAccountMovementSources.Freight),
                SourceRecId = x.RecId,
                DocumentNo = x.InvoiceNo,
                WorkPlaceId = x.WorkPlaceId,
                WorkPlaceName = x.WorkPlaceName,
                Description = x.InvoiceKind,
                CreditAmount = x.TotalAmount,
                CurrencyCode = currencyCode,
                ExchangeRate = x.ExchangeRate == 0 ? 1m : x.ExchangeRate,
                CurrencyCreditAmount = currencyCode == "TRY" ? x.TotalAmount : x.CurrencyAmount
            });
        }

        return movements;
    }

    public async Task<AppAccountStatementViewModel?> BuildStatementAsync(int accountId, DateTime? startDate, DateTime? endDate, int? workPlaceId = null)
    {
        var list = await BuildStatementsAsync(new[] { accountId }, startDate, endDate, workPlaceId);
        return list.FirstOrDefault();
    }

    public async Task<List<AppAccountStatementViewModel>> BuildStatementsAsync(
        IReadOnlyList<int> accountIds,
        DateTime? startDate,
        DateTime? endDate,
        int? workPlaceId = null)
    {
        var result = new List<AppAccountStatementViewModel>();
        if (accountIds.Count == 0)
        {
            return result;
        }

        var allAccounts = await _context.AppAccountPlans.AsNoTracking()
            .Select(x => new AccountInfo(x.RecId, x.AccountCode, x.AccountName, x.CurrencyCode))
            .ToListAsync();
        var accountById = allAccounts.ToDictionary(x => x.RecId);

        // Her istenen hesabın kapsamı (kendisi + kodu kendi koduyla başlayan alt hesaplar).
        var requested = accountIds.Distinct().Where(accountById.ContainsKey).Select(id => accountById[id]).ToList();
        var scopes = requested.ToDictionary(
            a => a.RecId,
            a => allAccounts.Where(x => IsInScope(a.AccountCode, x.AccountCode)).ToDictionary(x => x.RecId));

        var neededIds = scopes.Values.SelectMany(x => x.Keys).Distinct().ToList();
        var endExclusive = endDate?.Date.AddDays(1);

        var movements = OrderMovements((await BuildMovementsAsync(neededIds))
            .Where(x => endExclusive is null || x.Date < endExclusive.Value)
            .Where(x => workPlaceId is null || x.WorkPlaceId == workPlaceId));
        var movementsByAccount = movements.ToLookup(x => x.AccountId);

        foreach (var account in requested)
        {
            var scope = scopes[account.RecId];
            var accountMovements = OrderMovements(scope.Keys.SelectMany(id => movementsByAccount[id]));
            result.Add(BuildStatement(account, scope, accountMovements, startDate?.Date, endDate?.Date));
        }

        return result;
    }

    private sealed record AccountInfo(int RecId, string AccountCode, string AccountName, string? CurrencyCode);

    private static AppAccountStatementViewModel BuildStatement(
        AccountInfo account,
        IReadOnlyDictionary<int, AccountInfo> accountMap,
        List<AppAccountMovement> movements,
        DateTime? start,
        DateTime? end)
    {
        var accountCurrency = string.IsNullOrWhiteSpace(account.CurrencyCode) ? null : account.CurrencyCode.Trim().ToUpperInvariant();
        var hasCurrencyBalance = !IsTry(accountCurrency);
        decimal CurrencyNet(AppAccountMovement m) =>
            hasCurrencyBalance && string.Equals(m.CurrencyCode, accountCurrency, StringComparison.OrdinalIgnoreCase)
                ? m.CurrencyDebitAmount - m.CurrencyCreditAmount
                : 0m;

        var before = start is null ? new List<AppAccountMovement>() : movements.Where(x => x.Date < start.Value).ToList();
        var inPeriod = start is null ? movements : movements.Where(x => x.Date >= start.Value).ToList();

        var running = before.Sum(x => x.DebitAmount - x.CreditAmount);
        var runningCurrency = before.Sum(CurrencyNet);
        var openingBalance = running;
        var openingCurrencyBalance = runningCurrency;

        var items = new List<AppAccountStatementItemViewModel>();
        foreach (var m in inPeriod)
        {
            running += m.DebitAmount - m.CreditAmount;
            runningCurrency += CurrencyNet(m);
            accountMap.TryGetValue(m.AccountId, out var lineAccount);

            items.Add(new AppAccountStatementItemViewModel
            {
                VoucherDate = m.Date,
                VoucherType = m.SourceType,
                VoucherTypeLabel = m.SourceType,
                VoucherControllerName = m.SourceController,
                VoucherRecId = m.SourceRecId,
                VoucherNo = m.DocumentNo,
                CompanyName = m.CompanyName,
                WorkPlaceName = m.WorkPlaceName,
                AccountCode = lineAccount?.AccountCode ?? account.AccountCode,
                AccountName = lineAccount?.AccountName ?? account.AccountName,
                Description = m.Description,
                DebitAmount = m.DebitAmount,
                CreditAmount = m.CreditAmount,
                RunningBalance = running,
                CurrencyCode = m.CurrencyCode,
                ExchangeRate = m.ExchangeRate,
                CurrencyDebitAmount = m.CurrencyDebitAmount,
                CurrencyCreditAmount = m.CurrencyCreditAmount,
                RunningCurrencyBalance = hasCurrencyBalance ? runningCurrency : null
            });
        }

        var inAccountCurrency = inPeriod
            .Where(x => hasCurrencyBalance && string.Equals(x.CurrencyCode, accountCurrency, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new AppAccountStatementViewModel
        {
            AccountId = account.RecId,
            AccountCode = account.AccountCode,
            AccountName = account.AccountName,
            IsGroupAccount = accountMap.Count > 1,
            AccountCurrencyCode = accountCurrency,
            HasCurrencyBalance = hasCurrencyBalance,
            StartDate = start,
            EndDate = end,
            OpeningBalance = openingBalance,
            OpeningCurrencyBalance = openingCurrencyBalance,
            TotalDebit = items.Sum(x => x.DebitAmount),
            TotalCredit = items.Sum(x => x.CreditAmount),
            ClosingBalance = running,
            TotalCurrencyDebit = inAccountCurrency.Sum(x => x.CurrencyDebitAmount),
            TotalCurrencyCredit = inAccountCurrency.Sum(x => x.CurrencyCreditAmount),
            ClosingCurrencyBalance = runningCurrency,
            Items = items
        };
    }

    public async Task<Dictionary<int, decimal>> BuildBalancesAsync()
    {
        var movements = await BuildMovementsAsync();
        var direct = movements
            .GroupBy(x => x.AccountId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.DebitAmount - x.CreditAmount));

        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Select(x => new { x.RecId, x.AccountCode })
            .ToListAsync();

        var directByCode = accounts
            .Where(x => direct.ContainsKey(x.RecId))
            .Select(x => new { Code = x.AccountCode, Balance = direct[x.RecId] })
            .ToList();

        return accounts.ToDictionary(
            x => x.RecId,
            x => directByCode.Where(d => IsInScope(x.AccountCode, d.Code)).Sum(d => d.Balance));
    }

    public static List<AppAccountMovement> OrderMovements(IEnumerable<AppAccountMovement> movements)
    {
        return movements
            .OrderBy(x => x.Date)
            .ThenBy(x => x.SourceType)
            .ThenBy(x => x.SourceRecId)
            .ThenBy(x => x.SourceLineNo)
            .ToList();
    }

    /// <summary>
    /// Hesap koduna göre kapsam: bir hesap, kodu kendi koduyla başlayan tüm hesapları
    /// (kendisi dahil) kapsar ("100" -> "100.01", "100.02.01" ...). Hesap Planı bakiye
    /// hesabıyla aynı mantıktır.
    /// </summary>
    public static bool IsInScope(string scopeCode, string accountCode) =>
        accountCode.StartsWith(scopeCode, StringComparison.Ordinal);

    public static bool IsTry(string? currencyCode) =>
        string.IsNullOrWhiteSpace(currencyCode)
        || string.Equals(currencyCode.Trim(), "TRY", StringComparison.OrdinalIgnoreCase)
        || string.Equals(currencyCode.Trim(), "TL", StringComparison.OrdinalIgnoreCase);
}
