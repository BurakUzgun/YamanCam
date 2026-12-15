using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Stok Durum Raporu (dönem sonu stok tablosu). Her stok + şube için hareketler
/// StockMovementService ile hesaplanır ve yürüyen ortalama maliyet bitiş tarihine kadar
/// yürütülür. Sütunlar:
///   Devir        = başlangıç tarihinden önceki bakiye + dönem içindeki Açılış fişleri
///   Alış         = Alış - Alış İade
///   Üretim Giriş = Üretim fişinden giren mamul
///   Diğer Giriş  = Transfer Giriş
///   Satış        = Satış - Satış İade
///   Üretime Sarf = Üretim fişinde tüketilen hammadde
///   Diğer Çıkış  = Çıkış Fişi (sarf, fire, sayım eksiği...) + Transfer Çıkış
///   Kalan        = bitiş tarihindeki bakiye; Tutar = kalan miktar x yürüyen maliyet
/// Şube kırılımı kapalıyken şubelerin satırları toplanır; birim maliyet toplam tutar /
/// toplam miktar olarak bulunur (her şubenin kendi maliyet havuzu korunur).
/// </summary>
public class AppStockStatusReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IStockMovementService _stockMovementService;

    public AppStockStatusReportsController(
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
        bool byWorkPlace = false,
        bool showEmpty = false)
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
            .Where(x => !stockGroupId.HasValue || x.StockGroupId == stockGroupId.Value)
            .Select(x => new
            {
                x.RecId,
                x.StockCode,
                x.StockName,
                x.IsActive,
                GroupName = x.StockGroup != null ? x.StockGroup.GroupName : null,
                UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null
            })
            .ToListAsync();
        var stockMap = stocks.ToDictionary(x => x.RecId);

        var movements = await _stockMovementService.BuildMovementsAsync();
        var endExclusive = end.AddDays(1);

        var branchRows = movements
            .Where(x => x.TransactionDate < endExclusive)
            .Where(x => stockMap.ContainsKey(x.StockId))
            .Where(x => !workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value)
            .GroupBy(x => new { x.StockId, x.WorkPlaceId, x.WorkPlaceName })
            .Select(g => BuildRow(g.Key.StockId, g.Key.WorkPlaceName, g, start))
            .ToList();

        List<AppStockStatusReportRowViewModel> rows;
        if (byWorkPlace)
        {
            rows = branchRows;
        }
        else
        {
            rows = branchRows
                .GroupBy(x => x.StockId)
                .Select(g =>
                {
                    var total = new AppStockStatusReportRowViewModel { StockId = g.Key };
                    foreach (var row in g)
                    {
                        total.Add(row);
                    }

                    return total;
                })
                .ToList();
        }

        if (showEmpty)
        {
            var existing = rows.Select(x => x.StockId).ToHashSet();
            rows.AddRange(stocks
                .Where(x => !existing.Contains(x.RecId))
                .Select(x => new AppStockStatusReportRowViewModel { StockId = x.RecId }));
        }
        else
        {
            rows = rows.Where(x => x.HasAnyValue).ToList();
        }

        foreach (var row in rows)
        {
            var stock = stockMap[row.StockId];
            row.StockCode = stock.StockCode;
            row.StockName = stock.StockName;
            row.StockGroupName = stock.GroupName ?? "(Grupsuz)";
            row.StockUnitCode = stock.UnitCode;
        }

        rows = rows
            .OrderBy(x => x.StockGroupName)
            .ThenBy(x => x.StockCode)
            .ThenBy(x => x.WorkPlaceName)
            .ToList();

        var vm = new AppStockStatusReportViewModel
        {
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            StockGroupId = stockGroupId,
            ByWorkPlace = byWorkPlace,
            ShowEmpty = showEmpty,
            Rows = rows
        };

        await PopulateCommonOptionsAsync(vm.WorkPlaceOptions, vm.StockGroupOptions);
        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(vm);
    }

    private static AppStockStatusReportRowViewModel BuildRow(
        int stockId,
        string workPlaceName,
        IEnumerable<AppStockDetailLineViewModel> movements,
        DateTime start)
    {
        var lines = StockMovementService.OrderLines(movements);
        StockMovementService.ComputeRunningTotals(lines);

        var row = new AppStockStatusReportRowViewModel
        {
            StockId = stockId,
            WorkPlaceName = workPlaceName
        };

        var lastBefore = lines.LastOrDefault(x => x.TransactionDate < start);
        if (lastBefore is not null)
        {
            row.OpeningQuantity = lastBefore.BalanceQuantity;
            row.OpeningAmount = lastBefore.BalanceQuantity * lastBefore.RunningUnitCost;
        }

        foreach (var line in lines.Where(x => x.TransactionDate >= start))
        {
            switch (line.TransactionType)
            {
                case AppStockMovementTypes.Opening:
                    row.OpeningQuantity += line.Quantity;
                    row.OpeningAmount += line.NetAmount;
                    break;
                case AppStockMovementTypes.Purchase:
                case AppStockMovementTypes.PurchaseReturn:
                    row.PurchaseQuantity += line.Quantity;
                    break;
                case AppStockMovementTypes.ProductionIn:
                    row.ProductionInQuantity += line.Quantity;
                    break;
                case AppStockMovementTypes.TransferIn:
                case AppStockMovementTypes.MergeIn:
                    row.OtherInQuantity += line.Quantity;
                    break;
                case AppStockMovementTypes.Sales:
                case AppStockMovementTypes.SalesReturn:
                    row.SalesQuantity -= line.Quantity;
                    break;
                case AppStockMovementTypes.ProductionOut:
                    row.ProductionOutQuantity -= line.Quantity;
                    break;
                case AppStockMovementTypes.Issue:
                case AppStockMovementTypes.TransferOut:
                case AppStockMovementTypes.MergeOut:
                    row.OtherOutQuantity -= line.Quantity;
                    break;
            }
        }

        if (lines.Count > 0)
        {
            var last = lines[^1];
            row.ClosingQuantity = last.BalanceQuantity;
            row.ClosingAmount = last.BalanceQuantity * last.RunningUnitCost;
        }

        return row;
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
