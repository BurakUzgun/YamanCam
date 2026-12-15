using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Mizan raporu. Hareketler IAccountMovementService'ten gelir (muhasebe fişleri +
/// faturaların cari tarafı). Her hesap kod önekine göre alt hesaplarını kapsar.
///   Dönem Borç/Alacak  = başlangıç - bitiş tarihi arasındaki hareketler
///   Toplam Borç/Alacak = bitiş tarihine kadarki tüm hareketler (devir dahil)
///   Borç/Alacak Bakiye = Toplam Borç - Toplam Alacak
/// Seviye: hesap kartındaki LevelNo; boşsa koddaki nokta sayısı + 1.
/// Şube seçilirse yalnızca o şubenin hareketleri (devir dahil) alınır. Hesap kodu aralığı
/// eski Mizan.fr3'teki "HesapKodu BETWEEN" gibi başlangıç ve bitiş dahildir; ayrıca bitiş
/// kodunun alt hesapları da kapsanır (100 - 199 aralığına 199.01 de girer).
/// </summary>
public class AppTrialBalanceReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IAccountMovementService _accountMovementService;

    public AppTrialBalanceReportsController(
        ApplicationDbContext context,
        IUserRightService userRightService,
        IAppSettingService appSettingService,
        IAccountMovementService accountMovementService)
    {
        _context = context;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
        _accountMovementService = accountMovementService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? startDate,
        DateTime? endDate,
        int? maxLevel,
        int? workPlaceId,
        string? codeFrom,
        string? codeTo,
        bool showZero = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var today = DateTime.Today;
        var start = (startDate ?? new DateTime(today.Year, 1, 1)).Date;
        var end = (endDate ?? today).Date;
        if (end < start)
        {
            (start, end) = (end, start);
        }

        var endExclusive = end.AddDays(1);
        codeFrom = string.IsNullOrWhiteSpace(codeFrom) ? null : codeFrom.Trim();
        codeTo = string.IsNullOrWhiteSpace(codeTo) ? null : codeTo.Trim();
        if (codeFrom is not null && codeTo is not null && string.CompareOrdinal(codeFrom, codeTo) > 0)
        {
            (codeFrom, codeTo) = (codeTo, codeFrom);
        }

        bool InRange(string code) =>
            (codeFrom is null || string.CompareOrdinal(code, codeFrom) >= 0)
            && (codeTo is null || string.CompareOrdinal(code, codeTo) <= 0 || AccountMovementService.IsInScope(codeTo, code));

        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .OrderBy(x => x.AccountCode)
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName, x.LevelNo, x.CurrencyCode, x.IsActive })
            .ToListAsync();
        var codeById = accounts.ToDictionary(x => x.RecId, x => x.AccountCode);

        var movements = (await _accountMovementService.BuildMovementsAsync())
            .Where(x => x.Date < endExclusive && codeById.ContainsKey(x.AccountId))
            .Where(x => !workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value)
            .ToList();

        /* Hesap bazında doğrudan toplamlar */
        var direct = movements
            .GroupBy(x => x.AccountId)
            .Select(g => new DirectTotals
            {
                Code = codeById[g.Key],
                PeriodDebit = g.Where(x => x.Date >= start).Sum(x => x.DebitAmount),
                PeriodCredit = g.Where(x => x.Date >= start).Sum(x => x.CreditAmount),
                TotalDebit = g.Sum(x => x.DebitAmount),
                TotalCredit = g.Sum(x => x.CreditAmount),
                CurrencyNet = g
                    .GroupBy(x => x.CurrencyCode.ToUpperInvariant())
                    .ToDictionary(c => c.Key, c => c.Sum(x => x.CurrencyDebitAmount - x.CurrencyCreditAmount))
            })
            .ToList();

        int LevelOf(int? levelNo, string code) => levelNo ?? code.Count(c => c == '.') + 1;

        var rows = new List<AppTrialBalanceRowViewModel>();
        foreach (var account in accounts)
        {
            if (!InRange(account.AccountCode))
            {
                continue;
            }

            var scope = direct.Where(d => AccountMovementService.IsInScope(account.AccountCode, d.Code)).ToList();
            var currency = string.IsNullOrWhiteSpace(account.CurrencyCode) ? null : account.CurrencyCode.Trim().ToUpperInvariant();
            var isForeign = !AccountMovementService.IsTry(currency);

            var row = new AppTrialBalanceRowViewModel
            {
                AccountId = account.RecId,
                AccountCode = account.AccountCode,
                AccountName = account.AccountName,
                Level = LevelOf(account.LevelNo, account.AccountCode),
                IsGroup = accounts.Any(x => x.RecId != account.RecId
                    && x.AccountCode.Length > account.AccountCode.Length
                    && AccountMovementService.IsInScope(account.AccountCode, x.AccountCode)),
                CurrencyCode = currency,
                PeriodDebit = scope.Sum(x => x.PeriodDebit),
                PeriodCredit = scope.Sum(x => x.PeriodCredit),
                TotalDebit = scope.Sum(x => x.TotalDebit),
                TotalCredit = scope.Sum(x => x.TotalCredit),
                CurrencyBalance = isForeign
                    ? scope.Sum(x => x.CurrencyNet.TryGetValue(currency!, out var net) ? net : 0m)
                    : null
            };

            if (maxLevel.HasValue && row.Level > maxLevel.Value)
            {
                continue;
            }

            if (!showZero && (!row.HasAnyValue || account.IsActive == false && row.Balance == 0))
            {
                continue;
            }

            rows.Add(row);
        }

        var totalScope = direct.Where(d => InRange(d.Code)).ToList();

        var vm = new AppTrialBalanceReportViewModel
        {
            StartDate = start,
            EndDate = end,
            MaxLevel = maxLevel,
            ShowZero = showZero,
            WorkPlaceId = workPlaceId,
            CodeFrom = codeFrom,
            CodeTo = codeTo,
            WorkPlaceOptions = await AppProductionYieldReportsController.WorkPlaceOptionsAsync(_context),
            LevelOptions = accounts
                .Select(x => LevelOf(x.LevelNo, x.AccountCode))
                .Distinct()
                .OrderBy(x => x)
                .ToList(),
            Rows = rows,
            Total = new AppTrialBalanceRowViewModel
            {
                PeriodDebit = totalScope.Sum(x => x.PeriodDebit),
                PeriodCredit = totalScope.Sum(x => x.PeriodCredit),
                TotalDebit = totalScope.Sum(x => x.TotalDebit),
                TotalCredit = totalScope.Sum(x => x.TotalCredit)
            }
        };

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    private sealed class DirectTotals
    {
        public string Code { get; init; } = string.Empty;
        public decimal PeriodDebit { get; init; }
        public decimal PeriodCredit { get; init; }
        public decimal TotalDebit { get; init; }
        public decimal TotalCredit { get; init; }
        public Dictionary<string, decimal> CurrencyNet { get; init; } = new();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
