using System.Globalization;
using System.Text;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

public class AppStocksController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IStockMovementService _stockMovementService;

    public AppStocksController(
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
    public async Task<IActionResult> Index(bool showPassive = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppStocks.AsNoTracking();

        if (showPassive)
        {
            query = query.Where(x => x.IsActive == false);
        }
        else
        {
            query = query.Where(x => x.IsActive != false);
        }

        var items = await query
            .OrderBy(x => x.StockCode)
            .Select(x => new AppStockListItemViewModel
            {
                RecId = x.RecId,
                StockCode = x.StockCode,
                StockName = x.StockName,
                StockGroupName = x.StockGroup != null ? x.StockGroup.GroupName : null,
                StockUnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null,
                PurchaseVatLabel = x.PurchaseVat != null ? x.PurchaseVat.VatCode : null,
                SalesVatLabel = x.SalesVat != null ? x.SalesVat.VatCode : null,
                Barcode = x.Barcode,
                StockType = x.StockType,
                ProductionWeight = x.ProductionWeight,
                ExtraInfoName = x.ExtraInfo != null ? x.ExtraInfo.InfoName : null,
                IsActive = x.IsActive != false
            })
            .ToListAsync();

        return View(new AppStockListViewModel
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

        var vm = new AppStockEditViewModel();
        await PopulateSelectListsAsync(vm);
        return View("Edit", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppStockEditViewModel vm)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        NormalizeCheckboxes(vm);
        await ValidateStockAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            return View("Edit", vm);
        }

        var entity = MapToEntity(vm);
        entity.CreatedDate = DateTime.UtcNow;
        _context.AppStocks.Add(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "Stock",
            "Created",
            $"Stok oluşturuldu. Code={entity.StockCode}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stok kaydedildi.";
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

        var entity = await _context.AppStocks.AsNoTracking().FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var vm = MapToViewModel(entity);
        await PopulateSelectListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppStockEditViewModel vm)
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
        var entity = await _context.AppStocks.FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        await ValidateStockAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            return View(vm);
        }

        ApplyViewModel(entity, vm);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "Stock",
            "Updated",
            $"Stok güncellendi. Code={entity.StockCode}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Stok güncellendi.";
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

        var entity = await _context.AppStocks.FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var stockCode = entity.StockCode;
        var oldAudit = BuildAuditValue(entity);

        _context.AppStocks.Remove(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "Stock",
            "Deleted",
            $"Stok silindi. Code={stockCode}",
            oldValue: oldAudit);

        TempData["SuccessMessage"] = "Stok silindi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Detail(int id, int? workPlaceId, string? transactionType)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var stock = await _context.AppStocks.AsNoTracking()
            .Include(x => x.StockGroup)
            .Include(x => x.StockUnit)
            .FirstOrDefaultAsync(x => x.RecId == id);

        if (stock is null)
        {
            return NotFound();
        }

        var movements = await _stockMovementService.BuildMovementsAsync(id);

        var branchSummaries = movements
            .GroupBy(x => x.WorkPlaceName)
            .Select(g => new AppStockDetailBranchSummaryViewModel
            {
                WorkPlaceName = g.Key,
                TotalIn = g.Where(x => x.Quantity > 0).Sum(x => x.Quantity),
                TotalOut = g.Where(x => x.Quantity < 0).Sum(x => x.Quantity),
                Balance = g.Sum(x => x.Quantity)
            })
            .OrderBy(x => x.WorkPlaceName)
            .ToList();

        var filtered = movements.AsEnumerable();
        if (workPlaceId.HasValue)
        {
            filtered = filtered.Where(x => x.WorkPlaceId == workPlaceId.Value);
        }

        if (!string.IsNullOrWhiteSpace(transactionType))
        {
            filtered = filtered.Where(x => x.TransactionType == transactionType);
        }

        var branchGroups = filtered
            .GroupBy(x => new { x.WorkPlaceId, x.WorkPlaceName })
            .OrderBy(g => g.Key.WorkPlaceName)
            .Select(g =>
            {
                var branchLines = g
                    .OrderBy(x => x.TransactionDate)
                    .ThenBy(x => AppStockMovementTypes.GetSortOrder(x.TransactionType))
                    .ThenBy(x => x.SourceRecId)
                    .ToList();

                StockMovementService.ComputeRunningTotals(branchLines);

                return new AppStockDetailBranchGroupViewModel
                {
                    WorkPlaceName = g.Key.WorkPlaceName,
                    Lines = branchLines
                };
            })
            .ToList();

        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        var vm = new AppStockDetailViewModel
        {
            StockId = stock.RecId,
            StockCode = stock.StockCode,
            StockName = stock.StockName,
            StockGroupName = stock.StockGroup?.GroupName,
            StockUnitCode = stock.StockUnit?.UnitCode,
            WorkPlaceId = workPlaceId,
            TransactionType = transactionType,
            WorkPlaceOptions = workPlaces
                .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
                .ToList(),
            TransactionTypeOptions = new List<SelectListItem>
            {
                new(AppStockMovementTypes.Opening, AppStockMovementTypes.Opening),
                new(AppStockMovementTypes.Purchase, AppStockMovementTypes.Purchase),
                new(AppStockMovementTypes.FreightCost, AppStockMovementTypes.FreightCost),
                new(AppStockMovementTypes.SalesReturn, AppStockMovementTypes.SalesReturn),
                new(AppStockMovementTypes.TransferIn, AppStockMovementTypes.TransferIn),
                new(AppStockMovementTypes.ProductionIn, AppStockMovementTypes.ProductionIn),
                new(AppStockMovementTypes.TransferOut, AppStockMovementTypes.TransferOut),
                new(AppStockMovementTypes.PurchaseReturn, AppStockMovementTypes.PurchaseReturn),
                new(AppStockMovementTypes.Sales, AppStockMovementTypes.Sales),
                new(AppStockMovementTypes.ProductionOut, AppStockMovementTypes.ProductionOut),
                new(AppStockMovementTypes.Issue, AppStockMovementTypes.Issue),
                new(AppStockMovementTypes.MergeIn, AppStockMovementTypes.MergeIn),
                new(AppStockMovementTypes.MergeOut, AppStockMovementTypes.MergeOut),
                new(AppStockMovementTypes.OverheadCost, AppStockMovementTypes.OverheadCost)
            },
            BranchSummaries = branchSummaries,
            BranchGroups = branchGroups
        };

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(vm);
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private void NormalizeCheckboxes(AppStockEditViewModel vm)
    {
        vm.IsActive = string.Equals(Request.Form["IsActive"], "true", StringComparison.Ordinal);
    }

    private async Task PopulateSelectListsAsync(AppStockEditViewModel vm)
    {
        var groups = await _context.AppStockGroups.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.GroupCode)
            .Select(x => new { x.RecId, x.GroupCode, x.GroupName })
            .ToListAsync();

        vm.StockGroupOptions = groups
            .Select(x => new SelectListItem($"{x.GroupCode} - {x.GroupName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var units = await _context.AppStockUnits.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.UnitCode)
            .Select(x => new { x.RecId, x.UnitCode, x.UnitName })
            .ToListAsync();

        vm.StockUnitOptions = units
            .Select(x => new SelectListItem($"{x.UnitCode} - {x.UnitName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var vats = await _context.AppVatDefinitions.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.VatCode)
            .Select(x => new { x.RecId, x.VatCode, x.VatName, x.VatRate })
            .ToListAsync();

        vm.VatOptions = vats
            .Select(x => new SelectListItem(
                $"{x.VatCode} - {x.VatName} (%{x.VatRate.ToString("0.##", CultureInfo.InvariantCulture)})",
                x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var mergeStocks = await _context.AppStocks.AsNoTracking()
            .Where(x => x.IsActive != false && x.RecId != vm.RecId)
            .OrderBy(x => x.StockCode)
            .Select(x => new { x.RecId, x.StockCode, x.StockName })
            .ToListAsync();

        vm.MergeStockOptions = mergeStocks
            .Select(x => new SelectListItem($"{x.StockCode} - {x.StockName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        /* Pasif ek bilgi, yalnızca bu stokta seçili ise listede kalır. */
        var extraInfos = await _context.AppStockExtraInfos.AsNoTracking()
            .Where(x => x.IsActive != false || x.RecId == vm.ExtraInfoId)
            .OrderBy(x => x.InfoName)
            .Select(x => new { x.RecId, x.InfoName, x.Description })
            .ToListAsync();

        vm.ExtraInfoOptions = extraInfos
            .Select(x => new SelectListItem(
                string.IsNullOrWhiteSpace(x.Description) ? x.InfoName : $"{x.InfoName} - {x.Description}",
                x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task ValidateStockAsync(AppStockEditViewModel vm)
    {
        var code = vm.StockCode.Trim().ToUpperInvariant();
        vm.StockCode = code;

        var codeExists = await _context.AppStocks.AnyAsync(x =>
            x.StockCode == code && x.RecId != vm.RecId);
        if (codeExists)
        {
            ModelState.AddModelError(nameof(vm.StockCode), "Bu stok kodu zaten kullanılıyor.");
        }

        if (vm.StockGroupId.HasValue &&
            !await _context.AppStockGroups.AnyAsync(x => x.RecId == vm.StockGroupId.Value))
        {
            ModelState.AddModelError(nameof(vm.StockGroupId), "Geçersiz stok grubu seçildi.");
        }

        if (vm.StockUnitId.HasValue &&
            !await _context.AppStockUnits.AnyAsync(x => x.RecId == vm.StockUnitId.Value))
        {
            ModelState.AddModelError(nameof(vm.StockUnitId), "Geçersiz stok birimi seçildi.");
        }

        if (vm.PurchaseVatId.HasValue &&
            !await _context.AppVatDefinitions.AnyAsync(x => x.RecId == vm.PurchaseVatId.Value))
        {
            ModelState.AddModelError(nameof(vm.PurchaseVatId), "Geçersiz alış KDV seçildi.");
        }

        if (vm.SalesVatId.HasValue &&
            !await _context.AppVatDefinitions.AnyAsync(x => x.RecId == vm.SalesVatId.Value))
        {
            ModelState.AddModelError(nameof(vm.SalesVatId), "Geçersiz satış KDV seçildi.");
        }

        if (vm.ProductionWeight.HasValue && vm.ProductionWeight.Value < 0)
        {
            ModelState.AddModelError(nameof(vm.ProductionWeight), "Üretim ağırlığı negatif olamaz.");
        }

        if (vm.MergeStockId.HasValue)
        {
            if (vm.MergeStockId.Value == vm.RecId)
            {
                ModelState.AddModelError(nameof(vm.MergeStockId), "Bir stok, birleştirme kodu olarak kendisini seçemez.");
            }
            else if (!await _context.AppStocks.AnyAsync(x => x.RecId == vm.MergeStockId.Value))
            {
                ModelState.AddModelError(nameof(vm.MergeStockId), "Geçersiz birleştirme kodu seçildi.");
            }
        }

        if (vm.ExtraInfoId.HasValue && !await _context.AppStockExtraInfos.AnyAsync(x => x.RecId == vm.ExtraInfoId.Value))
        {
            ModelState.AddModelError(nameof(vm.ExtraInfoId), "Geçersiz ek bilgi seçildi.");
        }
    }

    private static AppStockEditViewModel MapToViewModel(AppStock entity)
    {
        return new AppStockEditViewModel
        {
            RecId = entity.RecId,
            StockCode = entity.StockCode,
            StockName = entity.StockName,
            StockGroupId = entity.StockGroupId,
            StockUnitId = entity.StockUnitId,
            PurchaseVatId = entity.PurchaseVatId,
            SalesVatId = entity.SalesVatId,
            Barcode = entity.Barcode,
            StockType = entity.StockType,
            ProductionWeight = entity.ProductionWeight,
            MergeStockId = entity.MergeStockId,
            ExtraInfoId = entity.ExtraInfoId,
            IsActive = entity.IsActive != false
        };
    }

    private static AppStock MapToEntity(AppStockEditViewModel vm)
    {
        var entity = new AppStock();
        ApplyViewModel(entity, vm);
        return entity;
    }

    private static void ApplyViewModel(AppStock entity, AppStockEditViewModel vm)
    {
        entity.StockCode = vm.StockCode.Trim().ToUpperInvariant();
        entity.StockName = vm.StockName.Trim();
        entity.StockGroupId = vm.StockGroupId;
        entity.StockUnitId = vm.StockUnitId;
        entity.PurchaseVatId = vm.PurchaseVatId;
        entity.SalesVatId = vm.SalesVatId;
        entity.Barcode = string.IsNullOrWhiteSpace(vm.Barcode) ? null : vm.Barcode.Trim();
        entity.StockType = string.IsNullOrWhiteSpace(vm.StockType) ? null : vm.StockType.Trim();
        entity.ProductionWeight = vm.ProductionWeight;
        entity.MergeStockId = vm.MergeStockId;
        entity.ExtraInfoId = vm.ExtraInfoId;
        entity.IsActive = vm.IsActive;
    }

    private static string BuildAuditValue(AppStock entity)
    {
        var sb = new StringBuilder();
        sb.Append($"Code={entity.StockCode}, Name={entity.StockName}");
        sb.Append($", GroupId={entity.StockGroupId}, UnitId={entity.StockUnitId}");
        sb.Append($", PurchaseVatId={entity.PurchaseVatId}, SalesVatId={entity.SalesVatId}");
        sb.Append($", Barcode={entity.Barcode}, Type={entity.StockType}");
        sb.Append($", ProductionWeight={entity.ProductionWeight}");
        sb.Append($", MergeStockId={entity.MergeStockId}");
        sb.Append($", ExtraInfoId={entity.ExtraInfoId}");
        sb.Append($", IsActive={entity.IsActive == true}");
        return sb.ToString();
    }
}
