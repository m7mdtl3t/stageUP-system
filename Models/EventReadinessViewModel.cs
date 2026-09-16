namespace VivuqeQRSystem.Models;

public sealed class EventReadinessViewModel
{
    public int EventId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int TotalGuests { get; set; }
    public int ReadyTickets { get; set; }
    public int MissingTicketTokens { get; set; }
    public int GuestsWithoutPhones { get; set; }
    public int DuplicatePhoneNumbers { get; set; }
    public int GuestsAffectedByDuplicatePhones { get; set; }
    public List<EventReadinessGuestItem> GuestsMissingPhones { get; set; } = [];

    public EventReadinessStatus Status =>
        !IsActive || TotalGuests == 0 || MissingTicketTokens > 0
            ? EventReadinessStatus.NotReady
            : GuestsWithoutPhones > 0 || DuplicatePhoneNumbers > 0
                ? EventReadinessStatus.ReadyWithWarnings
                : EventReadinessStatus.Ready;
}

public sealed class EventReadinessGuestItem
{
    public int GuestId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public int SeniorId { get; set; }
    public string SeniorName { get; set; } = string.Empty;
}

public enum EventReadinessStatus
{
    Ready,
    ReadyWithWarnings,
    NotReady
}
