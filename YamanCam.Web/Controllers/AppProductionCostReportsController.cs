using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Dönem Sonu Birim Üretim Maliyet Raporu (Excel "MLYT" mamul maliyet tablosu).
///   Hammadde Maliyeti = dönemdeki üretim fişlerinde tüketilen hammadde tutarı (mamul bazında)
///   Üretim Giderleri  = kodu verilen öneklerle başlayan hesapların (varsayılan 720 Direkt
///                       İşçilik, 730 Genel Üretim Giderleri) dönem içi net borç bakiyesi
///                       (muhasebe fişleri + faturalar, IAccountMovementService)
///   Gider Payı        = Üretim Giderleri x mamulün dağıtım anahtarındaki payı
///                       (hammadde sarf değeri ya da üretilen miktar)
///   Birim Maliyet     = (Hammadde Maliyeti + Gider Payı) / Üretilen Miktar
/// Şube seçilirse yalnızca üretim fişleri süzülür; giderler şube ayrımı olmadan alınır.
/// </summary>
public class AppProductionCostReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IAccountMovementService _accountMovementService;

    public AppProductionCostReportsController(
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
        int? workPlaceId,
        string? expenseAccountCodes,
        string? distributionKey)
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

        var vm = new AppProductionCostReportViewModel
        {
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            DistributionKey = AppProductionCostKeys.All.Contains(distributionKey) ? distributionKey! : AppProductionCostKeys.RawMaterialValue,
            WorkPlaceOptions = await AppProductionYieldReportsController.WorkPlaceOptionsAsync(_context)
        };

        var codes = expenseAccountCodes is null
            ? ProductionReportCalculator.ParseCodes(vm.ExpenseAccountCodes)
            : ProductionReportCalculator.ParseCodes(expenseAccountCodes);
        vm.ExpenseAccountCodes = string.Join(",", codes);

        vm.Expenses = await BuildExpensesAsync(codes, start, end);

        var lines = await AppProductionYieldReportsController.LoadProductionLinesAsync(_context, start, end, workPlaceId);
        var rows = ProductionReportCalculator.BuildCost(lines, vm.TotalExpense, vm.DistributionKey);

        var stockIds = rows.Select(x => x.ProductStockId).ToList();
        var stocks = await _context.AppStocks.AsNoTracking()
            .Where(x => stockIds.Contains(x.RecId))
            .Select(x => new { x.RecId, x.StockCode, x.StockName, UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null })
            .ToDictionaryAsync(x => x.RecId);

        foreach (var row in rows)
        {
            if (stocks.TryGetValue(row.ProductStockId, out var stock))
            {
                row.ProductCode = stock.StockCode;
                row.ProductName = stock.StockName;
                row.UnitCode = stock.UnitCode;
            }
        }

        vm.Rows = rows.OrderBy(x => x.ProductCode).ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    /// <summary>
    /// Gider hesaplarının dönem içi net (borç - alacak) tutarları. Her hareket yalnızca kendi
    /// hesabına yazıldığından, üst ve alt hesap öneki birlikte verilse de çift sayım olmaz.
    /// </summary>
    private async Task<List<AppProductionCostExpenseViewModel>> BuildExpensesAsync(List<string> codes, DateTime start, DateTime end)
    {
        if (codes.Count == 0)
        {
            return new List<AppProductionCostExpenseViewModel>();
        }

        var accounts = (await _context.AppAccountPlans.AsNoTracking()
                .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
                .ToListAsync())
            .Where(x => codes.Any(c => AccountMovementService.IsInScope(c, x.AccountCode)))
            .ToDictionary(x => x.RecId);

        if (accounts.Count == 0)
        {
            return new List<AppProductionCostExpenseViewModel>();
        }

        var endExclusive = end.AddDays(1);
        var movements = await _accountMovementService.BuildMovementsAsync(accounts.Keys.ToList());

        return movements
            .Where(x => x.Date >= start && x.Date < endExclusive)
            .GroupBy(x => x.AccountId)
            .Select(g => new AppProductionCostExpenseViewModel
            {
                AccountId = g.Key,
                AccountCode = accounts[g.Key].AccountCode,
                AccountName = accounts[g.Key].AccountName,
                Amount = g.Sum(x => x.DebitAmount - x.CreditAmount)
            })
            .Where(x => x.Amount != 0)
            .OrderBy(x => x.AccountCode, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
