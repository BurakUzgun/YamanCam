using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

public class AppPeriodTransferViewModel
{
    /// <summary>Şu an bağlı olunan (kaynak) veritabanı.</summary>
    public string SourceDatabase { get; set; } = string.Empty;

    [Display(Name = "Hedef Veritabanı")]
    [Required(ErrorMessage = "Hedef veritabanı adı zorunludur.")]
    [StringLength(100)]
    [RegularExpression("^[A-Za-z0-9_]+$", ErrorMessage = "Veritabanı adı yalnızca harf, rakam ve alt çizgi içerebilir.")]
    public string TargetDatabase { get; set; } = string.Empty;

    /// <summary>Devir fişlerinin tarihi (yeni dönemin ilk günü). Bu tarihten önceki hareketler devredilir.</summary>
    [Display(Name = "Devir Tarihi")]
    [Required(ErrorMessage = "Devir tarihi zorunludur.")]
    public DateTime TransferDate { get; set; }

    /// <summary>Devir mahsup fişlerindeki borç/alacak farkının yazılacağı hesap.</summary>
    [Display(Name = "Devir Fark Hesabı")]
    public int? BalanceAccountId { get; set; }

    /// <summary>Devredilmeyecek hesap kodu önekleri (gelir tablosu hesapları), virgülle ayrılmış.</summary>
    [Display(Name = "Devredilmeyecek Hesaplar")]
    [StringLength(200)]
    public string? ExcludedAccountCodes { get; set; } = "6,7";

    public string? TargetStatus { get; set; }
    public bool TargetExists { get; set; }
    public AppPeriodTransferPreview? Preview { get; set; }
    public List<SelectListItem> AccountOptions { get; set; } = new();
    public List<string> ResultMessages { get; set; } = new();
}

public class AppPeriodTransferPreview
{
    public DateTime TransferDate { get; set; }
    public List<AppPeriodTransferStockLine> StockLines { get; set; } = new();
    public List<AppPeriodTransferVoucher> Vouchers { get; set; } = new();

    /// <summary>Devredilmeyen (gelir/gider) hesapların toplam TL bakiyesi (borç +).</summary>
    public decimal ExcludedBalance { get; set; }
    public int ExcludedAccountCount { get; set; }

    public decimal StockTotalAmount => StockLines.Sum(x => x.Amount);
    public int NegativeStockCount => StockLines.Count(x => x.Quantity < 0);
}

/// <summary>Bir stoğun bir şubedeki devir bakiyesi.</summary>
public class AppPeriodTransferStockLine
{
    public int? WorkPlaceId { get; set; }
    public string? WorkPlaceCode { get; set; }
    public string WorkPlaceName { get; set; } = string.Empty;
    public int StockId { get; set; }
    public string StockCode { get; set; } = string.Empty;
    public string StockName { get; set; } = string.Empty;
    public int? StockUnitId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>Bir döviz cinsi için devir (açılış) mahsup fişi.</summary>
public class AppPeriodTransferVoucher
{
    public string VoucherNo { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = "TRY";
    public decimal ExchangeRate { get; set; } = 1m;
    public List<AppPeriodTransferAccountLine> Lines { get; set; } = new();

    public decimal TotalDebit => Lines.Sum(x => x.DebitAmount);
    public decimal TotalCredit => Lines.Sum(x => x.CreditAmount);
    public decimal TotalCurrencyDebit => Lines.Sum(x => x.CurrencyDebitAmount);
    public decimal TotalCurrencyCredit => Lines.Sum(x => x.CurrencyCreditAmount);
}

public class AppPeriodTransferAccountLine
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public bool IsBalancing { get; set; }
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public decimal CurrencyDebitAmount { get; set; }
    public decimal CurrencyCreditAmount { get; set; }
}

/// <summary>Hesabın devir tarihindeki bakiyesi (hesaplama girdisi).</summary>
public class AppPeriodTransferAccountBalance
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = "TRY";
    public decimal TryBalance { get; set; }
    public decimal CurrencyBalance { get; set; }
}
