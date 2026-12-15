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
/// Stokları Birleştir ekranı. Stok kartında Birleştirme Kodu (MergeStockId) dolu olan
/// stokların, seçilen şubedeki birleştirme günü sonu bakiyesini (miktar + yürüyen ortalama
/// maliyet) birleştirme koduyla gösterilen hedef stoğa aktarır. Eski sistemdeki
/// "Stok Birleştirme" fişinin karşılığıdır: kaynak stok için "Birleştirme Çıkış", hedef
/// stok için "Birleştirme Giriş" hareketi oluşur (bkz. StockMovementService).
/// PeriodDate birleştirme tarihi, ProcessDate işlemin fiilen yapıldığı tarihtir.
/// </summary>
public class AppStockMergesController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IStockMovementService _stockMovementService;
    private readonly IAppSettingService _appSettingService;

    public AppStockMergesController(
        ApplicationDbContext context,
        IAppLogService appLogService,
        IUserRightService userRightService,
        IStockMovementService stockMovementService,
        IAppSettingService appSettingService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
        _stockMovementService = stockMovementService;
        _appSettingService = appSettingService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool showDeleted = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppStockMerges.AsNoTracking();

        query = showDeleted
            ? query.Where(x => x.IsActive == false)
            : query.Where(x => x.IsActive != false);

        var items = await query
            .OrderByDescending(x => x.PeriodDate)
            .ThenByDescending(x => x.RecId)
            .Select(x => new AppStockMergeListItemViewModel
            {
                RecId = x.RecId,
                PeriodDate = x.PeriodDate,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                ProcessDate = x.ProcessDate,
                LineCount = x.Lines.Count,
                TotalAmount = x.Lines.Sum(l => (decimal?)l.TotalAmount) ?? 0m
            })
            .ToListAsync();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(new AppStockMergeListViewModel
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

        var vm = new AppStockMergeEditViewModel();
        await PopulateSelectListsAsync(vm);
        return View("Edit", vm);
    }

    /// <summary>
    /// command = "preview": aktarılacak bakiyeleri hesaplayıp gösterir, kayıt yapmaz.
    /// command = "save": bakiyeleri sunucuda yeniden hesaplayıp kaydeder.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppStockMergeEditViewModel vm, string? command)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        ModelState.Remove(nameof(vm.Lines));
        ModelState.Remove(nameof(vm.SkippedLines));
        await ValidateMergeAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            return View("Edit", vm);
        }

        var (lines, skipped) = await CalculateAsync(vm.WorkPlaceId!.Value, vm.PeriodDate.Date, excludeMergeId: null);

        if (!string.Equals(command, "save", StringComparison.OrdinalIgnoreCase) || lines.Count == 0)
        {
            if (lines.Count == 0)
            {
                ModelState.AddModelError(string.Empty,
                    "Bu şubede, seçilen tarih itibarıyla birleştirilecek bakiye yok. " +
                    "Birleştirme, stok kartında Birleştirme Kodu dolu olan ve bakiyesi bulunan stoklar için yapılır.");
            }

            vm.Lines = lines;
            vm.SkippedLines = skipped;
            vm.HasPreview = lines.Count > 0;
            await PopulateSelectListsAsync(vm);
            return View("Edit", vm);
        }

        var entity = new AppStockMerge
        {
            IsActive = true,
            ProcessDate = DateTime.Now,
            CreatedDate = DateTime.UtcNow
        };
        ApplyViewModel(entity, vm);
        ReplaceLines(entity, lines);

        _context.AppStockMerges.Add(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockMerge",
            "Created",
            $"Stokları Birleştir işlemi oluşturuldu. RecId={entity.RecId}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = $"Stoklar birleştirildi: {lines.Count} stok bakiyesi aktarıldı.";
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

        var entity = await _context.AppStockMerges.AsNoTracking()
            .Include(x => x.Lines).ThenInclude(l => l.SourceStock).ThenInclude(s => s!.StockUnit)
            .Include(x => x.Lines).ThenInclude(l => l.TargetStock)
            .FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var vm = MapToViewModel(entity);
        await PopulateSelectListsAsync(vm);
        return View(vm);
    }

    /// <summary>
    /// Kayıtlı birleştirmeyi, seçilen (değişmiş olabilir) tarih ve şubeye göre yeniden hesaplar.
    /// Bu birleştirmenin kendi hareketleri hesaba katılmaz.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppStockMergeEditViewModel vm)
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

        var entity = await _context.AppStockMerges
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        if (entity.IsActive == false)
        {
            TempData["ErrorMessage"] = "Silinmiş bir birleştirme yeniden hesaplanamaz; önce geri yükleyin.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        ModelState.Remove(nameof(vm.Lines));
        ModelState.Remove(nameof(vm.SkippedLines));
        await ValidateMergeAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            return View(vm);
        }

        var oldAudit = BuildAuditValue(entity);
        var (lines, _) = await CalculateAsync(vm.WorkPlaceId!.Value, vm.PeriodDate.Date, excludeMergeId: entity.RecId);

        ApplyViewModel(entity, vm);
        entity.ProcessDate = DateTime.Now;
        _context.AppStockMergeLines.RemoveRange(entity.Lines);
        entity.Lines.Clear();
        ReplaceLines(entity, lines);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockMerge",
            "Updated",
            $"Stokları Birleştir işlemi yeniden hesaplandı. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = $"Birleştirme yeniden hesaplandı: {lines.Count} stok bakiyesi aktarıldı.";
        return RedirectToAction(nameof(Edit), new { id });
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

        var entity = await _context.AppStockMerges.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = false;
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockMerge",
            "Deleted",
            $"Stokları Birleştir işlemi silindi (aktarılan bakiyeler geri alındı). RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stokları Birleştir işlemi silindi; aktarılan bakiyeler geri alındı.";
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

        var entity = await _context.AppStockMerges.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var duplicate = await _context.AppStockMerges.AsNoTracking()
            .AnyAsync(x => x.RecId != entity.RecId
                && x.IsActive != false
                && x.WorkPlaceId == entity.WorkPlaceId
                && x.PeriodDate == entity.PeriodDate);
        if (duplicate)
        {
            TempData["ErrorMessage"] = "Bu şube için aynı tarihte aktif bir birleştirme var; kayıt geri yüklenemedi.";
            return RedirectToAction(nameof(Index), new { showDeleted = true });
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = true;
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockMerge",
            "Restored",
            $"Stokları Birleştir işlemi geri yüklendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stokları Birleştir işlemi geri yüklendi. Bakiyeler değiştiyse \"Yeniden Hesapla\" ile güncelleyin.";
        return RedirectToAction(nameof(Index), new { showDeleted = true });
    }

    /// <summary>
    /// Şubenin, birleştirme günü sonu (PeriodDate dahil) itibarıyla stok bakiyelerini ve
    /// yürüyen ortalama maliyetlerini hesaplar; Birleştirme Kodu dolu stokların artı
    /// bakiyelerini aktarılacak satır olarak döner. Birleştirme kodu zincirlenmişse
    /// (A → B, B → C) bakiye zincirin son halkasına (C) aktarılır. Eksi bakiyeler
    /// aktarılmaz, ayrı listede bilgi olarak döner.
    /// </summary>
    private async Task<(List<AppStockMergeLineViewModel> Lines, List<AppStockMergeLineViewModel> Skipped)> CalculateAsync(
        int workPlaceId, DateTime periodDate, int? excludeMergeId)
    {
        var stocks = await _context.AppStocks.AsNoTracking()
            .Include(x => x.StockUnit)
            .Select(x => new
            {
                x.RecId,
                x.StockCode,
                x.StockName,
                x.MergeStockId,
                UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null
            })
            .ToDictionaryAsync(x => x.RecId);

        var sources = stocks.Values.Where(x => x.MergeStockId.HasValue && x.MergeStockId != x.RecId).ToList();
        var lines = new List<AppStockMergeLineViewModel>();
        var skipped = new List<AppStockMergeLineViewModel>();
        if (sources.Count == 0)
        {
            return (lines, skipped);
        }

        var endExclusive = periodDate.AddDays(1);
        var sourceIds = sources.Select(x => x.RecId).ToHashSet();
        var movements = (await _stockMovementService.BuildMovementsAsync())
            .Where(x => x.WorkPlaceId == workPlaceId && x.TransactionDate < endExclusive && sourceIds.Contains(x.StockId))
            .Where(x => excludeMergeId == null
                || !(x.SourceRecId == excludeMergeId.Value
                     && (x.TransactionType == AppStockMovementTypes.MergeIn || x.TransactionType == AppStockMovementTypes.MergeOut)))
            .GroupBy(x => x.StockId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var source in sources.OrderBy(x => x.StockCode, StringComparer.Ordinal))
        {
            if (!movements.TryGetValue(source.RecId, out var stockLines))
            {
                continue;
            }

            var ordered = StockMovementService.OrderLines(stockLines);
            StockMovementService.ComputeRunningTotals(ordered);
            var last = ordered[^1];
            var quantity = last.BalanceQuantity;
            if (quantity == 0)
            {
                continue;
            }

            /* Bakiye maliyeti sıfırsa son bilinen birim maliyet kullanılır. */
            var unitCost = last.RunningUnitCost != 0
                ? last.RunningUnitCost
                : ordered.LastOrDefault(x => x.RunningUnitCost != 0)?.RunningUnitCost ?? 0m;

            var targetId = ResolveFinalTarget(source.RecId, id => stocks.TryGetValue(id, out var s) ? s.MergeStockId : null);
            if (!targetId.HasValue || !stocks.TryGetValue(targetId.Value, out var target))
            {
                continue;
            }

            var line = new AppStockMergeLineViewModel
            {
                SourceStockId = source.RecId,
                SourceStockCode = source.StockCode,
                SourceStockName = source.StockName,
                TargetStockId = target.RecId,
                TargetStockCode = target.StockCode,
                TargetStockName = target.StockName,
                UnitCode = source.UnitCode,
                Quantity = quantity,
                UnitCost = unitCost,
                TotalAmount = Math.Round(quantity * unitCost, 10, MidpointRounding.AwayFromZero)
            };

            if (quantity > 0)
            {
                lines.Add(line);
            }
            else
            {
                skipped.Add(line);
            }
        }

        return (lines, skipped);
    }

    /// <summary>
    /// Birleştirme kodu zincirini sonuna kadar izler (A → B → C ise C döner).
    /// Döngü varsa (A → B → A) null döner.
    /// </summary>
    private static int? ResolveFinalTarget(int stockId, Func<int, int?> getMergeStockId)
    {
        var visited = new HashSet<int> { stockId };
        var current = getMergeStockId(stockId);
        while (current.HasValue)
        {
            if (!visited.Add(current.Value))
            {
                return null;
            }

            var next = getMergeStockId(current.Value);
            if (!next.HasValue || next.Value == current.Value)
            {
                return current;
            }

            current = next;
        }

        return null;
    }

    private static void ReplaceLines(AppStockMerge entity, List<AppStockMergeLineViewModel> lines)
    {
        var now = DateTime.UtcNow;
        var lineNo = 1;
        foreach (var line in lines)
        {
            entity.Lines.Add(new AppStockMergeLine
            {
                LineNo = lineNo++,
                SourceStockId = line.SourceStockId,
                TargetStockId = line.TargetStockId,
                Quantity = line.Quantity,
                UnitCost = line.UnitCost,
                TotalAmount = line.TotalAmount,
                CreatedDate = now
            });
        }
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private async Task PopulateSelectListsAsync(AppStockMergeEditViewModel vm)
    {
        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        vm.WorkPlaceOptions = workPlaces
            .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
    }

    private async Task ValidateMergeAsync(AppStockMergeEditViewModel vm)
    {
        if (!vm.WorkPlaceId.HasValue ||
            !await _context.AppWorkPlaces.AnyAsync(x => x.RecId == vm.WorkPlaceId.Value))
        {
            ModelState.AddModelError(nameof(vm.WorkPlaceId), "Geçerli bir şube seçilmelidir.");
            return;
        }

        var date = vm.PeriodDate.Date;
        var duplicate = await _context.AppStockMerges.AsNoTracking()
            .AnyAsync(x => x.RecId != vm.RecId
                && x.IsActive != false
                && x.WorkPlaceId == vm.WorkPlaceId
                && x.PeriodDate == date);
        if (duplicate)
        {
            ModelState.AddModelError(nameof(vm.PeriodDate),
                "Bu şube için aynı tarihte kayıtlı bir birleştirme zaten var. Mevcut kaydı açıp yeniden hesaplayın.");
        }
    }

    private static AppStockMergeEditViewModel MapToViewModel(AppStockMerge entity)
    {
        return new AppStockMergeEditViewModel
        {
            RecId = entity.RecId,
            PeriodDate = entity.PeriodDate,
            WorkPlaceId = entity.WorkPlaceId,
            ProcessDate = entity.ProcessDate,
            IsActive = entity.IsActive != false,
            Lines = entity.Lines
                .OrderBy(x => x.LineNo)
                .Select(x => new AppStockMergeLineViewModel
                {
                    SourceStockId = x.SourceStockId,
                    SourceStockCode = x.SourceStock?.StockCode ?? string.Empty,
                    SourceStockName = x.SourceStock?.StockName ?? string.Empty,
                    TargetStockId = x.TargetStockId,
                    TargetStockCode = x.TargetStock?.StockCode ?? string.Empty,
                    TargetStockName = x.TargetStock?.StockName ?? string.Empty,
                    UnitCode = x.SourceStock?.StockUnit?.UnitCode,
                    Quantity = x.Quantity,
                    UnitCost = x.UnitCost,
                    TotalAmount = x.TotalAmount
                })
                .ToList()
        };
    }

    private static void ApplyViewModel(AppStockMerge entity, AppStockMergeEditViewModel vm)
    {
        entity.PeriodDate = vm.PeriodDate.Date;
        entity.WorkPlaceId = vm.WorkPlaceId;
    }

    private static string BuildAuditValue(AppStockMerge entity)
    {
        var sb = new StringBuilder();
        sb.Append($"Donem={entity.PeriodDate:yyyy-MM-dd}, SubeId={entity.WorkPlaceId}");
        sb.Append($", IslemTarihi={entity.ProcessDate:yyyy-MM-dd HH:mm}");
        sb.Append($", IsActive={entity.IsActive == true}");
        sb.Append($", Satir={entity.Lines.Count}");
        foreach (var line in entity.Lines.OrderBy(x => x.LineNo))
        {
            sb.Append(CultureInfo.InvariantCulture, $"; {line.SourceStockId}->{line.TargetStockId} {line.Quantity:0.####} x {line.UnitCost:0.####}");
        }

        return sb.ToString();
    }
}
