using System.Globalization;
using System.Text;
using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Yönetim Gideri Stok Dağıtımı (eski sistemde yongiddagstok + BlgcVW_YONMALIYET).
/// Seçilen şube ve tarih aralığında, kodu verilen öneklerle başlayan gider hesaplarının
/// (varsayılan 730) o şubeye ait BORÇ toplamı (muhasebe fişleri + faturalar), aynı aralıkta
/// üretim fişlerindeki satırlara KG payına göre dağıtılır:
///   KG               = hammadde miktarı x hammaddenin Üretim Ağırlığı (ağırlık yoksa 1)
///   KG başına gider  = gider toplamı / KG toplamı
///   Satır payı       = satır KG x KG başına gider (kuruş farkı en büyük satıra)
/// Kaydedilen her satır, mamül stoğuna üretim tarihinde miktarı sıfır bir "Yönetim Gideri
/// Payı" maliyet hareketi üretir (bkz. StockMovementService).
/// Eski sistemden farklar: tek gün yerine tarih aralığı; payda yalnızca seçilen şubenin
/// üretimi (eski view'da korelasyonsuzdu); "Hayır" denince işlem durur; aynı şube, aralık ve
/// hesap için ikinci dağıtım yapılamaz (çift sayım engeli).
/// </summary>
public class AppOverheadDistributionsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAppLogService _appLogService;
    private readonly IUserRightService _userRightService;
    private readonly IAccountMovementService _accountMovementService;
    private readonly IAppSettingService _appSettingService;

    public AppOverheadDistributionsController(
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
    public async Task<IActionResult> Index(bool showDeleted = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var query = _context.AppOverheadDistributions.AsNoTracking();
        query = showDeleted
            ? query.Where(x => x.IsActive == false)
            : query.Where(x => x.IsActive != false);

        var items = await query
            .OrderByDescending(x => x.EndDate)
            .ThenByDescending(x => x.RecId)
            .Select(x => new AppOverheadDistributionListItemViewModel
            {
                RecId = x.RecId,
                WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : null,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                AccountCodes = x.AccountCodes,
                TotalExpense = x.TotalExpense,
                UnitExpense = x.UnitExpense,
                LineCount = x.Lines.Count,
                ProcessDate = x.ProcessDate,
                Description = x.Description
            })
            .ToListAsync();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();

        return View(new AppOverheadDistributionListViewModel
        {
            ShowDeleted = showDeleted,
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

        var today = DateTime.Today;
        var vm = new AppOverheadDistributionEditViewModel
        {
            StartDate = new DateTime(today.Year, today.Month, 1),
            EndDate = today
        };
        await PopulateSelectListsAsync(vm);
        return View("Edit", vm);
    }

    /// <summary>
    /// command = "preview": gideri ve satır paylarını hesaplayıp gösterir, kayıt yapmaz.
    /// command = "save": sunucuda yeniden hesaplayıp kaydeder.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AppOverheadDistributionEditViewModel vm, string? command)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        vm.RecId = 0;
        ClearCalculatedState();
        await ValidateDistributionAsync(vm);

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync(vm);
            return View("Edit", vm);
        }

        var calc = await CalculateAsync(vm.WorkPlaceId!.Value, vm.StartDate.Date, vm.EndDate.Date, vm.AccountCodes);
        ApplyCalculation(vm, calc);
        var error = CalculationError(calc);

        if (!string.Equals(command, "save", StringComparison.OrdinalIgnoreCase) || error is not null)
        {
            if (error is not null)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            vm.HasPreview = error is null;
            await PopulateSelectListsAsync(vm);
            return View("Edit", vm);
        }

        var entity = new AppOverheadDistribution
        {
            IsActive = true,
            CreatedDate = DateTime.UtcNow
        };
        ApplyViewModel(entity, vm, calc);

        _context.AppOverheadDistributions.Add(entity);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "OverheadDistribution",
            "Created",
            $"Yönetim gideri dağıtımı oluşturuldu. RecId={entity.RecId}",
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = $"Yönetim gideri dağıtıldı: {calc.Lines.Count} üretim satırına toplam {calc.TotalExpense.ToString("N2", CultureInfo.GetCultureInfo("tr-TR"))} TL.";
        return RedirectToAction(nameof(Edit), new { id = entity.RecId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppOverheadDistributions.AsNoTracking()
            .Include(x => x.Lines).ThenInclude(l => l.ProductionVoucher)
            .Include(x => x.Lines).ThenInclude(l => l.RawMaterialStock)
            .Include(x => x.Lines).ThenInclude(l => l.ProductStock)
            .FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var vm = MapToViewModel(entity);
        await PopulateSelectListsAsync(vm);
        return View(vm);
    }

    /// <summary>
    /// "Yeniden Hesapla": kayıtlı dağıtımı, ekrandaki (değişmiş olabilir) şube, tarih ve
    /// hesap kodlarına göre güncel gider ve üretim kayıtlarıyla yeniden hesaplayıp kaydeder.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AppOverheadDistributionEditViewModel vm)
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

        var entity = await _context.AppOverheadDistributions
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        if (entity.IsActive == false)
        {
            TempData["ErrorMessage"] = "Silinmiş bir dağıtım yeniden hesaplanamaz; önce geri yükleyin.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        ClearCalculatedState();
        await ValidateDistributionAsync(vm);

        if (!ModelState.IsValid)
        {
            vm.IsActive = true;
            await PopulateSelectListsAsync(vm);
            return View(vm);
        }

        var calc = await CalculateAsync(vm.WorkPlaceId!.Value, vm.StartDate.Date, vm.EndDate.Date, vm.AccountCodes);
        var error = CalculationError(calc);
        if (error is not null)
        {
            ApplyCalculation(vm, calc);
            vm.IsActive = true;
            ModelState.AddModelError(string.Empty, error + " Kayıt değiştirilmedi.");
            await PopulateSelectListsAsync(vm);
            return View(vm);
        }

        var oldAudit = BuildAuditValue(entity);
        _context.AppOverheadDistributionLines.RemoveRange(entity.Lines);
        entity.Lines.Clear();
        ApplyViewModel(entity, vm, calc);
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "OverheadDistribution",
            "Updated",
            $"Yönetim gideri dağıtımı yeniden hesaplandı. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = $"Dağıtım yeniden hesaplandı: {calc.Lines.Count} üretim satırı.";
        return RedirectToAction(nameof(Edit), new { id });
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

        var entity = await _context.AppOverheadDistributions.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = false;
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "OverheadDistribution",
            "Deleted",
            $"Yönetim gideri dağıtımı silindi (mamül maliyetlerinden çıkarıldı). RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Dağıtım silindi; gider payları mamül maliyetlerinden çıkarıldı.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var entity = await _context.AppOverheadDistributions.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RecId == id);
        if (entity is null)
        {
            return NotFound();
        }

        var conflict = await FindConflictAsync(entity.RecId, entity.WorkPlaceId, entity.StartDate, entity.EndDate,
            ProductionReportCalculator.ParseCodes(entity.AccountCodes));
        if (conflict is not null)
        {
            TempData["ErrorMessage"] = $"Bu şube ve tarih aralığında aynı gider hesaplarını dağıtan aktif bir kayıt var ({conflict}); kayıt geri yüklenemedi.";
            return RedirectToAction(nameof(Index), new { showDeleted = true });
        }

        var oldAudit = BuildAuditValue(entity);
        entity.IsActive = true;
        await _context.SaveChangesAsync();

        await _appLogService.WriteInfoAsync(
            "OverheadDistribution",
            "Restored",
            $"Yönetim gideri dağıtımı geri yüklendi. RecId={entity.RecId}",
            oldValue: oldAudit,
            newValue: BuildAuditValue(entity));

        TempData["SuccessMessage"] = "Dağıtım geri yüklendi. Giderler veya üretimler değiştiyse \"Yeniden Hesapla\" ile güncelleyin.";
        return RedirectToAction(nameof(Index), new { showDeleted = true });
    }

    private sealed record Calculation(
        List<AppOverheadDistributionExpenseViewModel> Expenses,
        List<AppOverheadDistributionLineViewModel> Lines,
        decimal TotalExpense,
        decimal TotalWeight,
        decimal UnitExpense);

    private async Task<Calculation> CalculateAsync(int workPlaceId, DateTime start, DateTime end, string accountCodes)
    {
        var endExclusive = end.AddDays(1);
        var codes = ProductionReportCalculator.ParseCodes(accountCodes);

        /* Gider: kapsamdaki hesapların, bu şubeye ait aralıktaki borç toplamı (eski view: Sum(FisBorc)). */
        var accounts = (await _context.AppAccountPlans.AsNoTracking()
                .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
                .ToListAsync())
            .Where(x => codes.Any(c => AccountMovementService.IsInScope(c, x.AccountCode)))
            .ToDictionary(x => x.RecId);

        var expenses = new List<AppOverheadDistributionExpenseViewModel>();
        if (accounts.Count > 0)
        {
            var movements = await _accountMovementService.BuildMovementsAsync(accounts.Keys.ToList());
            expenses = movements
                .Where(x => x.WorkPlaceId == workPlaceId && x.Date >= start && x.Date < endExclusive)
                .GroupBy(x => x.AccountId)
                .Select(g => new AppOverheadDistributionExpenseViewModel
                {
                    AccountCode = accounts[g.Key].AccountCode,
                    AccountName = accounts[g.Key].AccountName,
                    Amount = g.Sum(x => x.DebitAmount)
                })
                .Where(x => x.Amount != 0)
                .OrderBy(x => x.AccountCode, StringComparer.Ordinal)
                .ToList();
        }

        var totalExpense = Math.Round(expenses.Sum(x => x.Amount), 2, MidpointRounding.AwayFromZero);

        /* Anahtar: şubenin aralıktaki üretim satırlarının KG'si. */
        var productionLines = await _context.AppProductionVoucherLines.AsNoTracking()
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
                RawMaterialName = x.RawMaterialStock != null ? x.RawMaterialStock.StockCode + " - " + x.RawMaterialStock.StockName : string.Empty,
                RawMaterialWeight = x.RawMaterialStock != null ? x.RawMaterialStock.ProductionWeight : null,
                x.ProductStockId,
                ProductName = x.ProductStock != null ? x.ProductStock.StockCode + " - " + x.ProductStock.StockName : string.Empty,
                x.RawMaterialQuantity
            })
            .ToListAsync();

        var lines = productionLines
            .Select(x =>
            {
                var unitWeight = x.RawMaterialWeight is { } w && w != 0m ? w : 1m;
                return new AppOverheadDistributionLineViewModel
                {
                    ProductionVoucherId = x.VoucherId,
                    VoucherNo = x.VoucherNo,
                    ProductionDate = x.ProductionDate,
                    RawMaterialStockId = x.RawMaterialStockId,
                    RawMaterialName = x.RawMaterialName,
                    ProductStockId = x.ProductStockId,
                    ProductName = x.ProductName,
                    RawMaterialQuantity = x.RawMaterialQuantity,
                    UnitWeight = unitWeight,
                    TotalWeight = Math.Round(x.RawMaterialQuantity * unitWeight, 10, MidpointRounding.AwayFromZero)
                };
            })
            .Where(x => x.TotalWeight > 0)
            .ToList();

        var totalWeight = lines.Sum(x => x.TotalWeight);
        var unitExpense = totalWeight > 0
            ? Math.Round(totalExpense / totalWeight, 10, MidpointRounding.AwayFromZero)
            : 0m;

        if (totalWeight > 0 && totalExpense != 0)
        {
            foreach (var line in lines)
            {
                line.Amount = Math.Round(totalExpense * line.TotalWeight / totalWeight, 2, MidpointRounding.AwayFromZero);
            }

            var diff = totalExpense - lines.Sum(x => x.Amount);
            if (diff != 0)
            {
                lines.OrderByDescending(x => x.TotalWeight).First().Amount += diff;
            }
        }

        return new Calculation(expenses, lines, totalExpense, totalWeight, unitExpense);
    }

    private static string? CalculationError(Calculation calc)
    {
        if (calc.TotalExpense == 0)
        {
            return "Bu şubede, seçilen tarih aralığında verilen gider hesaplarına borç kaydı bulunamadı.";
        }

        if (calc.Lines.Count == 0)
        {
            return "Bu şubede, seçilen tarih aralığında gideri dağıtacak üretim fişi satırı bulunamadı.";
        }

        return null;
    }

    private static void ApplyCalculation(AppOverheadDistributionEditViewModel vm, Calculation calc)
    {
        vm.Expenses = calc.Expenses;
        vm.Lines = calc.Lines;
        vm.TotalExpense = calc.TotalExpense;
        vm.TotalWeight = calc.TotalWeight;
        vm.UnitExpense = calc.UnitExpense;
    }

    /// <summary>Hesaplanan alanlar formdan gelmez; doğrulama hatası üretmemeleri için temizlenir.</summary>
    private void ClearCalculatedState()
    {
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Lines", StringComparison.Ordinal)
                     || k.StartsWith("Expenses", StringComparison.Ordinal)).ToList())
        {
            ModelState.Remove(key);
        }
    }

    /// <summary>
    /// Aynı şubede, tarih aralığı kesişen ve gider hesap kodları çakışan (biri diğerinin
    /// öneki) aktif dağıtım varsa açıklamasını döner. Aynı gider iki kez dağıtılmasın diye.
    /// </summary>
    private async Task<string?> FindConflictAsync(int recId, int workPlaceId, DateTime start, DateTime end, List<string> codes)
    {
        var others = await _context.AppOverheadDistributions.AsNoTracking()
            .Where(x => x.RecId != recId
                && x.IsActive != false
                && x.WorkPlaceId == workPlaceId
                && x.StartDate <= end && x.EndDate >= start)
            .Select(x => new { x.RecId, x.StartDate, x.EndDate, x.AccountCodes })
            .ToListAsync();

        var conflict = others.FirstOrDefault(o => ProductionReportCalculator.ParseCodes(o.AccountCodes)
            .Any(oc => codes.Any(c => AccountMovementService.IsInScope(c, oc) || AccountMovementService.IsInScope(oc, c))));

        return conflict is null
            ? null
            : $"YGD-{conflict.RecId}, {conflict.StartDate:dd.MM.yyyy} - {conflict.EndDate:dd.MM.yyyy}, {conflict.AccountCodes}";
    }

    private async Task ValidateDistributionAsync(AppOverheadDistributionEditViewModel vm)
    {
        vm.StartDate = vm.StartDate.Date;
        vm.EndDate = vm.EndDate.Date;
        var codes = ProductionReportCalculator.ParseCodes(vm.AccountCodes);
        vm.AccountCodes = string.Join(",", codes);
        vm.Description = string.IsNullOrWhiteSpace(vm.Description) ? null : vm.Description.Trim();

        if (!vm.WorkPlaceId.HasValue ||
            !await _context.AppWorkPlaces.AnyAsync(x => x.RecId == vm.WorkPlaceId.Value))
        {
            ModelState.AddModelError(nameof(vm.WorkPlaceId), "Geçerli bir şube seçilmelidir.");
            return;
        }

        if (vm.EndDate < vm.StartDate)
        {
            ModelState.AddModelError(nameof(vm.EndDate), "Bitiş tarihi başlangıç tarihinden önce olamaz.");
            return;
        }

        if (codes.Count == 0)
        {
            ModelState.AddModelError(nameof(vm.AccountCodes), "En az bir gider hesap kodu girilmelidir (ör. 730).");
            return;
        }

        var conflict = await FindConflictAsync(vm.RecId, vm.WorkPlaceId.Value, vm.StartDate, vm.EndDate, codes);
        if (conflict is not null)
        {
            ModelState.AddModelError(string.Empty,
                $"Bu şube ve tarih aralığında aynı gider hesaplarını dağıtan aktif bir kayıt var ({conflict}). " +
                "Aynı gider iki kez dağıtılamaz; mevcut kaydı açıp yeniden hesaplayın ya da tarih aralığını değiştirin.");
        }
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }

    private async Task PopulateSelectListsAsync(AppOverheadDistributionEditViewModel vm)
    {
        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false || x.RecId == vm.WorkPlaceId)
            .OrderBy(x => x.WorkPlaceCode)
            .Select(x => new { x.RecId, x.WorkPlaceCode, x.WorkPlaceName })
            .ToListAsync();

        vm.WorkPlaceOptions = workPlaces
            .Select(x => new SelectListItem($"{x.WorkPlaceCode} - {x.WorkPlaceName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
    }

    private static AppOverheadDistributionEditViewModel MapToViewModel(AppOverheadDistribution entity)
    {
        return new AppOverheadDistributionEditViewModel
        {
            RecId = entity.RecId,
            WorkPlaceId = entity.WorkPlaceId,
            StartDate = entity.StartDate,
            EndDate = entity.EndDate,
            AccountCodes = entity.AccountCodes,
            Description = entity.Description,
            ProcessDate = entity.ProcessDate,
            IsActive = entity.IsActive != false,
            TotalExpense = entity.TotalExpense,
            TotalWeight = entity.TotalWeight,
            UnitExpense = entity.UnitExpense,
            Lines = entity.Lines
                .OrderBy(x => x.LineNo)
                .Select(x => new AppOverheadDistributionLineViewModel
                {
                    ProductionVoucherId = x.ProductionVoucherId,
                    VoucherNo = x.ProductionVoucher?.VoucherNo ?? $"#{x.ProductionVoucherId}",
                    ProductionDate = x.ProductionDate,
                    RawMaterialStockId = x.RawMaterialStockId,
                    RawMaterialName = x.RawMaterialStock != null ? $"{x.RawMaterialStock.StockCode} - {x.RawMaterialStock.StockName}" : string.Empty,
                    ProductStockId = x.ProductStockId,
                    ProductName = x.ProductStock != null ? $"{x.ProductStock.StockCode} - {x.ProductStock.StockName}" : string.Empty,
                    RawMaterialQuantity = x.RawMaterialQuantity,
                    UnitWeight = x.UnitWeight,
                    TotalWeight = x.TotalWeight,
                    Amount = x.Amount
                })
                .ToList()
        };
    }

    private static void ApplyViewModel(AppOverheadDistribution entity, AppOverheadDistributionEditViewModel vm, Calculation calc)
    {
        entity.WorkPlaceId = vm.WorkPlaceId!.Value;
        entity.StartDate = vm.StartDate.Date;
        entity.EndDate = vm.EndDate.Date;
        entity.AccountCodes = vm.AccountCodes;
        entity.Description = vm.Description;
        entity.TotalExpense = calc.TotalExpense;
        entity.TotalWeight = calc.TotalWeight;
        entity.UnitExpense = calc.UnitExpense;
        entity.ProcessDate = DateTime.Now;

        var now = DateTime.UtcNow;
        var lineNo = 1;
        foreach (var line in calc.Lines)
        {
            entity.Lines.Add(new AppOverheadDistributionLine
            {
                LineNo = lineNo++,
                ProductionVoucherId = line.ProductionVoucherId,
                ProductionDate = line.ProductionDate.Date,
                RawMaterialStockId = line.RawMaterialStockId,
                ProductStockId = line.ProductStockId,
                RawMaterialQuantity = line.RawMaterialQuantity,
                UnitWeight = line.UnitWeight,
                TotalWeight = line.TotalWeight,
                Amount = line.Amount,
                CreatedDate = now
            });
        }
    }

    private static string BuildAuditValue(AppOverheadDistribution entity)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"SubeId={entity.WorkPlaceId}, Aralik={entity.StartDate:yyyy-MM-dd}/{entity.EndDate:yyyy-MM-dd}");
        sb.Append(CultureInfo.InvariantCulture, $", Hesaplar={entity.AccountCodes}, Gider={entity.TotalExpense:0.##}, KG={entity.TotalWeight:0.####}");
        sb.Append(CultureInfo.InvariantCulture, $", IsActive={entity.IsActive == true}, Satir={entity.Lines.Count}");
        return sb.ToString();
    }
}
