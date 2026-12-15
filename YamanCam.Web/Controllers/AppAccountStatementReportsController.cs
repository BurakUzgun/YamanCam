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
/// Raporlar > Cari Raporlar > Cari Extre. Hesap Planı'ndaki Extre ekranıyla aynı
/// hesaplamayı (IAccountMovementService) ve aynı ekstre gövdesini (_AccountStatementBody)
/// kullanır.
///
/// Filtreler (eski uygulamadaki Cari Ekstre Raporları ekranı):
///   - Başlangıç / Bitiş Tarihi (varsayılan: yıl başı - bugün)
///   - Şube Adı: yalnızca o şubenin hareketleri (devir dahil)
///   - Cari Adı: tek hesap. Seçilirse Cari Başlangıç / Bitiş dikkate alınmaz.
///   - Cari Başlangıç / Cari Bitiş: hesap kodu aralığındaki detay (alt) hesapların her
///     biri için ayrı ekstre. Aralıkta hareketi ve devri olmayan hesaplar listelenmez.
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
    public async Task<IActionResult> Index(
        int? accountId,
        int? accountStartId,
        int? accountEndId,
        int? workPlaceId,
        DateTime? startDate,
        DateTime? endDate,
        string? reportType,
        bool run = false)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var vm = await BuildReportAsync(accountId, accountStartId, accountEndId, workPlaceId, startDate, endDate, run);
        vm.ReportType = NormalizeType(reportType);
        await FillOptionsAsync(vm);

        ViewData["Kusurat"] = await _appSettingService.GetKusuratMapAsync();
        return View(vm);
    }

    /// <summary>Raporun Excel'de açılabilen CSV çıktısı (UTF-8 BOM, ';' ayraçlı, Türkçe sayı biçimi).</summary>
    [HttpGet]
    public async Task<IActionResult> Export(
        int? accountId,
        int? accountStartId,
        int? accountEndId,
        int? workPlaceId,
        DateTime? startDate,
        DateTime? endDate,
        string? reportType)
    {
        var denied = await EnsureAdmin();
        if (denied is not null)
        {
            return denied;
        }

        var vm = await BuildReportAsync(accountId, accountStartId, accountEndId, workPlaceId, startDate, endDate, run: true);
        vm.ReportType = NormalizeType(reportType);
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        /* Küsuratlar ekrandaki gibi Ayarlar > Küsürat parametrelerinden okunur. */
        var kusurat = await _appSettingService.GetKusuratMapAsync();
        var amountDec = NumberFormatHelper.Get(kusurat, "Cari Extre Tutar", 2);
        var fxDec = NumberFormatHelper.Get(kusurat, "Cari Extre Döviz Tutar", 2);
        var rateDec = NumberFormatHelper.Get(kusurat, "Cari Extre Kur", 4);
        string Fmt(decimal value, int decimals) => value.ToString(decimals > 0 ? "0." + new string('0', decimals) : "0", tr);
        string Num(decimal value) => Fmt(value, amountDec);
        string Fx(decimal value) => Fmt(value, fxDec);
        static string Cell(string? value)
        {
            var text = value ?? string.Empty;
            return text.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0
                ? "\"" + text.Replace("\"", "\"\"") + "\""
                : text;
        }

        var sb = new StringBuilder();
        sb.AppendLine("Cari Extre");
        sb.AppendLine(string.Join(';',
            "Tarih Aralığı",
            Cell($"{vm.StartDate:dd.MM.yyyy} - {vm.EndDate:dd.MM.yyyy}"),
            "Şube",
            Cell(vm.WorkPlaceName ?? "Tümü")));
        sb.AppendLine();

        if (vm.IsSummary)
        {
            sb.AppendLine(string.Join(';', "Şube", "Cari Kodu", "Cari Adı", "Döviz", "Borç", "Alacak", "Bakiye", "Döviz Borç", "Döviz Alacak", "Döviz Bakiye"));
            var summaryRows = vm.BuildSummaryRows();
            foreach (var branch in summaryRows.GroupBy(x => x.WorkPlaceName))
            {
                foreach (var r in branch)
                {
                    sb.AppendLine(string.Join(';', Cell(r.WorkPlaceName), Cell(r.AccountCode), Cell(r.AccountName), r.CurrencyCode,
                        Num(r.Debit), Num(r.Credit), Num(r.Balance),
                        r.IsTry ? "" : Fx(r.CurrencyDebit), r.IsTry ? "" : Fx(r.CurrencyCredit), r.IsTry ? "" : Fx(r.CurrencyBalance)));
                }

                sb.AppendLine(string.Join(';', Cell($"{branch.Key} ŞUBESİ TOPLAMI"), "", "", "",
                    Num(branch.Sum(x => x.Debit)), Num(branch.Sum(x => x.Credit)), Num(branch.Sum(x => x.Balance))));
            }

            sb.AppendLine(string.Join(';', "GENEL TOPLAM", "", "", "",
                Num(summaryRows.Sum(x => x.Debit)), Num(summaryRows.Sum(x => x.Credit)), Num(summaryRows.Sum(x => x.Balance))));

            var summaryBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(summaryBytes, "text/csv; charset=utf-8", $"CariExtreOzet_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }

        sb.AppendLine(string.Join(';',
            "Cari Kodu", "Cari Adı", "Tarih", "Belge No", "Belge Tipi", "Hesap", "Şirket", "Şube", "Açıklama",
            "Borç", "Alacak", "Bakiye", "Döviz", "Kur", "Döviz Borç", "Döviz Alacak", "Döviz Bakiye"));

        foreach (var s in vm.Statements)
        {
            var head = $"{Cell(s.AccountCode)};{Cell(s.AccountName)}";
            if (s.StartDate.HasValue)
            {
                sb.AppendLine(string.Join(';',
                    head, s.StartDate.Value.ToString("dd.MM.yyyy"), "", "Devir", "", "", "", "Dönem başı bakiye",
                    "", "", Num(s.OpeningBalance), s.HasCurrencyBalance ? s.AccountCurrencyCode : "", "", "", "",
                    s.HasCurrencyBalance ? Fx(s.OpeningCurrencyBalance) : ""));
            }

            foreach (var i in s.Items)
            {
                var isTry = AccountMovementService.IsTry(i.CurrencyCode);
                sb.AppendLine(string.Join(';',
                    head,
                    i.VoucherDate.ToString("dd.MM.yyyy"),
                    Cell(i.VoucherNo),
                    Cell(i.VoucherTypeLabel),
                    Cell($"{i.AccountCode} - {i.AccountName}"),
                    Cell(i.CompanyName),
                    Cell(i.WorkPlaceName),
                    Cell(i.Description),
                    Num(i.DebitAmount),
                    Num(i.CreditAmount),
                    Num(i.RunningBalance),
                    i.CurrencyCode,
                    isTry ? "" : Fmt(i.ExchangeRate, rateDec),
                    isTry ? "" : Fx(i.CurrencyDebitAmount),
                    isTry ? "" : Fx(i.CurrencyCreditAmount),
                    i.RunningCurrencyBalance.HasValue ? Fx(i.RunningCurrencyBalance.Value) : ""));
            }

            sb.AppendLine(string.Join(';',
                head, "", "", "Toplam", "", "", "", "",
                Num(s.TotalDebit), Num(s.TotalCredit), Num(s.ClosingBalance),
                s.HasCurrencyBalance ? s.AccountCurrencyCode : "", "",
                s.HasCurrencyBalance ? Fx(s.TotalCurrencyDebit) : "",
                s.HasCurrencyBalance ? Fx(s.TotalCurrencyCredit) : "",
                s.HasCurrencyBalance ? Fx(s.ClosingCurrencyBalance) : ""));
        }

        if (vm.Statements.Count > 1)
        {
            sb.AppendLine(string.Join(';',
                "", "GENEL TOPLAM", "", "", "", "", "", "", $"Devir: {Num(vm.TotalOpening)}",
                Num(vm.TotalDebit), Num(vm.TotalCredit), Num(vm.TotalClosing)));
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        var fileName = $"CariExtre_{DateTime.Now:yyyyMMdd_HHmm}.csv";
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    private async Task<AppAccountStatementReportViewModel> BuildReportAsync(
        int? accountId,
        int? accountStartId,
        int? accountEndId,
        int? workPlaceId,
        DateTime? startDate,
        DateTime? endDate,
        bool run)
    {
        var today = DateTime.Today;
        var vm = new AppAccountStatementReportViewModel
        {
            StartDate = (startDate ?? new DateTime(today.Year, 1, 1)).Date,
            EndDate = (endDate ?? today).Date,
            WorkPlaceId = workPlaceId,
            AccountId = accountId,
            AccountStartId = accountId.HasValue ? null : accountStartId,
            AccountEndId = accountId.HasValue ? null : accountEndId,
            // Mizan / Üretim Maliyet ekranlarından accountId ile gelinince rapor doğrudan açılır.
            HasRun = run || accountId.HasValue
        };

        if (workPlaceId.HasValue)
        {
            vm.WorkPlaceName = await _context.AppWorkPlaces.AsNoTracking()
                .Where(x => x.RecId == workPlaceId.Value)
                .Select(x => x.WorkPlaceName)
                .FirstOrDefaultAsync();
        }

        if (!vm.HasRun)
        {
            return vm;
        }

        if (vm.AccountId.HasValue)
        {
            vm.Statements = await _accountMovementService.BuildStatementsAsync(
                new[] { vm.AccountId.Value }, vm.StartDate, vm.EndDate, workPlaceId);
            return vm;
        }

        var accountIds = await ResolveRangeAsync(vm.AccountStartId, vm.AccountEndId);
        var statements = await _accountMovementService.BuildStatementsAsync(accountIds, vm.StartDate, vm.EndDate, workPlaceId);
        vm.Statements = statements
            .Where(x => x.Items.Count > 0 || x.OpeningBalance != 0 || x.OpeningCurrencyBalance != 0)
            .ToList();
        return vm;
    }

    private static string NormalizeType(string? reportType) =>
        AppAccountStatementReportTypes.All.Contains(reportType) ? reportType! : AppAccountStatementReportTypes.Detail;

    /// <summary>
    /// Cari Başlangıç - Cari Bitiş aralığındaki detay (altı olmayan) hesaplar, koda göre sıralı.
    /// Bitiş bir üst hesapsa altındaki hesaplar da aralığa dahildir ("320" -> "320.01.005").
    /// İki uç da boşsa tüm detay hesaplar alınır.
    /// </summary>
    private async Task<List<int>> ResolveRangeAsync(int? startId, int? endId)
    {
        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .Select(x => new { x.RecId, x.AccountCode })
            .ToListAsync();
        accounts = accounts.OrderBy(x => x.AccountCode, StringComparer.Ordinal).ToList();

        var startCode = startId.HasValue ? accounts.FirstOrDefault(x => x.RecId == startId.Value)?.AccountCode : null;
        var endCode = endId.HasValue ? accounts.FirstOrDefault(x => x.RecId == endId.Value)?.AccountCode : null;
        if (startCode is not null && endCode is not null && string.CompareOrdinal(startCode, endCode) > 0)
        {
            (startCode, endCode) = (endCode, startCode);
        }

        var result = new List<int>();
        for (var i = 0; i < accounts.Count; i++)
        {
            var code = accounts[i].AccountCode;
            var isLeaf = i == accounts.Count - 1 || !accounts[i + 1].AccountCode.StartsWith(code, StringComparison.Ordinal);
            if (!isLeaf)
            {
                continue;
            }

            if (startCode is not null && string.CompareOrdinal(code, startCode) < 0)
            {
                continue;
            }

            if (endCode is not null && string.CompareOrdinal(code, endCode) > 0 && !code.StartsWith(endCode, StringComparison.Ordinal))
            {
                continue;
            }

            result.Add(accounts[i].RecId);
        }

        return result;
    }

    private async Task FillOptionsAsync(AppAccountStatementReportViewModel vm)
    {
        var accounts = await _context.AppAccountPlans.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.AccountCode)
            .Select(x => new { x.RecId, x.AccountCode, x.AccountName })
            .ToListAsync();

        vm.AccountOptions = accounts
            .Select(x => new SelectListItem($"{x.AccountCode} - {x.AccountName}", x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var workPlaces = await _context.AppWorkPlaces.AsNoTracking()
            .Where(x => x.IsActive != false)
            .OrderBy(x => x.WorkPlaceName)
            .Select(x => new { x.RecId, x.WorkPlaceName, x.WorkPlaceCode })
            .ToListAsync();

        vm.WorkPlaceOptions = workPlaces
            .Select(x => new SelectListItem(x.WorkPlaceName ?? x.WorkPlaceCode ?? x.RecId.ToString(CultureInfo.InvariantCulture), x.RecId.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task<IActionResult?> EnsureAdmin()
    {
        var action = AppScreenRights.ResolveAction(ControllerContext.ActionDescriptor.ActionName);
        var allowed = await _userRightService.HasScreenAccessAsync(User, ControllerContext.ActionDescriptor.ControllerName, action);
        return allowed ? null : RedirectToAction("Index", "Home");
    }
}
