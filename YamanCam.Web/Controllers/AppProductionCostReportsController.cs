using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Dönem Sonu Birim Üretim Maliyet (eski DonemSonuStokUretim.Fr3) ve Tümü
/// (DonemSonuStokUretimTüm.Fr3). Eski mantık:
///   Giderler      = Hesap Planı'nda Özel Kod = Maliyet1..Maliyet5 olan hesapların, seçilen
///                   ŞUBEYE ait dönem içi BORÇ toplamı (muhasebe fişleri + faturalar)
///                   Maliyet1 İşçilik, Maliyet2 Enerji, Maliyet3 Su, Maliyet4 Genel Üretim, Maliyet5 Amortisman
///   Anahtar       = üretim satırının KG'si (hammadde miktarı x hammaddenin Üretim Ağırlığı,
///                   yoksa 1) / şubenin dönemdeki toplam üretim KG'si
///   Gider Dağılımı: satır başına 5 gider sütunu + toplam
///   Tümü          : satır başına Yönetim Giderleri (5 gider toplamı) + Üretim Giderleri
///                   (satırın kendi hammadde maliyeti; eski raporda stok toplamı her satıra
///                   yazılıyordu, düzeltildi) + Toplam ve birim maliyet
/// Yönetim Gideri Dağıtımı ile mamüle zaten yazılmış gider hareketleri (aynı şube, tarih,
/// hesap öneki) tekrar dağıtılmaz; o paylar "Stoğa Yazılan" olarak ayrıca gösterilir.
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
        string? reportType)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var today = DateTime.Today;
        var start = (startDate ?? new DateTime(today.Year, today.Month, 1)).Date;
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
            ReportType = AppProductionCostReportTypes.Types.Contains(reportType) ? reportType! : AppProductionCostReportTypes.Expenses,
            HasRun = workPlaceId.HasValue,
            WorkPlaceOptions = await AppProductionYieldReportsController.WorkPlaceOptionsAsync(_context)
        };

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        /* Eski raporda şube zorunluydu: gider ve üretim şube bazında eşleşir. */
        if (!workPlaceId.HasValue)
        {
            return View(vm);
        }

        vm.WorkPlaceName = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.RecId == workPlaceId.Value)
            .Select(x => x.WorkPlaceName)
            .FirstOrDefaultAsync();

        await LoadExpensesAsync(vm, workPlaceId.Value, start, end);
        await LoadLinesAsync(vm, workPlaceId.Value, start, end);
        Distribute(vm);

        return View(vm);
    }

    private static int ExpenseIndex(string? specialCode)
    {
        var code = (specialCode ?? string.Empty).Trim();
        for (var i = 0; i < AppProductionExpenseTypes.Items.Length; i++)
        {
            if (string.Equals(code, AppProductionExpenseTypes.Items[i].Code, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private async Task LoadExpensesAsync(AppProductionCostReportViewModel vm, int workPlaceId, DateTime start, DateTime end)
    {
        var accounts = (await _context.AppAccountPlans.AsNoTracking()
                .Select(x => new { x.RecId, x.AccountCode, x.AccountName, x.SpecialCode })
                .ToListAsync())
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName, Index = ExpenseIndex(x.SpecialCode) })
            .Where(x => x.Index >= 0)
            .ToDictionary(x => x.RecId);

        if (accounts.Count == 0)
        {
            return;
        }

        var endExclusive = end.AddDays(1);
        var movements = (await _accountMovementService.BuildMovementsAsync(accounts.Keys.ToList()))
            .Where(x => x.WorkPlaceId == workPlaceId && x.Date >= start && x.Date < endExclusive)
            .ToList();

        var distributions = (await _context.AppOverheadDistributions.AsNoTracking()
                .Where(x => x.IsActive != false && x.WorkPlaceId == workPlaceId
                    && x.StartDate < endExclusive && x.EndDate >= start)
                .Select(x => new { x.StartDate, x.EndDate, x.AccountCodes })
                .ToListAsync())
            .Select(x => new
            {
                x.StartDate,
                EndExclusive = x.EndDate.Date.AddDays(1),
                Codes = ProductionReportCalculator.ParseCodes(x.AccountCodes)
            })
            .ToList();

        bool IsDistributed(AppAccountMovement m) => distributions.Any(d =>
            m.Date >= d.StartDate && m.Date < d.EndExclusive
            && d.Codes.Any(c => AccountMovementService.IsInScope(c, accounts[m.AccountId].AccountCode)));

        vm.ExcludedDistributedExpense = movements.Where(IsDistributed).Sum(x => x.DebitAmount);

        vm.Expenses = movements
            .Where(x => !IsDistributed(x))
            .GroupBy(x => x.AccountId)
            .Select(g => new AppProductionCostExpenseViewModel
            {
                AccountId = g.Key,
                AccountCode = accounts[g.Key].AccountCode,
                AccountName = accounts[g.Key].AccountName,
                ExpenseType = AppProductionExpenseTypes.Items[accounts[g.Key].Index].Name,
                Amount = g.Sum(x => x.DebitAmount)
            })
            .Where(x => x.Amount != 0)
            .OrderBy(x => x.AccountCode, StringComparer.Ordinal)
            .ToList();

        foreach (var expense in vm.Expenses)
        {
            vm.ExpenseTotals[accounts[expense.AccountId].Index] += expense.Amount;
        }
    }

    private async Task LoadLinesAsync(AppProductionCostReportViewModel vm, int workPlaceId, DateTime start, DateTime end)
    {
        var endExclusive = end.AddDays(1);
        var lines = await _context.AppProductionVoucherLines.AsNoTracking()
            .Where(x => x.Voucher != null && x.Voucher.IsActive != false
                && x.Voucher.WorkPlaceId == workPlaceId
                && x.Voucher.ProductionDate >= start && x.Voucher.ProductionDate < endExclusive)
            .OrderBy(x => x.Voucher!.ProductionDate)
            .ThenBy(x => x.VoucherId)
            .ThenBy(x => x.LineNo)
            .Select(x => new
            {
                x.VoucherId,
                x.Voucher!.VoucherNo,
                x.Voucher.ProductionDate,
                x.RawMaterialStockId,
                x.ProductStockId,
                RawMaterialName = x.RawMaterialStock != null ? x.RawMaterialStock.StockCode + " - " + x.RawMaterialStock.StockName : string.Empty,
                RawWeight = x.RawMaterialStock != null ? x.RawMaterialStock.ProductionWeight : null,
                ProductName = x.ProductStock != null ? x.ProductStock.StockCode + " - " + x.ProductStock.StockName : string.Empty,
                ProductUnitCode = x.ProductStock != null && x.ProductStock.StockUnit != null ? x.ProductStock.StockUnit.UnitCode : null,
                x.RawMaterialQuantity,
                x.RawMaterialNetAmount,
                x.ProductQuantity
            })
            .ToListAsync();

        var posted = await _context.AppOverheadDistributionLines.AsNoTracking()
            .Where(x => x.Distribution != null && x.Distribution.IsActive != false
                && x.Distribution.WorkPlaceId == workPlaceId
                && x.ProductionDate >= start && x.ProductionDate < endExclusive)
            .GroupBy(x => new { x.ProductionVoucherId, x.RawMaterialStockId, x.ProductStockId })
            .Select(g => new { g.Key.ProductionVoucherId, g.Key.RawMaterialStockId, g.Key.ProductStockId, Amount = g.Sum(x => x.Amount) })
            .ToListAsync();

        var items = lines.Select(x => new
        {
            Key = (x.VoucherId, x.RawMaterialStockId, x.ProductStockId),
            Line = new AppProductionCostLineViewModel
            {
                ProductionDate = x.ProductionDate,
                VoucherNo = x.VoucherNo,
                RawMaterialName = x.RawMaterialName,
                ProductName = x.ProductName,
                ProductUnitCode = x.ProductUnitCode,
                RawMaterialQuantity = x.RawMaterialQuantity,
                ProductQuantity = x.ProductQuantity,
                RawMaterialCost = x.RawMaterialNetAmount,
                Weight = x.RawMaterialQuantity * (x.RawWeight is { } w && w != 0m ? w : 1m)
            }
        }).ToList();

        /* Stoğa yazılmış pay, aynı fiş + hammadde + mamül satırlarına KG oranında bölünür. */
        foreach (var p in posted)
        {
            var matches = items
                .Where(i => i.Key == (p.ProductionVoucherId, p.RawMaterialStockId, p.ProductStockId))
                .Select(i => i.Line)
                .ToList();
            var weight = matches.Sum(x => x.Weight);
            foreach (var line in matches)
            {
                line.PostedOverhead = weight != 0 ? p.Amount * line.Weight / weight : p.Amount / matches.Count;
            }
        }

        vm.Lines = items.Select(x => x.Line).ToList();
        vm.TotalWeight = vm.Lines.Sum(x => x.Weight);
    }

    /// <summary>Her gider türünü satırların KG payına göre dağıtır; kuruş farkı en büyük satıra.</summary>
    private static void Distribute(AppProductionCostReportViewModel vm)
    {
        if (vm.TotalWeight == 0 || vm.Lines.Count == 0)
        {
            return;
        }

        var largest = vm.Lines.OrderByDescending(x => x.Weight).First();
        foreach (var line in vm.Lines)
        {
            line.SharePercent = line.Weight / vm.TotalWeight * 100m;
        }

        for (var i = 0; i < vm.ExpenseTotals.Length; i++)
        {
            var total = vm.ExpenseTotals[i];
            if (total == 0)
            {
                continue;
            }

            foreach (var line in vm.Lines)
            {
                line.Expenses[i] = Math.Round(total * line.Weight / vm.TotalWeight, 2, MidpointRounding.AwayFromZero);
            }

            largest.Expenses[i] += total - vm.Lines.Sum(x => x.Expenses[i]);
        }
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
