namespace YamanCam.Web.Models;

/// <summary>
/// Belge çıktısı (sade A4). Eski sistemdeki FastReport belge şablonlarının (fatura, açılış /
/// çıkış / transfer / sayım fişi, tahsilat / tediye / mahsup fişi) karşılığı; tüm belge
/// türleri aynı şablonla basılır.
/// </summary>
public class AppPrintDocumentViewModel
{
    public string Title { get; set; } = string.Empty;
    public string DocumentNo { get; set; } = string.Empty;
    public bool IsCancelled { get; set; }

    /// <summary>Üst bilgi: (etiket, değer) çiftleri; iki sütunda gösterilir.</summary>
    public List<(string Label, string? Value)> HeaderFields { get; set; } = new();

    /// <summary>Karşı taraf (cari) bilgisi; boşsa gösterilmez.</summary>
    public List<string> PartyLines { get; set; } = new();

    public List<AppPrintColumn> Columns { get; set; } = new();
    public List<string[]> Rows { get; set; } = new();

    /// <summary>Alt toplamlar: (etiket, değer).</summary>
    public List<(string Label, string Value)> Totals { get; set; } = new();

    public string? Note { get; set; }

    /// <summary>İmza alanları (ör. Teslim Eden / Teslim Alan).</summary>
    public List<string> Signatures { get; set; } = new();
}

public record AppPrintColumn(string Title, bool AlignRight = false);
