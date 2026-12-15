using System.Text;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Stok Ek Bilgiler tanım ekranı (eski sistemdeki "Stok Ek Bilgiler" / STOKEKBILGI).
/// Tanımlar stok kartındaki Ek Bilgi alanında seçilir.
/// </summary>
public class AppStockExtraInfosController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;

    public AppStockExtraInfosController(ApplicationDbContext context, IAppLogService appLogService, IUserRightService userRightService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool showPassive = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppStockExtraInfos.AsNoTracking();
        query = showPassive
            ? query.Where(x => x.IsActive == false)
            : query.Where(x => x.IsActive != false);

        var items = await query
            .OrderBy(x => x.InfoName)
            .Select(x => new AppStockExtraInfoListItemViewModel
            {
                RecId = x.RecId,
                InfoName = x.InfoName,
                Description = x.Description,
                StockCount = _context.AppStocks.Count(s => s.ExtraInfoId == x.RecId),
                IsActive = x.IsActive != false
            })
            .ToListAsync();

        return View(new AppStockExtraInfoListViewModel
        {
            ShowPassive = showPassive,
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

        return View("Edit", new AppStockExtraInfoEditViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppStockExtraInfoEditViewModel vm)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        NormalizeCheckboxes(vm);
        await ValidateAsync(vm);

        if (!ModelState.IsValid)
        {
            return View("Edit", vm);
        }

        var entity = new AppStockExtraInfo { CreatedDate = DateTime.UtcNow };
        ApplyViewModel(entity, vm);
        _context.AppStockExtraInfos.Add(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockExtraInfo",
            "Created",
            $"Stok ek bilgi oluşturuldu. Name={entity.InfoName}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stok ek bilgi kaydedildi.";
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

        var entity = await _context.AppStockExtraInfos.AsNoTracking().FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        return View(new AppStockExtraInfoEditViewModel
        {
            RecId = entity.RecId,
            InfoName = entity.InfoName,
            Description = entity.Description,
            IsActive = entity.IsActive != false
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppStockExtraInfoEditViewModel vm)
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

        NormalizeCheckboxes(vm);
        var entity = await _context.AppStockExtraInfos.FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        await ValidateAsync(vm);

        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        ApplyViewModel(entity, vm);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockExtraInfo",
            "Updated",
            $"Stok ek bilgi güncellendi. Name={entity.InfoName}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stok ek bilgi güncellendi.";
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

        var entity = await _context.AppStockExtraInfos.FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var usedCount = await _context.AppStocks.CountAsync(x => x.ExtraInfoId == id);
        if (usedCount > 0)
        {
            TempData["ErrorMessage"] =
                $"\"{entity.InfoName}\" {usedCount} stok kartında kullanılıyor, silinemez. Kullanılmayacaksa pasife alabilirsiniz.";
            return RedirectToAction(nameof(Index));
        }

        var oldAudit = BuildAuditValue(entity);
        var name = entity.InfoName;
        _context.AppStockExtraInfos.Remove(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "StockExtraInfo",
            "Deleted",
            $"Stok ek bilgi silindi. Name={name}",
            oldValue: oldAudit);

        TempData["SuccessMessage"] = "Stok ek bilgi silindi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private void NormalizeCheckboxes(AppStockExtraInfoEditViewModel vm)
    {
        vm.IsActive = string.Equals(Request.Form["IsActive"], "true", StringComparison.Ordinal);
    }

    private async Task ValidateAsync(AppStockExtraInfoEditViewModel vm)
    {
        vm.InfoName = (vm.InfoName ?? string.Empty).Trim();
        vm.Description = string.IsNullOrWhiteSpace(vm.Description) ? null : vm.Description.Trim();

        var name = vm.InfoName;
        var exists = await _context.AppStockExtraInfos.AnyAsync(x => x.InfoName == name && x.RecId != vm.RecId);
        if (exists)
        {
            ModelState.AddModelError(nameof(vm.InfoName), "Bu stok ek bilgi zaten tanımlı.");
        }
    }

    private static void ApplyViewModel(AppStockExtraInfo entity, AppStockExtraInfoEditViewModel vm)
    {
        entity.InfoName = vm.InfoName.Trim();
        entity.Description = string.IsNullOrWhiteSpace(vm.Description) ? null : vm.Description.Trim();
        entity.IsActive = vm.IsActive;
    }

    private static string BuildAuditValue(AppStockExtraInfo entity)
    {
        var sb = new StringBuilder();
        sb.Append($"Name={entity.InfoName}, Description={entity.Description}");
        sb.Append($", IsActive={entity.IsActive == true}");
        return sb.ToString();
    }
}
