using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Raporlar > Cari Raporlar > Cari Extre. Hesap Planı'ndaki Extre ekranıyla aynı
/// hesaplamayı (IAccountMovementService.BuildStatementAsync) ve aynı görünümü kullanır;
/// farkı hesabın formdan seçilmesi ve ayrı bir ekran yetkisine bağlı olmasıdır.
/// </summary>
public class AppAccountStatementReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IAccountMovementService _accountMovementService;

    public AppAccountStatementReportsController(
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
    public async Task<IActionResult> Index(int? accountId, DateTime? startDate, DateTime? endDate)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        AppAccountStatementViewModel? vm = null;
        if (accountId.HasValue)
        {
            vm = await _accountMovementService.BuildStatementAsync(accountId.Value, startDate, endDate);
        }

        vm ??= new AppAccountStatementViewModel { StartDate = startDate?.Date, EndDate = endDate?.Date };
        vm.IsReportMode = true;

        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.AccountCode)
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
            .ToListAsync();

        vm.AccountOptions = accounts
            .Select(x => new SelectListItem($"{x.AccountCode} - {x.AccountName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View("~/Views/AppAccountPlans/Extre.cshtml", vm);
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
