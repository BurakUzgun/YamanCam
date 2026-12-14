using System.Globalization;
using System.Text;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Kur Değerlemesi. Değerleme tarihi (gün sonu) itibarıyla, döviz kodu TRY olmayan her
/// hesabın kendi dövizindeki bakiyesi girilen kurla TL'ye çevrilir:
///   Değerlenmiş TL = Döviz Bakiye x Kur (2 hane)
///   Fark           = Değerlenmiş TL - Mevcut TL Bakiye
/// Fark pozitifse hesap BORÇ / Kur Farkı Gelir hesabı ALACAK, negatifse hesap ALACAK /
/// Kur Farkı Gider hesabı BORÇ olacak şekilde tek bir TRY Mahsup Fişi oluşturulur
/// (VoucherNo KUR-{id}). Fiş değerleme kaydına bağlanır; kayıt tekrar kaydedildiğinde aynı
/// fişin satırları yenilenir. Bakiyeler hesaplanırken bu değerlemenin kendi fişi hariç
/// tutulur, önceki değerlemelerin fişleri dahildir. Hareketler IAccountMovementService'ten
/// gelir (fişler + faturalar); hesabın yalnızca kendi hareketleri (alt hesaplar değil)
/// dikkate alınır.
/// </summary>
public class AppCurrencyValuationsController : Controller
{
    private const string PreviewCommand = "preview";
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IAccountMovementService _accountMovementService;

    public AppCurrencyValuationsController(
        ApplicationDbContext context,
        IAppLogService appLogService,
        IUserRightService userRightService,
        IAppSettingService appSettingService,
        IAccountMovementService accountMovementService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
        _accountMovementService = accountMovementService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool showDeleted = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppCurrencyValuations.AsNoTracking();

        query = showDeleted
            ? query.Where(x => x.IsActive == false)
            : query.Where(x => x.IsActive != false);

        var rows = await query
            .OrderByDescending(x => x.ValuationDate)
            .ThenByDescending(x => x.RecId)
            .Select(x => new
            {
                x.RecId,
                x.ValuationDate,
                x.Description,
                Rates = x.Rates.OrderBy(r => r.CurrencyCode).Select(r => new { r.CurrencyCode, r.ExchangeRate }).ToList(),
                VoucherActive = x.JournalVoucher != null && x.JournalVoucher.IsActive != false,
                x.JournalVoucherId,
                VoucherNo = x.JournalVoucher != null ? x.JournalVoucher.VoucherNo : null,
                VoucherTotal = x.JournalVoucher != null ? x.JournalVoucher.TotalDebit : 0m
            })
            .ToListAsync();

        var kusurat = await _appSettingService.GetKusuratMapAsync();
        var rateFormat = NumberFormatHelper.Format(NumberFormatHelper.Get(kusurat, "Kur Değerlemesi Kur", 4));

        var items = rows.Select(x => new AppCurrencyValuationListItemViewModel
        {
            RecId = x.RecId,
            ValuationDate = x.ValuationDate,
            Description = x.Description,
            Rates = string.Join(", ", x.Rates.Select(r => $"{r.CurrencyCode} {r.ExchangeRate.ToString(rateFormat, CultureInfo.InvariantCulture)}")),
            JournalVoucherId = x.VoucherActive ? x.JournalVoucherId : null,
            JournalVoucherNo = x.VoucherActive ? x.VoucherNo : null,
            TotalAmount = x.VoucherActive ? x.VoucherTotal : 0m
        }).ToList();

        ViewData["Kusurat"] = kusurat;

        return View(new AppCurrencyValuationListViewModel
        {
            ShowDeleted = showDeleted,
            Items = items
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var vm = new AppCurrencyValuationEditViewModel();

        /* Önceki değerlemenin karşı hesapları ve kurları varsayılan olarak getirilir. */
        var last = await _context.AppCurrencyValuations.AsNoTracking()
            .Include(x => x.Rates)
            .Where(x => x.IsActive != false)
            .OrderByDescending(x => x.ValuationDate)
            .ThenByDescending(x => x.RecId)
            .FirstOrDefaultAsync();

        if (last is not null)
        {
            vm.GainAccountId = last.GainAccountId;
            vm.LossAccountId = last.LossAccountId;
        }

        var lastRates = last?.Rates.ToDictionary(x => x.CurrencyCode.ToUpperInvariant(), x => x.ExchangeRate)
            ?? new Dictionary<string, decimal>();

        vm.Rates = (await GetForeignCurrenciesAsync())
            .Select(code => new AppCurrencyValuationRateEditViewModel
            {
                CurrencyCode = code,
                ExchangeRate = lastRates.TryGetValue(code, out var rate) ? rate : 0m
            })
            .ToList();

        await PopulateSelectListsAsync(vm);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View("Edit", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppCurrencyValuationEditViewModel vm, string? command)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        await ValidateAsync(vm);

        if (!ModelState.IsValid || command == PreviewCommand)
        {
            return await RedisplayAsync(vm, excludeVoucherId: null, isPreview: ModelState.IsValid);
        }

        var entity = new AppCurrencyValuation { IsActive = true, CreatedDate = DateTime.UtcNow };
        ApplyViewModel(entity, vm);
        _context.AppCurrencyValuations.Add(entity);
        await _context.SaveChangesAsync();

        var rows = await BuildRowsAsync(entity.ValuationDate, vm.Rates, excludeVoucherId: null);
        await ApplyVoucherAsync(entity, rows);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "CurrencyValuation",
            "Created",
            $"Kur değerlemesi oluşturuldu. RecId={entity.RecId}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = BuildResultMessage(entity, rows);
        return RedirectToAction(nameof(Edit), new { id = entity.RecId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppCurrencyValuations
            .AsNoTracking()
            .Include(x => x.Rates)
            .Include(x => x.JournalVoucher)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var vm = MapToViewModel(entity);
        vm.Rows = await BuildRowsAsync(entity.ValuationDate, vm.Rates, entity.JournalVoucherId);
        await PopulateSelectListsAsync(vm);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppCurrencyValuationEditViewModel vm, string? command)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        if (id != vm.RecId)
        {
            return NotFound();
        }

        var entity = await _context.AppCurrencyValuations
            .Include(x => x.Rates)
            .Include(x => x.JournalVoucher)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        vm.JournalVoucherId = entity.JournalVoucher is { IsActive: not false } ? entity.JournalVoucherId : null;
        vm.JournalVoucherNo = entity.JournalVoucher is { IsActive: not false } ? entity.JournalVoucher.VoucherNo : null;

        var oldAudit = BuildAuditValue(entity);
        await ValidateAsync(vm);

        if (!ModelState.IsValid || command == PreviewCommand)
        {
            return await RedisplayAsync(vm, entity.JournalVoucherId, isPreview: ModelState.IsValid);
        }

        ApplyViewModel(entity, vm);
        if (entity.IsActive == false)
        {
            entity.IsActive = true;
        }

        var rows = await BuildRowsAsync(entity.ValuationDate, vm.Rates, entity.JournalVoucherId);
        await ApplyVoucherAsync(entity, rows);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "CurrencyValuation",
            "Updated",
            $"Kur değerlemesi güncellendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = BuildResultMessage(entity, rows);
        return RedirectToAction(nameof(Edit), new { id = entity.RecId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppCurrencyValuations
            .Include(x => x.Rates)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = false;
        await SetVoucherActiveAsync(entity, false);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "CurrencyValuation",
            "Deleted",
            $"Kur değerlemesi silindi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Kur değerlemesi ve bağlı mahsup fişi silindi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppCurrencyValuations
            .Include(x => x.Rates)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = true;
        await SetVoucherActiveAsync(entity, true);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "CurrencyValuation",
            "Restored",
            $"Kur değerlemesi geri yüklendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Kur değerlemesi geri yüklendi.";
        return RedirectToAction(nameof(Index), new { showDeleted = true });
    }

    /// <summary>
    /// Değerleme tarihi (gün sonu) itibarıyla dövizli hesapların döviz ve TL bakiyelerini,
    /// değerlenmiş TL karşılığını ve kur farkını hesaplar. Kuru girilmemiş dövizdeki hesaplar
    /// ve bakiyesi olmayan hesaplar listelenmez.
    /// </summary>
    private async Task<List<AppCurrencyValuationRowViewModel>> BuildRowsAsync(
        DateTime valuationDate,
        IEnumerable<AppCurrencyValuationRateEditViewModel> rates,
        int? excludeVoucherId)
    {
        var rateMap = rates
            .Where(x => !string.IsNullOrWhiteSpace(x.CurrencyCode) && x.ExchangeRate > 0)
            .GroupBy(x => x.CurrencyCode.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.First().ExchangeRate);

        if (rateMap.Count == 0)
        {
            return new List<AppCurrencyValuationRowViewModel>();
        }

        var accounts = (await _context.AppAccountPlans.AsNoTracking()
                .Select(x => new { x.RecId, x.AccountCode, x.AccountName, x.CurrencyCode })
                .ToListAsync())
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName, Currency = (x.CurrencyCode ?? string.Empty).Trim().ToUpperInvariant() })
            .Where(x => !AccountMovementService.IsTry(x.Currency) && rateMap.ContainsKey(x.Currency))
            .ToList();

        if (accounts.Count == 0)
        {
            return new List<AppCurrencyValuationRowViewModel>();
        }

        var endExclusive = valuationDate.Date.AddDays(1);
        var movements = (await _accountMovementService.BuildMovementsAsync(accounts.Select(x => x.RecId).ToList()))
            .Where(x => x.Date < endExclusive)
            .Where(x => !(excludeVoucherId.HasValue
                && x.SourceRecId == excludeVoucherId.Value
                && x.SourceController == AppAccountMovementSources.ControllerFor(AppAccountMovementSources.Journal)))
            .GroupBy(x => x.AccountId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<AppCurrencyValuationRowViewModel>();
        foreach (var account in accounts.OrderBy(x => x.AccountCode, StringComparer.Ordinal))
        {
            if (!movements.TryGetValue(account.RecId, out var lines))
            {
                continue;
            }

            var currencyBalance = lines
                .Where(x => string.Equals(x.CurrencyCode, account.Currency, StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.CurrencyDebitAmount - x.CurrencyCreditAmount);
            var tryBalance = lines.Sum(x => x.DebitAmount - x.CreditAmount);

            if (currencyBalance == 0 && tryBalance == 0)
            {
                continue;
            }

            var rate = rateMap[account.Currency];
            var valued = Math.Round(currencyBalance * rate, 2, MidpointRounding.AwayFromZero);

            rows.Add(new AppCurrencyValuationRowViewModel
            {
                AccountId = account.RecId,
                AccountCode = account.AccountCode,
                AccountName = account.AccountName,
                CurrencyCode = account.Currency,
                CurrencyBalance = currencyBalance,
                TryBalance = tryBalance,
                ExchangeRate = rate,
                ValuedBalance = valued,
                Difference = Math.Round(valued - tryBalance, 2, MidpointRounding.AwayFromZero)
            });
        }

        return rows;
    }

    /// <summary>
    /// Kur farklarını bağlı Mahsup Fişi'ne yazar. Fark yoksa fiş boşaltılıp pasife alınır,
    /// bağlantı korunur (sayım farkı fişleriyle aynı mantık).
    /// </summary>
    private async Task ApplyVoucherAsync(AppCurrencyValuation entity, List<AppCurrencyValuationRowViewModel> rows)
    {
        var voucher = entity.JournalVoucherId.HasValue
            ? await _context.AppJournalVouchers.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RecId == entity.JournalVoucherId.Value)
            : null;

        var differences = rows.Where(x => x.Difference != 0).ToList();
        if (differences.Count == 0)
        {
            if (voucher is not null)
            {
                _context.RemoveRange(voucher.Lines);
                voucher.Lines.Clear();
                voucher.TotalDebit = 0m;
                voucher.TotalCredit = 0m;
                voucher.IsActive = false;
            }

            return;
        }

        if (voucher is null)
        {
            voucher = new AppJournalVoucher
            {
                VoucherType = AppJournalVoucherTypes.Mahsup,
                VoucherNo = await NextFreeVoucherNoAsync($"KUR-{entity.RecId}"),
                CreatedDate = DateTime.UtcNow
            };
            _context.AppJournalVouchers.Add(voucher);
            entity.JournalVoucher = voucher;
        }
        else
        {
            _context.RemoveRange(voucher.Lines);
            voucher.Lines.Clear();
        }

        voucher.IsActive = true;
        voucher.VoucherDate = entity.ValuationDate.Date;
        voucher.CurrencyCode = "TRY";
        voucher.ExchangeRate = 1m;
        voucher.Description = string.IsNullOrWhiteSpace(entity.Description)
            ? $"Kur değerlemesi {entity.ValuationDate:dd.MM.yyyy}"
            : entity.Description;

        var lineNo = 1;
        void AddLine(int accountId, decimal debit, decimal credit, string description)
        {
            voucher.Lines.Add(new AppJournalVoucherLine
            {
                LineNo = lineNo++,
                AccountId = accountId,
                Description = description,
                DebitAmount = debit,
                CreditAmount = credit,
                CurrencyDebitAmount = debit,
                CurrencyCreditAmount = credit,
                CreatedDate = DateTime.UtcNow
            });
        }

        foreach (var row in differences)
        {
            var description = $"{row.CurrencyCode} {row.CurrencyBalance.ToString("N2", Tr)} x {row.ExchangeRate.ToString("0.######", Tr)} kur değerlemesi";
            AddLine(row.AccountId, row.Difference > 0 ? row.Difference : 0m, row.Difference < 0 ? -row.Difference : 0m, description);
        }

        var totalGain = differences.Where(x => x.Difference > 0).Sum(x => x.Difference);
        var totalLoss = -differences.Where(x => x.Difference < 0).Sum(x => x.Difference);

        if (totalGain > 0)
        {
            AddLine(entity.GainAccountId, 0m, totalGain, "Kur farkı geliri");
        }

        if (totalLoss > 0)
        {
            AddLine(entity.LossAccountId, totalLoss, 0m, "Kur farkı gideri");
        }

        voucher.TotalDebit = voucher.Lines.Sum(x => x.DebitAmount);
        voucher.TotalCredit = voucher.Lines.Sum(x => x.CreditAmount);
    }

    private async Task<string> NextFreeVoucherNoAsync(string baseNo)
    {
        var candidate = baseNo;
        var suffix = 2;
        while (await _context.AppJournalVouchers.AnyAsync(x => x.VoucherType == AppJournalVoucherTypes.Mahsup && x.VoucherNo == candidate))
        {
            candidate = $"{baseNo}-{suffix++}";
        }

        return candidate;
    }

    /// <summary>
    /// Değerleme silinince/geri yüklenince bağlı mahsup fişi de pasif/aktif yapılır.
    /// Boşaltılmış (farkı olmayan) fiş geri yüklemede canlandırılmaz.
    /// </summary>
    private async Task SetVoucherActiveAsync(AppCurrencyValuation entity, bool isActive)
    {
        if (!entity.JournalVoucherId.HasValue)
        {
            return;
        }

        var voucher = await _context.AppJournalVouchers.FirstOrDefaultAsync(x => x.RecId == entity.JournalVoucherId.Value);
        if (voucher is not null)
        {
            voucher.IsActive = isActive && await _context.AppJournalVoucherLines.AnyAsync(x => x.VoucherId == voucher.RecId);
        }
    }

    private async Task<IActionResult> RedisplayAsync(AppCurrencyValuationEditViewModel vm, int? excludeVoucherId, bool isPreview)
    {
        vm.IsPreview = isPreview;
        if (isPreview)
        {
            vm.Rows = await BuildRowsAsync(vm.ValuationDate, vm.Rates, excludeVoucherId);
        }

        await PopulateSelectListsAsync(vm);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View("Edit", vm);
    }

    private async Task<List<string>> GetForeignCurrenciesAsync()
    {
        var codes = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .Select(x => x.CurrencyCode)
            .Distinct()
            .ToListAsync();

        return codes
            .Where(x => !AccountMovementService.IsTry(x))
            .Select(x => x!.Trim().ToUpperInvariant())
            .Distinct()
            .OrderBy(x => x)
            .ToList();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private async Task PopulateSelectListsAsync(AppCurrencyValuationEditViewModel vm)
    {
        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.AccountCode)
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
            .ToListAsync();

        vm.AccountOptions = accounts
            .Select(x => new SelectListItem($"{x.AccountCode} - {x.AccountName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task ValidateAsync(AppCurrencyValuationEditViewModel vm)
    {
        if (!vm.GainAccountId.HasValue || !await _context.AppAccountPlans.AnyAsync(x => x.RecId == vm.GainAccountId.Value))
        {
            ModelState.AddModelError(nameof(vm.GainAccountId), "Kur farkı gelir hesabı seçilmelidir.");
        }

        if (!vm.LossAccountId.HasValue || !await _context.AppAccountPlans.AnyAsync(x => x.RecId == vm.LossAccountId.Value))
        {
            ModelState.AddModelError(nameof(vm.LossAccountId), "Kur farkı gider hesabı seçilmelidir.");
        }

        vm.Rates = vm.Rates
            .Where(x => !string.IsNullOrWhiteSpace(x.CurrencyCode) || x.ExchangeRate != 0)
            .ToList();

        var seen = new HashSet<string>();
        for (var i = 0; i < vm.Rates.Count; i++)
        {
            var rate = vm.Rates[i];
            rate.CurrencyCode = (rate.CurrencyCode ?? string.Empty).Trim().ToUpperInvariant();

            if (rate.CurrencyCode.Length != 3 || AccountMovementService.IsTry(rate.CurrencyCode))
            {
                ModelState.AddModelError($"Rates[{i}].CurrencyCode", "Geçerli bir döviz kodu girilmelidir (TRY olamaz).");
            }
            else if (!seen.Add(rate.CurrencyCode))
            {
                ModelState.AddModelError($"Rates[{i}].CurrencyCode", "Aynı döviz birden fazla satırda olamaz.");
            }

            if (rate.ExchangeRate <= 0)
            {
                ModelState.AddModelError($"Rates[{i}].ExchangeRate", "Kur sıfırdan büyük olmalıdır.");
            }
        }

        if (vm.Rates.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "En az bir döviz kuru girilmelidir.");
        }
    }

    private static AppCurrencyValuationEditViewModel MapToViewModel(AppCurrencyValuation entity)
    {
        var voucherActive = entity.JournalVoucher is { IsActive: not false };
        return new AppCurrencyValuationEditViewModel
        {
            RecId = entity.RecId,
            ValuationDate = entity.ValuationDate,
            GainAccountId = entity.GainAccountId,
            LossAccountId = entity.LossAccountId,
            Description = entity.Description,
            JournalVoucherId = voucherActive ? entity.JournalVoucherId : null,
            JournalVoucherNo = voucherActive ? entity.JournalVoucher!.VoucherNo : null,
            Rates = entity.Rates
                .OrderBy(x => x.CurrencyCode)
                .Select(x => new AppCurrencyValuationRateEditViewModel
                {
                    CurrencyCode = x.CurrencyCode,
                    ExchangeRate = x.ExchangeRate
                })
                .ToList()
        };
    }

    private void ApplyViewModel(AppCurrencyValuation entity, AppCurrencyValuationEditViewModel vm)
    {
        entity.ValuationDate = vm.ValuationDate.Date;
        entity.GainAccountId = vm.GainAccountId!.Value;
        entity.LossAccountId = vm.LossAccountId!.Value;
        entity.Description = string.IsNullOrWhiteSpace(vm.Description) ? null : vm.Description.Trim();

        _context.AppCurrencyValuationRates.RemoveRange(entity.Rates);
        entity.Rates.Clear();
        foreach (var rate in vm.Rates)
        {
            entity.Rates.Add(new AppCurrencyValuationRate
            {
                CurrencyCode = rate.CurrencyCode,
                ExchangeRate = rate.ExchangeRate,
                CreatedDate = DateTime.UtcNow
            });
        }
    }

    private static string BuildResultMessage(AppCurrencyValuation entity, List<AppCurrencyValuationRowViewModel> rows)
    {
        var differences = rows.Where(x => x.Difference != 0).ToList();
        if (differences.Count == 0)
        {
            return "Kur değerlemesi kaydedildi. Kur farkı yok; mahsup fişi oluşturulmadı.";
        }

        var gain = differences.Where(x => x.Difference > 0).Sum(x => x.Difference);
        var loss = -differences.Where(x => x.Difference < 0).Sum(x => x.Difference);
        return $"Kur değerlemesi kaydedildi. {entity.JournalVoucher?.VoucherNo} mahsup fişi: {differences.Count} hesap, "
            + $"kur farkı geliri {gain.ToString("N2", Tr)} TL, gideri {loss.ToString("N2", Tr)} TL.";
    }

    private static string BuildAuditValue(AppCurrencyValuation entity)
    {
        var sb = new StringBuilder();
        sb.Append($"Tarih={entity.ValuationDate:yyyy-MM-dd}");
        sb.Append($", GelirHesapId={entity.GainAccountId}, GiderHesapId={entity.LossAccountId}");
        sb.Append($", Kurlar={string.Join(";", entity.Rates.Select(x => $"{x.CurrencyCode}={x.ExchangeRate.ToString(CultureInfo.InvariantCulture)}"))}");
        sb.Append($", FisId={entity.JournalVoucherId}");
        sb.Append($", IsActive={entity.IsActive == true}");
        return sb.ToString();
    }
}
