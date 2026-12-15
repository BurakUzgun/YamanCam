using YamanCam.Web.Data;
using YamanCam.Web.Models;
using YamanCam.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace YamanCam.Web.Controllers;

/// <summary>
/// Liste raporları (eski Fatura / Muhasebe Fişleri raporları). Şube gruplu ve ara toplamlı.
///   Alış / Satış Faturaları  : Tarih, Şube, Ünvan, Hesap Kodu, Fatura No, Matrah, Net KDV,
///                              Genel Tutar (TL). Eskisi gibi iadeler hariç (iadelerin ayrı ekranı var).
///   Gümrük Nakliye Faturaları: aynı kolonlar. Eski sorgudaki parantez hatası yüzünden
///                              iptal edilmiş kayıtlar da geliyordu; burada yalnızca aktifler.
///   Mahsup / Tahsilat / Tediye: fiş satırları; Fiş No, Tarih, Şube, Hesap, Borç, Alacak (TL).
/// Tarih olarak Fatura Tarihi / Fiş Tarihi kullanılır (cari tarafla aynı).
/// </summary>
public class AppListReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserRightService _userRightService;
    private readonly IAppSettingService _appSettingService;

    public AppListReportsController(
        ApplicationDbContext context,
        IUserRightService userRightService,
        IAppSettingService appSettingService)
    {
        _context = context;
        _userRightService = userRightService;
        _appSettingService = appSettingService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? kind, DateTime? startDate, DateTime? endDate, int? workPlaceId)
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

        var vm = new AppListReportViewModel
        {
            Kind = AppListReportKinds.All.Any(x => x.Kind == kind) ? kind! : AppListReportKinds.Purchase,
            StartDate = start,
            EndDate = end,
            WorkPlaceId = workPlaceId,
            WorkPlaceOptions = await AppProductionYieldReportsController.WorkPlaceOptionsAsync(_context)
        };

        vm.WorkPlaceName = workPlaceId.HasValue
            ? await _context.AppWorkPlaces.AsNoTracking().Where(x => x.RecId == workPlaceId.Value).Select(x => x.WorkPlaceName).FirstOrDefaultAsync()
            : null;

        var endExclusive = end.AddDays(1);
        vm.Rows = vm.Kind switch
        {
            AppListReportKinds.Purchase => await _context.AppPurchaseInvoices.AsNoTracking()
                .Where(x => x.IsActive != false && !x.IsReturn
                    && x.InvoiceDate >= start && x.InvoiceDate < endExclusive
                    && (!workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value))
                .Select(x => new AppListReportRowViewModel
                {
                    Date = x.InvoiceDate,
                    WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : "-",
                    DocumentNo = x.InvoiceNo,
                    AccountCode = x.Account != null ? x.Account.AccountCode : string.Empty,
                    AccountName = x.Account != null ? x.Account.AccountName : string.Empty,
                    Description = x.Description,
                    NetAmount = x.NetAmountTRY,
                    VatAmount = x.NetVatAmountTRY,
                    TotalAmount = x.TotalAmountTRY
                })
                .ToListAsync(),

            AppListReportKinds.Sales => await _context.AppSalesInvoices.AsNoTracking()
                .Where(x => x.IsActive != false && !x.IsReturn
                    && x.InvoiceDate >= start && x.InvoiceDate < endExclusive
                    && (!workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value))
                .Select(x => new AppListReportRowViewModel
                {
                    Date = x.InvoiceDate,
                    WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : "-",
                    DocumentNo = x.InvoiceNo,
                    AccountCode = x.Account != null ? x.Account.AccountCode : string.Empty,
                    AccountName = x.Account != null ? x.Account.AccountName : string.Empty,
                    Description = x.Description,
                    NetAmount = x.NetAmountTRY,
                    VatAmount = x.NetVatAmountTRY,
                    TotalAmount = x.TotalAmountTRY
                })
                .ToListAsync(),

            AppListReportKinds.Freight => await _context.AppCustomsFreightInvoices.AsNoTracking()
                .Where(x => x.IsActive != false
                    && x.InvoiceDate >= start && x.InvoiceDate < endExclusive
                    && (!workPlaceId.HasValue || x.WorkPlaceId == workPlaceId.Value))
                .Select(x => new AppListReportRowViewModel
                {
                    Date = x.InvoiceDate,
                    WorkPlaceName = x.WorkPlace != null ? x.WorkPlace.WorkPlaceName : "-",
                    DocumentNo = x.InvoiceNo,
                    AccountCode = x.Account != null ? x.Account.AccountCode : string.Empty,
                    AccountName = x.Account != null ? x.Account.AccountName : string.Empty,
                    Description = x.InvoiceKind,
                    NetAmount = x.NetAmount,
                    VatAmount = x.NetVatAmount,
                    TotalAmount = x.TotalAmount
                })
                .ToListAsync(),

            _ => await LoadVoucherLinesAsync(VoucherTypeOf(vm.Kind), start, endExclusive, workPlaceId)
        };

        vm.Rows = vm.Rows
            .OrderBy(x => x.WorkPlaceName, StringComparer.CurrentCulture)
            .ThenBy(x => x.Date)
            .ThenBy(x => x.DocumentNo, StringComparer.Ordinal)
            .ToList();

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    private static string VoucherTypeOf(string kind) => kind switch
    {
        AppListReportKinds.Receipt => AppJournalVoucherTypes.Tahsilat,
        AppListReportKinds.Payment => AppJournalVoucherTypes.Tediye,
        _ => AppJournalVoucherTypes.Mahsup
    };

    private Task<List<AppListReportRowViewModel>> LoadVoucherLinesAsync(string voucherType, DateTime start, DateTime endExclusive, int? workPlaceId) =>
        _context.AppJournalVoucherLines.AsNoTracking()
            .Where(x => x.Voucher != null && x.Voucher.IsActive != false
                && x.Voucher.VoucherType == voucherType
                && x.Voucher.VoucherDate >= start && x.Voucher.VoucherDate < endExclusive
                && (!workPlaceId.HasValue || x.Voucher.WorkPlaceId == workPlaceId.Value))
            .OrderBy(x => x.LineNo)
            .Select(x => new AppListReportRowViewModel
            {
                Date = x.Voucher!.VoucherDate,
                WorkPlaceName = x.Voucher.WorkPlace != null ? x.Voucher.WorkPlace.WorkPlaceName : "-",
                DocumentNo = x.Voucher.VoucherNo,
                AccountCode = x.Account != null ? x.Account.AccountCode : string.Empty,
                AccountName = x.Account != null ? x.Account.AccountName : string.Empty,
                Description = x.Description ?? x.Voucher.Description,
                Debit = x.DebitAmount,
                Credit = x.CreditAmount
            })
            .ToListAsync();

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
