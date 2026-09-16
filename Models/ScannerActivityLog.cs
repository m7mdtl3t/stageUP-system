using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models;

public class ScannerActivityLog
{
    public long Id { get; set; }
    public int EventId { get; set; }
    public int? GuestId { get; set; }

    [StringLength(200)]
    public string? GuestName { get; set; }

    [StringLength(200)]
    public string? SeniorName { get; set; }

    [Required, StringLength(40)]
    public string Status { get; set; } = string.Empty;

    [Required, StringLength(300)]
    public string Message { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Source { get; set; } = string.Empty;

    [StringLength(100)]
    public string? ScannedByUsername { get; set; }

    public DateTime ScannedAtUtc { get; set; }
}
