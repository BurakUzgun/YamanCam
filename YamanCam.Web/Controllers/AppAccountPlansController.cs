using System.Text;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

public class AppAccountPlansController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAccountMovementService _accountMovementService;
    private readonly IAppSettingService _appSettingService;

    public AppAccountPlansController(
        ApplicationDbContext context,
        IAppLogService appLogService,
        IUserRightService userRightService,
        IAccountMovementService accountMovementService,
        IAppSettingService appSettingService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
        _accountMovementService = accountMovementService;
        _appSettingService = appSettingService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool showPassive = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppAccountPlans.AsNoTracking();

        if (showPassive)
        {
            query = query.Where(x => x.IsActive == false);
        }
        else
        {
            query = query.Where(x => x.IsActive != false);
        }

        var accounts = await query
            .OrderBy(x => x.AccountCode)
            .Select(x => new AppAccountPlanListItemViewModel
            {
                RecId = x.RecId,
                AccountCode = x.AccountCode,
                AccountName = x.AccountName,
                CurrencyCode = x.CurrencyCode,
                AccountType = x.AccountType,
                BalanceType = x.BalanceType,
                IsActive = x.IsActive != false
            })
            .ToListAsync();

        var balances = await _accountMovementService.BuildBalancesAsync();

        foreach (var account in accounts)
        {
            account.Balance = balances.TryGetValue(account.RecId, out var balance) ? balance : 0m;
        }

        return View(new AppAccountPlanListViewModel
        {
            ShowPassive = showPassive,
            Items = accounts
        });
    }

    /// <summary>
    /// Hesap ekstresi. Hareketler IAccountMovementService'ten gelir: muhasebe fişleri ile
    /// birlikte bu hesaba kesilmiş alış/satış/iade/gümrük-nakliye faturaları da listelenir.
    /// Başlangıç tarihi verilirse öncesi devir olarak gösterilir.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Extre(int id, DateTime? startDate, DateTime? endDate)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var vm = await _accountMovementService.BuildStatementAsync(id, startDate, endDate);
        if (vm is null)
        {
            return NotFound();
        }

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        return View("Edit", new AppAccountPlanEditViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppAccountPlanEditViewModel vm)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        NormalizeCheckboxes(vm);
        await ValidateAccountPlanAsync(vm);

        if (!ModelState.IsValid)
        {
            return View("Edit", vm);
        }

        var account = MapToEntity(vm);
        account.CreatedDate = DateTime.UtcNow;
        await ApplyHierarchyAsync(account);
        await ApplyDetailFlagAsync(account);
        _context.AppAccountPlans.Add(account);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "AccountPlan",
            "Created",
            $"Hesap planı oluşturuldu. Code={account.AccountCode}",
            newValue: BuildAuditValue(account));

        TempData["SuccessMessage"] = "Hesap planı kaydedildi.";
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

        var account = await _context.AppAccountPlans.AsNoTracking().FirstOrDefaultAsync(x => x.RecId == id);
        if (account is null)
        {
            return NotFound();
        }

        return View(MapToViewModel(account));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppAccountPlanEditViewModel vm)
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
        var account = await _context.AppAccountPlans.FirstOrDefaultAsync(x => x.RecId == id);
        if (account is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(account);
        await ValidateAccountPlanAsync(vm);

        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        ApplyViewModel(account, vm);
        await ApplyHierarchyAsync(account);
        await ApplyDetailFlagAsync(account);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "AccountPlan",
            "Updated",
            $"Hesap planı güncellendi. Code={account.AccountCode}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(account));

        TempData["SuccessMessage"] = "Hesap planı güncellendi.";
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

        var account = await _context.AppAccountPlans.FirstOrDefaultAsync(x => x.RecId == id);
        if (account is null)
        {
            return NotFound();
        }

        var hasChildren = await _context.AppAccountPlans.AnyAsync(x => x.ParentAccountId == id);
        if (hasChildren)
        {
            TempData["ErrorMessage"] = $"{account.AccountCode} hesabı silinemez. Önce alt hesapları silin.";
            return RedirectToAction(nameof(Index));
        }

        var accountCode = account.AccountCode;
        var usedInVat = await _context.AppVatDefinitions.AnyAsync(x =>
            x.PurchaseAccountCode == accountCode
            || x.SalesAccountCode == accountCode
            || x.PurchaseReturnAccountCode == accountCode
            || x.SalesReturnAccountCode == accountCode);
        if (usedInVat)
        {
            TempData["ErrorMessage"] = $"{accountCode} hesabı KDV tanımlarında kullanıldığı için silinemez.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        var parentId = account.ParentAccountId;
        var oldAudit = BuildAuditValue(account);

        _context.AppAccountPlans.Remove(account);
        await _context.SaveChangesAsync();

        if (parentId.HasValue)
        {
            var parent = await _context.AppAccountPlans.FirstOrDefaultAsync(x => x.RecId == parentId.Value);
            if (parent is not null)
            {
                var parentHasChildren = await _context.AppAccountPlans.AnyAsync(x => x.ParentAccountId == parent.RecId);
                parent.IsDetail = !parentHasChildren;
                await _context.SaveChangesAsync();
            }
        }

        await _appLogService.WriteInfoAsync(
            "AccountPlan",
            "Deleted",
            $"Hesap planı silindi. Code={accountCode}",
            oldValue: oldAudit);

        TempData["SuccessMessage"] = "Hesap silindi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private void NormalizeCheckboxes(AppAccountPlanEditViewModel vm)
    {
        vm.IsActive = string.Equals(Request.Form["IsActive"], "true", StringComparison.Ordinal);
    }

    private async Task ValidateAccountPlanAsync(AppAccountPlanEditViewModel vm)
    {
        var code = AccountPlanCodeHelper.NormalizeCode(vm.AccountCode);
        vm.AccountCode = code;

        var codeExists = await _context.AppAccountPlans.AnyAsync(x =>
            x.AccountCode == code && x.RecId != vm.RecId);
        if (codeExists)
        {
            ModelState.AddModelError(nameof(vm.AccountCode), "Bu hesap kodu zaten kullanılıyor.");
        }

        var level = AccountPlanCodeHelper.GetLevelNo(code);
        var parentCode = AccountPlanCodeHelper.GetParentAccountCode(code);
        if (level > 1 && !string.IsNullOrEmpty(parentCode))
        {
            var parentExists = await _context.AppAccountPlans.AnyAsync(x =>
                x.AccountCode == parentCode && x.RecId != vm.RecId);
            if (!parentExists)
            {
                ModelState.AddModelError(
                    nameof(vm.AccountCode),
                    $"Üst hesap bulunamadı: {parentCode}. Önce üst hesabı tanımlayın.");
            }
        }
    }

    private async Task ApplyHierarchyAsync(AppAccountPlan account)
    {
        var code = AccountPlanCodeHelper.NormalizeCode(account.AccountCode);
        account.AccountCode = code;
        account.LevelNo = AccountPlanCodeHelper.GetLevelNo(code);

        var parentCode = AccountPlanCodeHelper.GetParentAccountCode(code);
        if (string.IsNullOrEmpty(parentCode))
        {
            account.ParentAccountId = null;
            return;
        }

        var parent = await _context.AppAccountPlans.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AccountCode == parentCode && x.RecId != account.RecId);

        account.ParentAccountId = parent?.RecId;
    }

    private async Task ApplyDetailFlagAsync(AppAccountPlan account)
    {
        if (account.RecId > 0)
        {
            var hasChildren = await _context.AppAccountPlans.AnyAsync(x => x.ParentAccountId == account.RecId);
            account.IsDetail = !hasChildren;
        }
        else
        {
            account.IsDetail = true;
        }

        if (!account.ParentAccountId.HasValue)
        {
            return;
        }

        var parent = await _context.AppAccountPlans.FirstOrDefaultAsync(x => x.RecId == account.ParentAccountId.Value);
        if (parent is not null)
        {
            parent.IsDetail = false;
        }
    }

    private static AppAccountPlanEditViewModel MapToViewModel(AppAccountPlan account)
    {
        return new AppAccountPlanEditViewModel
        {
            RecId = account.RecId,
            AccountCode = account.AccountCode,
            AccountName = account.AccountName,
            CurrencyCode = account.CurrencyCode,
            AccountType = account.AccountType,
            BalanceType = account.BalanceType,
            SpecialCode = account.SpecialCode,
            Tax = account.Tax,
            TaxNo = account.TaxNo,
            Address = account.Address,
            City = account.City,
            Country = account.Country,
            EMail = account.EMail,
            Person = account.Person,
            Tel = account.Tel,
            Fax = account.Fax,
            Gsm = account.Gsm,
            IsActive = account.IsActive != false
        };
    }

    private static AppAccountPlan MapToEntity(AppAccountPlanEditViewModel vm)
    {
        var account = new AppAccountPlan();
        ApplyViewModel(account, vm);
        return account;
    }

    private static void ApplyViewModel(AppAccountPlan account, AppAccountPlanEditViewModel vm)
    {
        account.AccountCode = AccountPlanCodeHelper.NormalizeCode(vm.AccountCode);
        account.AccountName = vm.AccountName.Trim();
        account.CurrencyCode = vm.CurrencyCode.Trim().ToUpperInvariant();
        account.AccountType = vm.AccountType?.Trim();
        account.BalanceType = string.IsNullOrWhiteSpace(vm.BalanceType) ? null : vm.BalanceType.Trim().ToUpperInvariant();
        account.SpecialCode = TrimOrNull(vm.SpecialCode);
        account.Tax = TrimOrNull(vm.Tax);
        account.TaxNo = TrimOrNull(vm.TaxNo);
        account.Address = TrimOrNull(vm.Address);
        account.City = TrimOrNull(vm.City);
        account.Country = TrimOrNull(vm.Country);
        account.EMail = TrimOrNull(vm.EMail);
        account.Person = TrimOrNull(vm.Person);
        account.Tel = TrimOrNull(vm.Tel);
        account.Fax = TrimOrNull(vm.Fax);
        account.Gsm = TrimOrNull(vm.Gsm);
        account.IsActive = vm.IsActive;
    }

    private static string? TrimOrNull(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string BuildAuditValue(AppAccountPlan account)
    {
        var sb = new StringBuilder();
        sb.Append($"Code={account.AccountCode}, Name={account.AccountName}, Currency={account.CurrencyCode}");
        sb.Append($", Level={account.LevelNo}, ParentId={account.ParentAccountId?.ToString() ?? "-"}");
        sb.Append($", Type={account.AccountType ?? "-"}, Balance={account.BalanceType ?? "-"}");
        sb.Append($", SpecialCode={account.SpecialCode ?? "-"}, TaxNo={account.TaxNo ?? "-"}, Person={account.Person ?? "-"}");
        sb.Append($", IsDetail={account.IsDetail == true}, IsActive={account.IsActive == true}");
        return sb.ToString();
    }
}
