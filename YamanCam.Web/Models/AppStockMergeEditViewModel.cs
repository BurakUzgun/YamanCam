using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace YamanCam.Web.Models;

public class AppStockMergeEditViewModel
{
    public int RecId { get; set; }

    [Required(ErrorMessage = "Dönem tarihi zorunludur.")]
    [Display(Name = "Dönem Seçin")]
    [DataType(DataType.Date)]
    public DateTime PeriodDate { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Şube seçilmelidir.")]
    [Display(Name = "Şube Seçin")]
    public int? WorkPlaceId { get; set; }

    [Display(Name = "İşlem Tarihi")]
    public DateTime? ProcessDate { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Önizleme yapıldı mı (yeni kayıtta "Önizle" sonrası Kaydet butonu açılır).</summary>
    public bool HasPreview { get; set; }

    /// <summary>Aktarılacak (önizleme) ya da aktarılmış (kayıtlı) bakiyeler.</summary>
    public List<AppStockMergeLineViewModel> Lines { get; set; } = new();

    /// <summary>Bakiyesi eksi olduğu için aktarılmayan stoklar (bilgi amaçlı).</summary>
    public List<AppStockMergeLineViewModel> SkippedLines { get; set; } = new();

    public decimal TotalQuantity => Lines.Sum(x => x.Quantity);
    public decimal TotalAmount => Lines.Sum(x => x.TotalAmount);

    public IReadOnlyList<SelectListItem> WorkPlaceOptions { get; set; } = Array.Empty<SelectListItem>();
}

public class AppStockMergeLineViewModel
{
    public int SourceStockId { get; set; }
    public string SourceStockCode { get; set; } = string.Empty;
    public string SourceStockName { get; set; } = string.Empty;
    public int TargetStockId { get; set; }
    public string TargetStockCode { get; set; } = string.Empty;
    public string TargetStockName { get; set; } = string.Empty;
    public string? UnitCode { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalAmount { get; set; }
}
