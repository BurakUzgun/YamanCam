using System.Globalization;
using System.Text.RegularExpressions;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Sistem > Dönem Devri. Bağlı olunan yıl veritabanının tanımlarını ve devir tarihindeki
/// kapanış bakiyelerini yeni yıl veritabanına aktarır (bkz. PeriodTransferService).
/// "Önizle" hiçbir şey yazmaz; "Devri Başlat" Kayıt yetkisi ister.
/// </summary>
public class AppPeriodTransfersController : Controller
{
    private const string ExecuteCommand = "execute";

    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IPeriodTransferService _periodTransferService;

    public AppPeriodTransfersController(
        ApplicationDbContext context,
        IAppLogService appLogService,
        IUserRightService userRightService,
        IAppSettingService appSettingService,
        IPeriodTransferService periodTransferService)
    {
        _context = context;
        _appLogService = appLogService;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
        _periodTransferService = periodTransferService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var source = _periodTransferService.SourceDatabase;

        /* Veritabanı adı yılla bitiyorsa (Cnt_YamanCam_2026) bir sonraki yıl önerilir. */
        var match = Regex.Match(source, @"(\d{4})$");
        var sourceYear = match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : DateTime.Today.Year;
        var vm = new AppPeriodTransferViewModel
        {
            SourceDatabase = source,
            TargetDatabase = match.Success ? source[..match.Index] + (sourceYear + 1).ToString(CultureInfo.InvariantCulture) : string.Empty,
            TransferDate = new DateTime(sourceYear + 1, 1, 1)
        };

        await PopulateAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(AppPeriodTransferViewModel vm, string? command)
    {
        var isExecute = command == ExecuteCommand;
        var denied = isExecute
            ? (await _userRightService.HasScreenAccessAsync(User, "AppPeriodTransfers", ScreenActionType.Create) ? null : RedirectToAction("Index", "Home"))
            : await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.SourceDatabase = _periodTransferService.SourceDatabase;
        vm.TargetDatabase = (vm.TargetDatabase ?? string.Empty).Trim();

        if (string.Equals(vm.TargetDatabase, vm.SourceDatabase, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(vm.TargetDatabase), "Hedef veritabanı, bağlı olunan veritabanıyla aynı olamaz.");
        }

        if (!vm.BalanceAccountId.HasValue || !await _context.AppAccountPlans.AnyAsync(x => x.RecId == vm.BalanceAccountId.Value))
        {
            ModelState.AddModelError(nameof(vm.BalanceAccountId), "Devir fark hesabı seçilmelidir.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateAsync(vm);
            return View(vm);
        }

        vm.Preview = await _periodTransferService.BuildPreviewAsync(vm.TransferDate, vm.BalanceAccountId!.Value, vm.ExcludedAccountCodes);

        if (isExecute)
        {
            try
            {
                vm.ResultMessages = await _periodTransferService.ExecuteAsync(vm.TargetDatabase, vm.Preview, HttpContext.RequestAborted);

                await _appLogService.WriteInfoAsync(
                    "PeriodTransfer",
                    "Executed",
                    $"Dönem devri yapıldı. {vm.SourceDatabase} -> {vm.TargetDatabase}, Tarih={vm.TransferDate:yyyy-MM-dd}",
                    newValue: string.Join(" | ", vm.ResultMessages));

                TempData["SuccessMessage"] = $"Dönem devri tamamlandı: {vm.SourceDatabase} → {vm.TargetDatabase}.";
            }
            catch (Exception ex)
            {
                await _appLogService.WriteErrorAsync(
                    "PeriodTransfer",
                    "Failed",
                    $"Dönem devri başarısız. {vm.SourceDatabase} -> {vm.TargetDatabase}: {ex.Message}");
                ModelState.AddModelError(string.Empty, $"Devir yapılamadı: {ex.Message}");
            }
        }

        await PopulateAsync(vm);
        return View(vm);
    }

    private async Task PopulateAsync(AppPeriodTransferViewModel vm)
    {
        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.AccountCode)
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
            .ToListAsync();

        vm.AccountOptions = accounts
            .Select(x => new SelectListItem($"{x.AccountCode} - {x.AccountName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        if (PeriodTransferService.IsValidDatabaseName(vm.TargetDatabase))
        {
            try
            {
                (vm.TargetExists, vm.TargetStatus) = await _periodTransferService.GetTargetStatusAsync(vm.TargetDatabase, HttpContext.RequestAborted);
            }
            catch (Exception ex)
            {
                vm.TargetStatus = $"Hedef veritabanı kontrol edilemedi: {ex.Message}";
            }
        }

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
