using System.ComponentModel.DataAnnotations;

namespace YamanCam.Web.Models;

public class AppStockExtraInfoEditViewModel
{
    public int RecId { get; set; }

    [Required(ErrorMessage = "Stok ek bilgi zorunludur.")]
    [StringLength(50)]
    [Display(Name = "Stok Ek Bilgi")]
    public string InfoName { get; set; } = string.Empty;

    [StringLength(200)]
    [Display(Name = "Stok Ek Açıklama")]
    public string? Description { get; set; }

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;
}

public class AppStockExtraInfoListItemViewModel
{
    public int RecId { get; set; }
    public string InfoName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int StockCount { get; set; }
    public bool IsActive { get; set; }
}

public class AppStockExtraInfoListViewModel
{
    public bool ShowPassive { get; set; }
    public IReadOnlyList<AppStockExtraInfoListItemViewModel> Items { get; set; } = Array.Empty<AppStockExtraInfoListItemViewModel>();
}
