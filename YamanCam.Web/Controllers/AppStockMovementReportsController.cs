using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Stok Hareketleri Raporu. Hareketler Stok Detay ekranıyla aynı kaynaktan
/// (StockMovementService) hesaplanır; bakiye ve yürüyen maliyet stok + şube bazında,
/// başlangıç tarihinden önceki hareketler de dahil edilerek bulunur. Böylece rapordaki
/// her grubun ilk satırı dönem başı devri, son satırı dönem sonu bakiyesini gösterir.
/// İşlem türü filtresi bakiye hesaplandıktan sonra uygulanır; filtre bakiyeyi bozmaz.
/// </summary>
public class AppStockMovementReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IStockMovementService _stockMovementService;

    public AppStockMovementReportsController(
        ApplicationDbContext context,
        IUserRightService userRightService,
        IAppSettingService appSettingService,
        IStockMovementService stockMovementService)
    {
        _context = context;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
        _stockMovementService = stockMovementService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? startDate,
        DateTime? endDate,
        int? workPlaceId,
        int? stockGroupId,
        int? stockId,
        string? transactionType,
        bool summary = false)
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

        var stocks = await _context.AppStocks.AsNoTracking()
            .OrderBy(x => x.StockCode)
            .Select(x => new
            {
                x.RecId,
                x.StockCode,
                x.StockName,
                x.StockGroupId,
                x.IsActive,
                UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null
            })
            .ToListAsync();
        var stockMap = stocks.ToDictionary(x => x.RecId);

        var movements = await _stockMovementService.BuildMovementsAsync(stockId);
        var endExclusive = end.AddDays(1);

        var groups = movements
            .Where(x => x.TransactionDate < endExclusive)
            .Where(x => !workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value)
            .Where(x => !stockGroupId.HasValue
                || (stockMap.TryGetValue(x.StockId, out var s) && s.StockGroupId == stockGroupId.Value))
            .GroupBy(x => new { x.StockId, x.WorkPlaceId, x.WorkPlaceName })
            .Select(g =>
            {
                var lines = StockMovementService.OrderLines(g);
                StockMovementService.ComputeRunningTotals(lines);

                var before = lines.Where(x => x.TransactionDate < start).ToList();
                var inPeriod = lines.Where(x => x.TransactionDate >= start).ToList();
                if (!string.IsNullOrWhiteSpace(transactionType))
                {
                    inPeriod = inPeriod.Where(x => x.TransactionType == transactionType).ToList();
                }

                stockMap.TryGetValue(g.Key.StockId, out var stock);

                return new AppStockMovementReportGroupViewModel
                {
                    StockId = g.Key.StockId,
                    StockCode = stock?.StockCode ?? "-",
                    StockName = stock?.StockName ?? "-",
                    StockUnitCode = stock?.UnitCode,
                    WorkPlaceId = g.Key.WorkPlaceId,
                    WorkPlaceName = g.Key.WorkPlaceName,
                    OpeningQuantity = before.Count > 0 ? before[^1].BalanceQuantity : 0m,
                    OpeningUnitCost = before.Count > 0 ? before[^1].RunningUnitCost : 0m,
                    Lines = inPeriod
                };
            })
            .Where(g => g.Lines.Count > 0 || (string.IsNullOrWhiteSpace(transactionType) && g.OpeningQuantity != 0))
            .OrderBy(g => g.StockCode)
            .ThenBy(g => g.WorkPlaceName)
            .ToList();

        var vm = new AppStockMovementReportViewModel
        {
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            StockGroupId = stockGroupId,
            StockId = stockId,
            TransactionType = transactionType,
            Summary = summary,
            StockOptions = stocks
                .Where(x => x.IsActive != false || x.RecId == stockId)
                .Select(x => new SelectListItem($"{x.StockCode} - {x.StockName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
                .ToList(),
            TransactionTypeOptions = AppStockMovementTypes.All
                .Select(x => new SelectListItem(x, x))
                .ToList(),
            Groups = groups
        };

        await PopulateCommonOptionsAsync(vm.WorkPlaceOptions, vm.StockGroupOptions);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(vm);
    }

    private async Task PopulateCommonOptionsAsync(List<SelectListItem> workPlaceOptions, List<SelectListItem> stockGroupOptions)
    {
        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        workPlaceOptions.AddRange(workPlaces
            .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture))));

        var groups = await _context.AppStockGroups.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.GroupCode)
            .Select(x => new { x.RecId, x.GroupCode, x.GroupName })
            .ToListAsync();

        stockGroupOptions.AddRange(groups
            .Select(x => new SelectListItem($"{x.GroupCode} - {x.GroupName}", x.RecId.ToString(CultureInfo.InvariantCulture))));
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
