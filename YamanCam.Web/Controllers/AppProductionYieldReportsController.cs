using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Üretim Randıman Raporu (Excel "ÜRTM." sayfası). Aktif üretim fişlerinin satırları Üretim
/// Tarihine göre seçilen döneme (toplam / aylık / 3 aylık) ve hammadde → mamul çiftine göre
/// toplanır:
///   Sevk Edilen = hammadde miktarı, Net Üretim = mamul miktarı,
///   Fire = Sevk - Net Üretim, Randıman % = Net Üretim / Sevk x 100.
/// Tanımlı Fire % fişlerdeki fire oranlarının miktar ağırlıklı ortalamasıdır.
/// </summary>
public class AppProductionYieldReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;

    public AppProductionYieldReportsController(
        ApplicationDbContext context,
        IUserRightService userRightService,
        IAppSettingService appSettingService)
    {
        _context = context;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(DateTime? startDate, DateTime? endDate, int? workPlaceId, string? period)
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

        period = AppProductionReportPeriods.All.Contains(period) ? period! : AppProductionReportPeriods.Quarter;

        var lines = await LoadProductionLinesAsync(_context, start, end, workPlaceId);

        var stockIds = lines.SelectMany(x => new[] { x.RawMaterialStockId, x.ProductStockId }).Distinct().ToList();
        var stocks = await _context.AppStocks.AsNoTracking()
            .Where(x => stockIds.Contains(x.RecId))
            .Select(x => new { x.RecId, x.StockCode, x.StockName, UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null })
            .ToDictionaryAsync(x => x.RecId);

        var periods = ProductionReportCalculator.BuildYield(
            lines,
            period,
            start,
            end,
            id => stocks.TryGetValue(id, out var s) ? $"{s.StockCode} - {s.StockName}" : $"#{id}",
            id => stocks.TryGetValue(id, out var s) ? s.UnitCode : null);

        var vm = new AppProductionYieldReportViewModel
        {
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            Period = period,
            Periods = periods,
            Total = ProductionReportCalculator.Sum(periods.SelectMany(x => x.Rows)),
            WorkPlaceOptions = await WorkPlaceOptionsAsync(_context)
        };

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    /// <summary>Tarih aralığındaki (Üretim Tarihi) aktif üretim fişi satırları.</summary>
    internal static async Task<List<AppProductionReportLine>> LoadProductionLinesAsync(
        ApplicationDbContext context, DateTime start, DateTime end, int? workPlaceId)
    {
        var endExclusive = end.Date.AddDays(1);
        return await context.AppProductionVoucherLines.AsNoTracking()
            .Where(x => x.Voucher != null && x.Voucher.IsActive != false
                && x.Voucher.ProductionDate >= start && x.Voucher.ProductionDate < endExclusive
                && (!workPlaceId.HasValue || x.Voucher.WorkPlaceId == workPlaceId.Value))
            .Select(x => new AppProductionReportLine
            {
                ProductionDate = x.Voucher!.ProductionDate,
                WorkPlaceId = x.Voucher.WorkPlaceId,
                RawMaterialStockId = x.RawMaterialStockId,
                ProductStockId = x.ProductStockId,
                RawMaterialQuantity = x.RawMaterialQuantity,
                RawMaterialNetAmount = x.RawMaterialNetAmount,
                WasteRate = x.WasteRate,
                ProductQuantity = x.ProductQuantity
            })
            .ToListAsync();
    }

    internal static async Task<List<SelectListItem>> WorkPlaceOptionsAsync(ApplicationDbContext context)
    {
        var workPlaces = await context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        return workPlaces
            .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
