using System.Globalization;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Dönem Sonu Raporu Birim / Birim Eksiler (eski DonemSonuStokBirim(Eksiler).Fr3).
/// Hareketler Stok Detay ile aynı kaynaktan (StockMovementService) gelir.
///   Önceki Zaman Devir   = başlangıç tarihinden ÖNCEKİ tüm hareketler (eski raporda
///                          başlangıç günü hem devirde hem dönemde sayılıyordu; düzeltildi)
///   Aktif Zaman Üretim   = dönemdeki Üretim Giriş + Üretim Çıkış
///   Aktif Zaman Satış    = dönemdeki Satış + Satış İade
///   Aktif Zaman Transfer = dönemdeki Transfer Giriş + Transfer Çıkış
///   Aktif Zaman Bakiye   = Devir + Üretim + Satış + Transfer (eski rapordaki gibi; diğer fişler girmez)
/// KG = miktar x stok kartındaki Üretim Ağırlığı (yoksa 1).
/// </summary>
public class AppPeriodEndUnitReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;
    private readonly IStockMovementService _stockMovementService;

    public AppPeriodEndUnitReportsController(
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
        string? stockType,
        bool negativesOnly = false,
        bool run = false)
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

        /* İlk açılışta "Mamul" süzgeci; formdan boş gönderilirse tüm stoklar. */
        var type = run ? (string.IsNullOrWhiteSpace(stockType) ? null : stockType.Trim()) : "Mamul";

        var vm = new AppPeriodEndUnitReportViewModel
        {
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            StockGroupId = stockGroupId,
            StockType = type,
            NegativesOnly = negativesOnly
        };

        var stocks = (await _context.AppStocks.AsNoTracking()
                .Select(x => new
                {
                    x.RecId,
                    x.StockCode,
                    x.StockName,
                    x.StockType,
                    x.StockGroupId,
                    x.ProductionWeight,
                    UnitCode = x.StockUnit != null ? x.StockUnit.UnitCode : null
                })
                .ToListAsync())
            .Where(x => !stockGroupId.HasValue || x.StockGroupId == stockGroupId.Value)
            .Where(x => type is null || Normalize(x.StockType) == Normalize(type))
            .ToDictionary(x => x.RecId);

        var endExclusive = end.AddDays(1);
        var movements = (await _stockMovementService.BuildMovementsAsync())
            .Where(x => x.TransactionDate < endExclusive && stocks.ContainsKey(x.StockId))
            .Where(x => !workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value);

        var rows = new List<AppPeriodEndUnitRowViewModel>();
        foreach (var g in movements.GroupBy(x => new { x.StockId, x.WorkPlaceId, x.WorkPlaceName }))
        {
            var stock = stocks[g.Key.StockId];
            var row = new AppPeriodEndUnitRowViewModel
            {
                WorkPlaceName = g.Key.WorkPlaceName,
                StockCode = stock.StockCode,
                StockName = stock.StockName,
                UnitCode = stock.UnitCode,
                Weight = stock.ProductionWeight is { } w && w != 0m ? w : 1m
            };

            foreach (var m in g)
            {
                if (m.TransactionDate < start)
                {
                    row.OpeningQuantity += m.Quantity;
                    continue;
                }

                switch (m.TransactionType)
                {
                    case AppStockMovementTypes.ProductionIn:
                    case AppStockMovementTypes.ProductionOut:
                        row.ProductionQuantity += m.Quantity;
                        break;
                    case AppStockMovementTypes.Sales:
                    case AppStockMovementTypes.SalesReturn:
                        row.SalesQuantity += m.Quantity;
                        break;
                    case AppStockMovementTypes.TransferIn:
                    case AppStockMovementTypes.TransferOut:
                        row.TransferQuantity += m.Quantity;
                        break;
                }
            }

            if (row.OpeningQuantity == 0 && row.ProductionQuantity == 0 && row.SalesQuantity == 0 && row.TransferQuantity == 0)
            {
                continue;
            }

            if (negativesOnly && row.BalanceKg >= 0)
            {
                continue;
            }

            rows.Add(row);
        }

        vm.Rows = rows
            .OrderBy(x => x.WorkPlaceName, StringComparer.CurrentCulture)
            .ThenBy(x => x.StockCode, StringComparer.Ordinal)
            .ToList();

        vm.WorkPlaceOptions = await AppProductionYieldReportsController.WorkPlaceOptionsAsync(_context);
        vm.StockGroupOptions = (await _context.AppStockGroups.AsNoTracking()
                .Where(x => x.IsActive != false)
                .OrderBy(x => x.GroupCode)
                .Select(x => new { x.RecId, x.GroupCode, x.GroupName })
                .ToListAsync())
            .Select(x => new SelectListItem($"{x.GroupCode} - {x.GroupName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    /// <summary>"Mamül" / "MAMUL" / " mamul " aynı kabul edilir.</summary>
    private static string Normalize(string? value) =>
        (value ?? string.Empty).Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR"))
            .Replace('Ü', 'U').Replace('Ö', 'O').Replace('Ç', 'C').Replace('Ş', 'S').Replace('Ğ', 'G').Replace('İ', 'I');

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
