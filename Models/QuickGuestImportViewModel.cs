namespace VivuqeQRSystem.Models;

public sealed class QuickGuestImportViewModel
{
    public int EventId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public int? SeniorId { get; set; }
    public string RawText { get; set; } = string.Empty;
    public bool AllowGuestsWithoutPhone { get; set; }
    public string? PreviewFingerprint { get; set; }
    public bool IsPreview { get; set; }
    public List<QuickGuestImportSenior> Seniors { get; set; } = new();
    public List<QuickGuestImportRow> Rows { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

public sealed class QuickGuestImportSenior
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class QuickGuestImportRow
{
    public int LineNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Error { get; set; }
    public string? Warning { get; set; }
}
