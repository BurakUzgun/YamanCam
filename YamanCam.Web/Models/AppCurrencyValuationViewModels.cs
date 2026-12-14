using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

public class AppCurrencyValuationListItemViewModel
{
    public int RecId { get; set; }
    public DateTime ValuationDate { get; set; }
    public string Rates { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? JournalVoucherId { get; set; }
    public string? JournalVoucherNo { get; set; }
    public decimal TotalAmount { get; set; }
}

public class AppCurrencyValuationListViewModel
{
    public bool ShowDeleted { get; set; }
    public IReadOnlyList<AppCurrencyValuationListItemViewModel> Items { get; set; } = Array.Empty<AppCurrencyValuationListItemViewModel>();
}

public class AppCurrencyValuationEditViewModel
{
    public int RecId { get; set; }

    [Display(Name = "Değerleme Tarihi")]
    [Required(ErrorMessage = "Değerleme tarihi zorunludur.")]
    public DateTime ValuationDate { get; set; } = DateTime.Today;

    [Display(Name = "Kur Farkı Gelir Hesabı")]
    public int? GainAccountId { get; set; }

    [Display(Name = "Kur Farkı Gider Hesabı")]
    public int? LossAccountId { get; set; }

    [Display(Name = "Açıklama")]
    [StringLength(500)]
    public string? Description { get; set; }

    public List<AppCurrencyValuationRateEditViewModel> Rates { get; set; } = new();

    /* Ekran bilgileri (kaydedilmez) */
    public int? JournalVoucherId { get; set; }
    public string? JournalVoucherNo { get; set; }
    public bool IsPreview { get; set; }
    public List<AppCurrencyValuationRowViewModel> Rows { get; set; } = new();
    public List<SelectListItem> AccountOptions { get; set; } = new();

    public decimal TotalGain => Rows.Where(x => x.Difference > 0).Sum(x => x.Difference);
    public decimal TotalLoss => -Rows.Where(x => x.Difference < 0).Sum(x => x.Difference);
}

public class AppCurrencyValuationRateEditViewModel
{
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal ExchangeRate { get; set; }
}

/// <summary>Değerlemeye giren bir dövizli hesabın hesaplama satırı.</summary>
public class AppCurrencyValuationRowViewModel
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = string.Empty;

    /// <summary>Hesap dövizindeki bakiye (borç +, alacak -).</summary>
    public decimal CurrencyBalance { get; set; }

    /// <summary>Değerleme öncesi TL bakiye (borç +, alacak -).</summary>
    public decimal TryBalance { get; set; }

    public decimal ExchangeRate { get; set; }

    /// <summary>Döviz bakiye x değerleme kuru (2 hane).</summary>
    public decimal ValuedBalance { get; set; }

    /// <summary>ValuedBalance - TryBalance. Pozitif: kur farkı geliri, negatif: gideri.</summary>
    public decimal Difference { get; set; }
}
