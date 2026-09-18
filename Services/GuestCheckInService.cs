using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Services;

public interface IGuestCheckInService
{
    Task<GuestCheckInResult> TryCheckInAsync(Guest guest, int eventId);
    Task UnmarkAsync(Guest guest, int eventId);
}

public sealed class GuestCheckInService : IGuestCheckInService
{
    private readonly ApplicationDbContext _context;

    public GuestCheckInService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<GuestCheckInResult> TryCheckInAsync(Guest guest, int eventId)
    {
        if (guest.IsAttended)
            return GuestCheckInResult.TicketAlreadyUsed(guest.AttendanceTime);

        var checkedInAt = DateTime.UtcNow;
        var normalizedPhone = PhoneNumberNormalizer.NormalizeForCheckIn(guest.NormalizedPhone ?? guest.PhoneNumber);

        if (!PhoneNumberNormalizer.IsValidForCheckIn(normalizedPhone))
            normalizedPhone = null;

        if (string.IsNullOrEmpty(normalizedPhone))
            return await MarkTicketOnlyAsync(guest.GuestId, checkedInAt);

        await using var transaction = await _context.Database.BeginTransactionAsync();

        var claimInserted = await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT OR IGNORE INTO GuestPhoneCheckIns
                (EventId, NormalizedPhone, GuestId, GuestName, SeniorId, SeniorName, CheckedInAtUtc)
            VALUES
                ({eventId}, {normalizedPhone}, {guest.GuestId}, {guest.Name}, {guest.SeniorId}, {guest.Senior!.Name}, {checkedInAt})");

        if (claimInserted == 0)
        {
            var existingClaim = await _context.GuestPhoneCheckIns
                .AsNoTracking()
                .SingleAsync(c => c.EventId == eventId && c.NormalizedPhone == normalizedPhone);

            await transaction.RollbackAsync();
            return GuestCheckInResult.PhoneAlreadyUsed(existingClaim);
        }

        var affected = await _context.Guests
            .Where(g => g.GuestId == guest.GuestId && !g.IsAttended)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(g => g.IsAttended, true)
                .SetProperty(g => g.AttendanceTime, checkedInAt)
                .SetProperty(g => g.NormalizedPhone, normalizedPhone));

        if (affected == 0)
        {
            await transaction.RollbackAsync();
            var firstCheckIn = await _context.Guests.AsNoTracking()
                .Where(g => g.GuestId == guest.GuestId)
                .Select(g => g.AttendanceTime)
                .SingleOrDefaultAsync();
            return GuestCheckInResult.TicketAlreadyUsed(firstCheckIn);
        }

        await transaction.CommitAsync();
        return GuestCheckInResult.Accepted(checkedInAt);
    }

    public async Task UnmarkAsync(Guest guest, int eventId)
    {
        var normalizedPhone = PhoneNumberNormalizer.NormalizeForCheckIn(guest.NormalizedPhone ?? guest.PhoneNumber);
        if (!PhoneNumberNormalizer.IsValidForCheckIn(normalizedPhone))
            normalizedPhone = null;
        await using var transaction = await _context.Database.BeginTransactionAsync();

        await _context.Guests
            .Where(g => g.GuestId == guest.GuestId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(g => g.IsAttended, false)
                .SetProperty(g => g.AttendanceTime, (DateTime?)null));

        if (!string.IsNullOrEmpty(normalizedPhone))
        {
            await _context.GuestPhoneCheckIns
                .Where(c => c.EventId == eventId
                    && c.NormalizedPhone == normalizedPhone
                    && c.GuestId == guest.GuestId)
                .ExecuteDeleteAsync();

            var replacement = await _context.Guests
                .AsNoTracking()
                .Where(g => g.GuestId != guest.GuestId
                    && g.IsAttended
                    && g.NormalizedPhone == normalizedPhone
                    && g.Senior!.EventId == eventId)
                .OrderBy(g => g.AttendanceTime)
                .Select(g => new
                {
                    g.GuestId,
                    GuestName = g.Name,
                    g.SeniorId,
                    SeniorName = g.Senior!.Name,
                    CheckedInAtUtc = g.AttendanceTime!.Value
                })
                .FirstOrDefaultAsync();

            if (replacement != null)
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT OR IGNORE INTO GuestPhoneCheckIns
                        (EventId, NormalizedPhone, GuestId, GuestName, SeniorId, SeniorName, CheckedInAtUtc)
                    VALUES
                        ({eventId}, {normalizedPhone}, {replacement.GuestId}, {replacement.GuestName}, {replacement.SeniorId}, {replacement.SeniorName}, {replacement.CheckedInAtUtc})");
            }
        }

        await transaction.CommitAsync();
    }

    private async Task<GuestCheckInResult> MarkTicketOnlyAsync(int guestId, DateTime checkedInAt)
    {
        var affected = await _context.Guests
            .Where(g => g.GuestId == guestId && !g.IsAttended)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(g => g.IsAttended, true)
                .SetProperty(g => g.AttendanceTime, checkedInAt));

        if (affected > 0)
            return GuestCheckInResult.Accepted(checkedInAt);

        var firstCheckIn = await _context.Guests.AsNoTracking()
            .Where(g => g.GuestId == guestId)
            .Select(g => g.AttendanceTime)
            .SingleOrDefaultAsync();
        return GuestCheckInResult.TicketAlreadyUsed(firstCheckIn);
    }
}

public sealed record GuestCheckInResult(
    GuestCheckInStatus Status,
    DateTime? AttendanceTime,
    GuestPhoneCheckIn? ExistingPhoneCheckIn)
{
    public static GuestCheckInResult Accepted(DateTime time) =>
        new(GuestCheckInStatus.Accepted, time, null);

    public static GuestCheckInResult TicketAlreadyUsed(DateTime? time) =>
        new(GuestCheckInStatus.TicketAlreadyUsed, time, null);

    public static GuestCheckInResult PhoneAlreadyUsed(GuestPhoneCheckIn claim) =>
        new(GuestCheckInStatus.PhoneAlreadyUsed, claim.CheckedInAtUtc, claim);
}

public enum GuestCheckInStatus
{
    Accepted,
    TicketAlreadyUsed,
    PhoneAlreadyUsed
}
