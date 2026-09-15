using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models;

public class GuestPhoneCheckIn
{
    public int Id { get; set; }
    public int EventId { get; set; }

    [Required, StringLength(30)]
    public string NormalizedPhone { get; set; } = string.Empty;

    public int GuestId { get; set; }

    [Required, StringLength(200)]
    public string GuestName { get; set; } = string.Empty;

    public int SeniorId { get; set; }

    [Required, StringLength(200)]
    public string SeniorName { get; set; } = string.Empty;

    public DateTime CheckedInAtUtc { get; set; }
}
