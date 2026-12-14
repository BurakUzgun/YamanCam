using System.Globalization;
using YamanCam.Web.Models;

namespace YamanCam.Web.Services;

/// <summary>
/// Üretim randıman ve maliyet raporlarının saf hesaplamaları (veritabanından bağımsız).
/// </summary>
public static class ProductionReportCalculator
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static (DateTime Start, string Label) PeriodOf(DateTime date, string period, DateTime reportStart, DateTime reportEnd)
    {
        switch (period)
        {
            case AppProductionReportPeriods.Month:
                var month = new DateTime(date.Year, date.Month, 1);
                return (month, month.ToString("MMMM yyyy", Tr));
            case AppProductionReportPeriods.Quarter:
                var quarterNo = (date.Month - 1) / 3 + 1;
                return (new DateTime(date.Year, (quarterNo - 1) * 3 + 1, 1), $"{date.Year} - {quarterNo}. 3 Aylık Dönem");
            default:
                return (reportStart, $"{reportStart:dd.MM.yyyy} - {reportEnd:dd.MM.yyyy}");
        }
    }

    /// <summary>
    /// Satırları döneme ve hammadde → mamul çiftine göre toplar.
    /// </summary>
    public static List<AppProductionYieldPeriodViewModel> BuildYield(
        IEnumerable<AppProductionReportLine> lines,
        string period,
        DateTime reportStart,
        DateTime reportEnd,
        Func<int, string> stockName,
        Func<int, string?> unitCode)
    {
        return lines
            .GroupBy(x => PeriodOf(x.ProductionDate, period, reportStart, reportEnd))
            .OrderBy(g => g.Key.Start)
            .Select(g =>
            {
                var rows = g
                    .GroupBy(x => (x.RawMaterialStockId, x.ProductStockId))
                    .Select(p => new AppProductionYieldRowViewModel
                    {
                        RawMaterialName = stockName(p.Key.RawMaterialStockId),
                        ProductName = stockName(p.Key.ProductStockId),
                        UnitCode = unitCode(p.Key.ProductStockId),
                        VoucherLineCount = p.Count(),
                        RawMaterialQuantity = p.Sum(x => x.RawMaterialQuantity),
                        ProductQuantity = p.Sum(x => x.ProductQuantity),
                        ExpectedWasteQuantity = p.Sum(x => x.RawMaterialQuantity * x.WasteRate / 100m)
                    })
                    .OrderBy(x => x.RawMaterialName)
                    .ThenBy(x => x.ProductName)
                    .ToList();

                return new AppProductionYieldPeriodViewModel
                {
                    Label = g.Key.Label,
                    PeriodStart = g.Key.Start,
                    Rows = rows,
                    Total = Sum(rows)
                };
            })
            .ToList();
    }

    public static AppProductionYieldRowViewModel Sum(IEnumerable<AppProductionYieldRowViewModel> rows)
    {
        var list = rows.ToList();
        return new AppProductionYieldRowViewModel
        {
            VoucherLineCount = list.Sum(x => x.VoucherLineCount),
            RawMaterialQuantity = list.Sum(x => x.RawMaterialQuantity),
            ProductQuantity = list.Sum(x => x.ProductQuantity),
            ExpectedWasteQuantity = list.Sum(x => x.ExpectedWasteQuantity)
        };
    }

    /// <summary>
    /// Mamul bazında hammadde maliyetini toplar ve toplam gideri dağıtım anahtarına göre
    /// paylaştırır. Kuruş farkı son (en büyük paylı) mamule eklenir, böylece dağıtılan
    /// toplam gidere eşit olur.
    /// </summary>
    public static List<AppProductionCostRowViewModel> BuildCost(
        IEnumerable<AppProductionReportLine> lines,
        decimal totalExpense,
        string distributionKey)
    {
        var rows = lines
            .GroupBy(x => x.ProductStockId)
            .Select(g => new AppProductionCostRowViewModel
            {
                ProductStockId = g.Key,
                RawMaterialQuantity = g.Sum(x => x.RawMaterialQuantity),
                RawMaterialCost = g.Sum(x => x.RawMaterialNetAmount),
                ProducedQuantity = g.Sum(x => x.ProductQuantity)
            })
            .ToList();

        decimal KeyOf(AppProductionCostRowViewModel row) =>
            distributionKey == AppProductionCostKeys.ProducedQuantity ? row.ProducedQuantity : row.RawMaterialCost;

        var keyTotal = rows.Sum(KeyOf);
        if (keyTotal == 0)
        {
            return rows;
        }

        foreach (var row in rows)
        {
            row.SharePercent = KeyOf(row) / keyTotal * 100m;
            row.DistributedExpense = Math.Round(totalExpense * KeyOf(row) / keyTotal, 2, MidpointRounding.AwayFromZero);
        }

        var diff = totalExpense - rows.Sum(x => x.DistributedExpense);
        if (diff != 0)
        {
            rows.OrderByDescending(KeyOf).First().DistributedExpense += diff;
        }

        return rows;
    }

    public static List<string> ParseCodes(string? codes) =>
        (codes ?? string.Empty)
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();
}
