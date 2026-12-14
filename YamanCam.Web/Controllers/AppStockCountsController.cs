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
/// Sayım Kaydı giriş ekranı. Bir şubede belirli bir dönem için (başlangıç - bitiş tarihi)
/// yapılan stok sayımını kaydeder. "Stokları Getir" ile aktif stoklar satır olarak yüklenir,
/// her satırda sayım miktarı girilir. Fiş üzerinde döviz/KDV/tutar yoktur. Yapı
/// AppStockOpeningsController ile aynıdır.
///
/// Sayım Farkı: sayımın bitiş tarihi itibarıyla şubedeki sistem bakiyesi (StockMovementService)
/// ile sayılan miktar karşılaştırılır. "Fark Fişlerini Oluştur" ile eksikler tek bir Sayım
/// Eksiği Stok Çıkış Fişi'ne, fazlalar tek bir Sayım Fazlası Stok Açılış Fişi'ne, yürüyen
/// ortalama birim maliyetle aktarılır. Fişler sayım kaydına bağlanır (DifferenceIssueId /
/// DifferenceOpeningId); tekrar çalıştırıldığında aynı fişlerin satırları yenilenir. Sistem
/// bakiyesi hesaplanırken bu sayımın kendi fark fişleri hariç tutulur, böylece fişler
/// oluşturulduktan sonra da ekran aynı farkı gösterir.
/// </summary>
public class AppStockCountsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IStockMovementService _stockMovementService;

    public AppStockCountsController(
        ApplicationDbContext context,
        IAppLogService appLogService,
        IUserRightService userRightService,
        IAppSettingService appSettingService,
        IStockMovementService stockMovementService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
        _stockMovementService = stockMovementService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool showDeleted = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppStockCounts.AsNoTracking();

        query = showDeleted
            ? query.Where(x => x.IsActive == false)
            : query.Where(x => x.IsActive != false);

        var items = await query
            .OrderByDescending(x => x.StartDate)
            .ThenByDescending(x => x.RecId)
            .Select(x => new AppStockCountListItemViewModel
            {
                RecId = x.RecId,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                LineCount = x.Lines.Count,
                DifferenceIssueNo = x.DifferenceIssue != null && x.DifferenceIssue.IsActive != false ? x.DifferenceIssue.VoucherNo : null,
                DifferenceOpeningNo = x.DifferenceOpening != null && x.DifferenceOpening.IsActive != false ? x.DifferenceOpening.VoucherNo : null
            })
            .ToListAsync();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(new AppStockCountListViewModel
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

        var vm = new AppStockCountEditViewModel();
        await PopulateSelectListsAsync(vm);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View("Edit", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppStockCountEditViewModel vm)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        await ValidateCountAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
            return View("Edit", vm);
        }

        var entity = new AppStockCount { IsActive = true };
        ApplyViewModel(entity, vm);
        entity.CreatedDate = DateTime.UtcNow;
        ApplyLines(entity, vm);

        _context.AppStockCounts.Add(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockCount",
            "Created",
            $"Sayım kaydı oluşturuldu. RecId={entity.RecId}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Sayım kaydı kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppStockCounts
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var vm = MapToViewModel(entity);
        await PopulateSelectListsAsync(vm);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppStockCountEditViewModel vm)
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

        var entity = await _context.AppStockCounts
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        await ValidateCountAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
            return View(vm);
        }

        ApplyViewModel(entity, vm);
        _context.AppStockCountLines.RemoveRange(entity.Lines);
        entity.Lines.Clear();
        ApplyLines(entity, vm);

        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockCount",
            "Updated",
            $"Sayım kaydı güncellendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Sayım kaydı güncellendi.";
        return RedirectToAction(nameof(Index));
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

        var entity = await _context.AppStockCounts
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = false;
        await SetDifferenceVouchersActiveAsync(entity, false);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockCount",
            "Deleted",
            $"Sayım kaydı silindi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Sayım kaydı silindi.";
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

        var entity = await _context.AppStockCounts
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = true;
        await SetDifferenceVouchersActiveAsync(entity, true);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockCount",
            "Restored",
            $"Sayım kaydı geri yüklendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Sayım kaydı geri yüklendi.";
        return RedirectToAction(nameof(Index), new { showDeleted = true });
    }

    [HttpGet]
    public async Task<IActionResult> Difference(int id, bool includeUncounted = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppStockCounts
            .AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.WorkPlace)
            .Include(x => x.DifferenceIssue)
            .Include(x => x.DifferenceOpening)
            .FirstOrDefaultAsync(x => x.RecId == id && x.IsActive != false);

        if (entity is null)
        {
            return NotFound();
        }

        var vm = await BuildDifferenceAsync(entity, includeUncounted);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyDifference(int id, bool includeUncounted = false)
    {
        /* Fiş oluşturduğu için Görüntüleme değil Kayıt yetkisi aranır. */
        var allowed = await _userRightService.HasScreenAccessAsync(User, "AppStockCounts", ScreenActionType.Create);
        if (!allowed)
        {
            return RedirectToAction("Index", "Home");
        }

        var entity = await _context.AppStockCounts
            .Include(x => x.Lines)
            .Include(x => x.WorkPlace)
            .Include(x => x.DifferenceIssue).ThenInclude(x => x!.Lines)
            .Include(x => x.DifferenceOpening).ThenInclude(x => x!.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id && x.IsActive != false);

        if (entity is null)
        {
            return NotFound();
        }

        var vm = await BuildDifferenceAsync(entity, includeUncounted);
        var voucherDate = entity.EndDate.Date;
        var specialCode = $"SAYIM-{entity.RecId}";

        /* Sayım Eksiği -> Stok Çıkış Fişi */
        var shortages = vm.Rows.Where(x => x.Difference < 0).ToList();
        /* Bağlı fiş pasif olsa da (fark kapanmış ya da elle silinmiş) aynı fiş yeniden kullanılır. */
        var issue = entity.DifferenceIssue;
        if (shortages.Count > 0)
        {
            if (issue is null)
            {
                issue = new AppStockIssue
                {
                    VoucherNo = await NextFreeVoucherNoAsync($"SAYIM-{entity.RecId}-E", isIssue: true),
                    IsActive = true,
                    CreatedDate = DateTime.UtcNow
                };
                _context.AppStockIssues.Add(issue);
                entity.DifferenceIssue = issue;
            }
            else
            {
                _context.RemoveRange(issue.Lines);
                issue.Lines.Clear();
            }

            issue.IsActive = true;
            issue.VoucherDate = voucherDate;
            issue.WorkPlaceId = entity.WorkPlaceId;
            issue.TransactionType = AppStockIssueTransactionTypes.SayimEksigi;
            issue.SpecialCode = specialCode;

            var lineNo = 1;
            foreach (var row in shortages)
            {
                var quantity = -row.Difference;
                issue.Lines.Add(new AppStockIssueLine
                {
                    LineNo = lineNo++,
                    StockId = row.StockId,
                    StockUnitId = row.StockUnitId,
                    Quantity = quantity,
                    UnitPrice = row.UnitCost,
                    TotalPrice = Math.Round(quantity * row.UnitCost, 10),
                    CreatedDate = DateTime.UtcNow
                });
            }

            issue.TotalAmount = issue.Lines.Sum(x => x.TotalPrice);
        }
        else if (issue is not null)
        {
            /* Fark kalmadı: fiş boşaltılıp pasife alınır, bağlantı korunur. */
            _context.RemoveRange(issue.Lines);
            issue.Lines.Clear();
            issue.TotalAmount = 0m;
            issue.IsActive = false;
        }

        /* Sayım Fazlası -> Stok Açılış Fişi */
        var surpluses = vm.Rows.Where(x => x.Difference > 0).ToList();
        /* Bağlı fiş pasif olsa da (fark kapanmış ya da elle silinmiş) aynı fiş yeniden kullanılır. */
        var opening = entity.DifferenceOpening;
        if (surpluses.Count > 0)
        {
            if (opening is null)
            {
                opening = new AppStockOpening
                {
                    VoucherNo = await NextFreeVoucherNoAsync($"SAYIM-{entity.RecId}-F", isIssue: false),
                    IsActive = true,
                    CreatedDate = DateTime.UtcNow
                };
                _context.AppStockOpenings.Add(opening);
                entity.DifferenceOpening = opening;
            }
            else
            {
                _context.RemoveRange(opening.Lines);
                opening.Lines.Clear();
            }

            opening.IsActive = true;
            opening.VoucherDate = voucherDate;
            opening.WorkPlaceId = entity.WorkPlaceId;
            opening.TransactionType = AppStockOpeningTransactionTypes.SayimFazlasi;
            opening.SpecialCode = specialCode;

            var lineNo = 1;
            foreach (var row in surpluses)
            {
                opening.Lines.Add(new AppStockOpeningLine
                {
                    LineNo = lineNo++,
                    StockId = row.StockId,
                    StockUnitId = row.StockUnitId,
                    Quantity = row.Difference,
                    UnitPrice = row.UnitCost,
                    TotalPrice = Math.Round(row.Difference * row.UnitCost, 10),
                    CreatedDate = DateTime.UtcNow
                });
            }

            opening.TotalAmount = opening.Lines.Sum(x => x.TotalPrice);
        }
        else if (opening is not null)
        {
            /* Fark kalmadı: fiş boşaltılıp pasife alınır, bağlantı korunur. */
            _context.RemoveRange(opening.Lines);
            opening.Lines.Clear();
            opening.TotalAmount = 0m;
            opening.IsActive = false;
        }

        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockCount",
            "DifferenceApplied",
            $"Sayım farkı fişleri oluşturuldu. RecId={entity.RecId}",
            newValue: $"Eksik={shortages.Count} satır ({(shortages.Count > 0 ? issue?.VoucherNo : "-")}), Fazla={surpluses.Count} satır ({(surpluses.Count > 0 ? opening?.VoucherNo : "-")}), SayilmayanlarSifir={includeUncounted}");

        TempData["SuccessMessage"] = shortages.Count == 0 && surpluses.Count == 0
            ? "Sayım farkı yok; fark fişi oluşturulmadı."
            : $"Sayım farkı fişleri oluşturuldu. Eksik: {shortages.Count} satır, Fazla: {surpluses.Count} satır.";
        return RedirectToAction(nameof(Difference), new { id = entity.RecId, includeUncounted });
    }

    /// <summary>
    /// Sayımın bitiş tarihi (gün sonu) itibarıyla şubedeki sistem bakiyesini ve yürüyen
    /// ortalama birim maliyeti hesaplar, sayılan miktarla karşılaştırır. Bu sayımın kendi
    /// fark fişleri hesaba katılmaz.
    /// </summary>
    private async Task<AppStockCountDifferenceViewModel> BuildDifferenceAsync(AppStockCount entity, bool includeUncounted)
    {
        var endExclusive = entity.EndDate.Date.AddDays(1);
        var movements = await _stockMovementService.BuildMovementsAsync();

        var balances = movements
            .Where(x => x.WorkPlaceId == (entity.WorkPlaceId ?? 0) && x.TransactionDate < endExclusive)
            .Where(x => !(x.TransactionType == AppStockMovementTypes.Issue && x.SourceRecId == entity.DifferenceIssueId))
            .Where(x => !(x.TransactionType == AppStockMovementTypes.Opening && x.SourceRecId == entity.DifferenceOpeningId))
            .GroupBy(x => x.StockId)
            .ToDictionary(g => g.Key, g =>
            {
                var lines = StockMovementService.OrderLines(g);
                StockMovementService.ComputeRunningTotals(lines);
                var last = lines[^1];
                /* Bakiye sıfırlandıysa son bilinen birim maliyet kullanılır. */
                var unitCost = last.RunningUnitCost != 0
                    ? last.RunningUnitCost
                    : lines.LastOrDefault(x => x.RunningUnitCost != 0)?.RunningUnitCost ?? 0m;
                return (Quantity: last.BalanceQuantity, UnitCost: unitCost);
            });

        var counted = entity.Lines
            .GroupBy(x => x.StockId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CountQuantity));

        var stockIds = counted.Keys.ToHashSet();
        if (includeUncounted)
        {
            stockIds.UnionWith(balances.Where(x => x.Value.Quantity != 0).Select(x => x.Key));
        }

        var stocks = await _context.AppStocks.AsNoTracking()
            .Where(x => stockIds.Contains(x.RecId))
            .Select(x => new
            {
                x.RecId,
                x.StockCode,
                x.StockName,
                x.StockUnitId,
                UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null
            })
            .ToListAsync();

        var rows = stocks
            .Select(stock =>
            {
                balances.TryGetValue(stock.RecId, out var balance);
                var isCounted = counted.TryGetValue(stock.RecId, out var countQuantity);
                return new AppStockCountDifferenceRowViewModel
                {
                    StockId = stock.RecId,
                    StockCode = stock.StockCode,
                    StockName = stock.StockName,
                    StockUnitId = stock.StockUnitId,
                    StockUnitCode = stock.UnitCode,
                    IsCounted = isCounted,
                    SystemQuantity = balance.Quantity,
                    CountQuantity = countQuantity,
                    Difference = Math.Round(countQuantity - balance.Quantity, 10),
                    UnitCost = balance.UnitCost
                };
            })
            .OrderBy(x => x.StockCode)
            .ToList();

        return new AppStockCountDifferenceViewModel
        {
            CountId = entity.RecId,
            StartDate = entity.StartDate,
            EndDate = entity.EndDate,
            WorkPlaceName = entity.WorkPlace?.WorkPlaceName,
            IncludeUncounted = includeUncounted,
            DifferenceIssueId = entity.DifferenceIssue is { IsActive: not false } ? entity.DifferenceIssueId : null,
            DifferenceIssueNo = entity.DifferenceIssue is { IsActive: not false } ? entity.DifferenceIssue.VoucherNo : null,
            DifferenceOpeningId = entity.DifferenceOpening is { IsActive: not false } ? entity.DifferenceOpeningId : null,
            DifferenceOpeningNo = entity.DifferenceOpening is { IsActive: not false } ? entity.DifferenceOpening.VoucherNo : null,
            Rows = rows
        };
    }

    private async Task<string> NextFreeVoucherNoAsync(string baseNo, bool isIssue)
    {
        var candidate = baseNo;
        var suffix = 2;
        while (isIssue
            ? await _context.AppStockIssues.AnyAsync(x => x.VoucherNo == candidate)
            : await _context.AppStockOpenings.AnyAsync(x => x.VoucherNo == candidate))
        {
            candidate = $"{baseNo}-{suffix++}";
        }

        return candidate;
    }

    /// <summary>
    /// Sayım kaydı silinince/geri yüklenince ona bağlı fark fişleri de pasif/aktif yapılır.
    /// </summary>
    private async Task SetDifferenceVouchersActiveAsync(AppStockCount entity, bool isActive)
    {
        if (entity.DifferenceIssueId.HasValue)
        {
            var issue = await _context.AppStockIssues.FirstOrDefaultAsync(x => x.RecId == entity.DifferenceIssueId.Value);
            if (issue is not null)
            {
                /* Boşaltılmış (farkı kapanmış) fiş geri yüklemede canlandırılmaz. */
                issue.IsActive = isActive && await _context.AppStockIssueLines.AnyAsync(x => x.IssueId == issue.RecId);
            }
        }

        if (entity.DifferenceOpeningId.HasValue)
        {
            var opening = await _context.AppStockOpenings.FirstOrDefaultAsync(x => x.RecId == entity.DifferenceOpeningId.Value);
            if (opening is not null)
            {
                opening.IsActive = isActive && await _context.AppStockOpeningLines.AnyAsync(x => x.OpeningId == opening.RecId);
            }
        }
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private async Task PopulateSelectListsAsync(AppStockCountEditViewModel vm)
    {
        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        vm.WorkPlaceOptions = workPlaces
            .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var stocks = await _context.AppStocks.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.StockCode)
            .Select(x => new { x.RecId, x.StockCode, x.StockName })
            .ToListAsync();

        vm.StockOptions = stocks
            .Select(x => new SelectListItem($"{x.StockCode} - {x.StockName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task ValidateCountAsync(AppStockCountEditViewModel vm)
    {
        if (vm.EndDate < vm.StartDate)
        {
            ModelState.AddModelError(nameof(vm.EndDate), "Bitiş tarihi başlangıç tarihinden önce olamaz.");
        }

        if (!vm.WorkPlaceId.HasValue ||
            !await _context.AppWorkPlaces.AnyAsync(x => x.RecId == vm.WorkPlaceId.Value))
        {
            ModelState.AddModelError(nameof(vm.WorkPlaceId), "Geçerli bir şube seçilmelidir.");
        }

        vm.Lines = vm.Lines
            .Where(x => x.StockId > 0 || x.CountQuantity != 0)
            .ToList();

        if (vm.Lines.Count < 1)
        {
            ModelState.AddModelError(string.Empty, "En az 1 sayım satırı girilmelidir.");
        }

        var seenStockIds = new HashSet<int>();

        for (var i = 0; i < vm.Lines.Count; i++)
        {
            var line = vm.Lines[i];
            line.LineNo = i + 1;

            if (line.StockId <= 0 || !await _context.AppStocks.AnyAsync(x => x.RecId == line.StockId))
            {
                ModelState.AddModelError($"Lines[{i}].StockId", "Geçerli bir stok seçilmelidir.");
            }
            else if (!seenStockIds.Add(line.StockId))
            {
                ModelState.AddModelError($"Lines[{i}].StockId", "Aynı stok birden fazla satırda olamaz.");
            }

            if (line.CountQuantity < 0)
            {
                ModelState.AddModelError($"Lines[{i}].CountQuantity", "Sayım miktarı negatif olamaz.");
            }
        }
    }

    private AppStockCountEditViewModel MapToViewModel(AppStockCount entity)
    {
        return new AppStockCountEditViewModel
        {
            RecId = entity.RecId,
            StartDate = entity.StartDate,
            EndDate = entity.EndDate,
            WorkPlaceId = entity.WorkPlaceId,
            Lines = entity.Lines
                .OrderBy(x => x.LineNo)
                .Select(x => new AppStockCountLineEditViewModel
                {
                    RecId = x.RecId,
                    LineNo = x.LineNo,
                    StockId = x.StockId,
                    CountQuantity = x.CountQuantity
                })
                .ToList()
        };
    }

    private static void ApplyViewModel(AppStockCount entity, AppStockCountEditViewModel vm)
    {
        entity.StartDate = vm.StartDate;
        entity.EndDate = vm.EndDate;
        entity.WorkPlaceId = vm.WorkPlaceId;
    }

    private static void ApplyLines(AppStockCount entity, AppStockCountEditViewModel vm)
    {
        foreach (var line in vm.Lines)
        {
            entity.Lines.Add(new AppStockCountLine
            {
                LineNo = line.LineNo,
                StockId = line.StockId,
                CountQuantity = line.CountQuantity,
                CreatedDate = DateTime.UtcNow
            });
        }
    }

    private static string BuildAuditValue(AppStockCount entity)
    {
        var sb = new StringBuilder();
        sb.Append($"Baslangic={entity.StartDate:yyyy-MM-dd}, Bitis={entity.EndDate:yyyy-MM-dd}");
        sb.Append($", SubeId={entity.WorkPlaceId}");
        sb.Append($", SatirSayisi={entity.Lines.Count}");
        sb.Append($", IsActive={entity.IsActive == true}");
        return sb.ToString();
    }
}
