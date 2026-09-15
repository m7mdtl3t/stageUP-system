namespace VivuqeQRSystem.Models;

public sealed class DuplicateGuestPhonesViewModel
{
    public int EventId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public List<DuplicateGuestPhoneGroup> Groups { get; set; } = [];
    public int DuplicatePhoneCount => Groups.Count;
    public int GuestRecordCount => Groups.Sum(g => g.Guests.Count);
    public int ExtraTicketCount => Groups.Sum(g => g.Guests.Count - 1);
}

public sealed class DuplicateGuestPhoneGroup
{
    public string NormalizedPhone { get; set; } = string.Empty;
    public List<DuplicateGuestPhoneItem> Guests { get; set; } = [];
}

public sealed class DuplicateGuestPhoneItem
{
    public int GuestId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public int SeniorId { get; set; }
    public string SeniorName { get; set; } = string.Empty;
    public bool IsAttended { get; set; }
    public DateTime? AttendanceTime { get; set; }
}
