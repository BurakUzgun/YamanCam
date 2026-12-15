using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

public class AppOverheadDistributionEditViewModel
{
    public int RecId { get; set; }

    [Required(ErrorMessage = "Şube seçilmelidir.")]
    [Display(Name = "Şube")]
    public int? WorkPlaceId { get; set; }

    [Required(ErrorMessage = "Başlangıç tarihi zorunludur.")]
    [Display(Name = "Başlangıç Tarihi")]
    [DataType(DataType.Date)]
    public DateTime StartDate { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Bitiş tarihi zorunludur.")]
    [Display(Name = "Bitiş Tarihi")]
    [DataType(DataType.Date)]
    public DateTime EndDate { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Gider hesap kodu zorunludur.")]
    [StringLength(200)]
    [Display(Name = "Gider Hesap Kodları")]
    public string AccountCodes { get; set; } = "730";

    [StringLength(500)]
    [Display(Name = "Açıklama")]
    public string? Description { get; set; }

    public DateTime? ProcessDate { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Önizleme yapıldı; "Dağıt ve Kaydet" butonu gösterilir.</summary>
    public bool HasPreview { get; set; }

    public List<AppOverheadDistributionExpenseViewModel> Expenses { get; set; } = new();
    public List<AppOverheadDistributionLineViewModel> Lines { get; set; } = new();

    public decimal TotalExpense { get; set; }
    public decimal TotalWeight { get; set; }
    public decimal UnitExpense { get; set; }
    public decimal TotalAmount => Lines.Sum(x => x.Amount);

    public IReadOnlyList<SelectListItem> WorkPlaceOptions { get; set; } = Array.Empty<SelectListItem>();
}

public class AppOverheadDistributionExpenseViewModel
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;

    /// <summary>Şubenin aralıktaki borç toplamı.</summary>
    public decimal Amount { get; set; }
}

public class AppOverheadDistributionLineViewModel
{
    public int ProductionVoucherId { get; set; }
    public string VoucherNo { get; set; } = string.Empty;
    public DateTime ProductionDate { get; set; }
    public int RawMaterialStockId { get; set; }
    public string RawMaterialName { get; set; } = string.Empty;
    public int ProductStockId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal RawMaterialQuantity { get; set; }
    public decimal UnitWeight { get; set; }
    public decimal TotalWeight { get; set; }
    public decimal Amount { get; set; }
}

public class AppOverheadDistributionListItemViewModel
{
    public int RecId { get; set; }
    public string? WorkPlaceName { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string AccountCodes { get; set; } = string.Empty;
    public decimal TotalExpense { get; set; }
    public decimal UnitExpense { get; set; }
    public int LineCount { get; set; }
    public DateTime ProcessDate { get; set; }
    public string? Description { get; set; }
}

public class AppOverheadDistributionListViewModel
{
    public bool ShowDeleted { get; set; }
    public List<AppOverheadDistributionListItemViewModel> Items { get; set; } = new();
}
