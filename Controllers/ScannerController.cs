using System.Security.Claims;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Hubs;
using VivuqeQRSystem.Models;
using VivuqeQRSystem.Services;

namespace VivuqeQRSystem.Controllers
{
    [Authorize(Roles = "Admin,User")]
    public class ScannerController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IAuditService _auditService;
        private readonly IGuestCheckInService _checkInService;
        private readonly IHubContext<AttendanceHub> _hubContext;

        public ScannerController(
            ApplicationDbContext context,
            IAuditService auditService,
            IGuestCheckInService checkInService,
            IHubContext<AttendanceHub> hubContext)
        {
            _context = context;
            _auditService = auditService;
            _checkInService = checkInService;
            _hubContext = hubContext;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? eventId)
        {
            var eventsQuery = _context.Events.AsNoTracking();

            if (!User.IsInRole("Admin"))
            {
                eventsQuery = eventsQuery.Where(e => e.IsActive);
            }

            var events = await eventsQuery
                .OrderByDescending(e => e.IsActive)
                .ThenByDescending(e => e.Date)
                .Select(e => new ScannerEventOption
                {
                    EventId = e.EventId,
                    Name = e.Name,
                    IsActive = e.IsActive
                })
                .ToListAsync();

            if (!eventId.HasValue || events.All(e => e.EventId != eventId.Value))
                eventId = events.FirstOrDefault()?.EventId;

            var selectedEvent = events.FirstOrDefault(e => e.EventId == eventId);
            return View(new ScannerPageViewModel
            {
                EventId = selectedEvent?.EventId,
                EventName = selectedEvent?.Name ?? "No event selected",
                IsActive = selectedEvent?.IsActive ?? false,
                Events = events
            });
        }

        [HttpGet]
        public async Task<IActionResult> Stats(int eventId)
        {
            if (!await CanAccessEventAsync(eventId))
                return Forbid();

            var exists = await _context.Events.AsNoTracking().AnyAsync(e => e.EventId == eventId);
            if (!exists)
                return NotFound();

            var total = await _context.Guests.CountAsync(g => g.Senior!.EventId == eventId);
            var attended = await _context.Guests.CountAsync(g => g.Senior!.EventId == eventId && g.IsAttended);

            return Json(new { total, attended });
        }

        [HttpGet]
        public async Task<IActionResult> RecentActivity(int eventId, int take = 10)
        {
            if (!await CanAccessEventAsync(eventId))
                return Forbid();

            take = take >= 20 ? 20 : 10;
            var items = await _context.ScannerActivityLogs.AsNoTracking()
                .Where(log => log.EventId == eventId
                    && (!log.GuestId.HasValue
                        || _context.Guests.Any(guest => guest.GuestId == log.GuestId.Value && guest.IsAttended)))
                .OrderByDescending(log => log.ScannedAtUtc)
                .Take(take)
                .Select(log => new
                {
                    log.Id,
                    log.GuestName,
                    log.SeniorName,
                    log.Status,
                    log.Message,
                    log.Source,
                    log.ScannedByUsername,
                    scannedAt = ToUtcIsoString(log.ScannedAtUtc)
                })
                .ToListAsync();

            return Json(items);
        }

        [HttpGet]
        public async Task<IActionResult> SearchGuests(int eventId, string? query, int? seniorId = null)
        {
            if (!await CanAccessEventAsync(eventId))
                return Forbid();

            var term = query?.Trim();
            if (!seniorId.HasValue && (string.IsNullOrWhiteSpace(term) || term.Length < 2))
                return Json(Array.Empty<object>());

            if (seniorId.HasValue && !await _context.Seniors.AsNoTracking()
                    .AnyAsync(s => s.SeniorId == seniorId.Value && s.EventId == eventId))
                return Json(Array.Empty<object>());

            var phoneTerm = new string((term ?? string.Empty).Where(char.IsDigit).ToArray());
            var guestQuery = _context.Guests.AsNoTracking()
                .Where(g => g.Senior!.EventId == eventId);
            if (seniorId.HasValue)
                guestQuery = guestQuery.Where(g => g.SeniorId == seniorId.Value);

            var guests = await guestQuery
                .Select(g => new
                {
                    g.GuestId,
                    GuestName = g.Name,
                    g.PhoneNumber,
                    g.NormalizedPhone,
                    g.IsAttended,
                    g.AttendanceTime,
                    SeniorName = g.Senior!.Name
                })
                .ToListAsync();

            var matches = guests
                .Select(g => new
                {
                    Guest = g,
                    Phone = PhoneNumberNormalizer.NormalizeForCheckIn(g.NormalizedPhone ?? g.PhoneNumber)
                })
                .Where(x => seniorId.HasValue
                    || x.Guest.GuestName.Contains(term!, StringComparison.OrdinalIgnoreCase)
                        || (phoneTerm.Length >= 2 && (x.Phone?.Contains(phoneTerm, StringComparison.Ordinal) ?? false)))
                .OrderBy(x => x.Guest.GuestName)
                .Take(20)
                .ToList();

            var phones = matches
                .Select(x => x.Phone)
                .Where(phone => !string.IsNullOrEmpty(phone))
                .Distinct()
                .ToList();
            var claims = await _context.GuestPhoneCheckIns.AsNoTracking()
                .Where(c => c.EventId == eventId && phones.Contains(c.NormalizedPhone))
                .ToDictionaryAsync(c => c.NormalizedPhone);

            return Json(matches.Select(x =>
            {
                claims.TryGetValue(x.Phone ?? string.Empty, out var claim);
                var phoneUsedByAnotherGuest = claim != null && claim.GuestId != x.Guest.GuestId;
                var phoneDigits = new string((x.Guest.PhoneNumber ?? x.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
                return new
                {
                    guestId = x.Guest.GuestId,
                    guestName = x.Guest.GuestName,
                    seniorName = x.Guest.SeniorName,
                    phoneLast4 = phoneDigits.Length > 4 ? phoneDigits[^4..] : phoneDigits,
                    isAttended = x.Guest.IsAttended,
                    attendanceTime = ToUtcIsoString(x.Guest.AttendanceTime),
                    phoneAlreadyUsed = phoneUsedByAnotherGuest,
                    previousGuestName = phoneUsedByAnotherGuest ? claim!.GuestName : null,
                    previousSeniorName = phoneUsedByAnotherGuest ? claim!.SeniorName : null,
                    previousAttendanceTime = phoneUsedByAnotherGuest ? ToUtcIsoString(claim!.CheckedInAtUtc) : null
                };
            }));
        }

        [HttpGet]
        public async Task<IActionResult> SearchSeniors(int eventId, string? query)
        {
            if (!await CanAccessEventAsync(eventId))
                return Forbid();

            var term = query?.Trim();
            if (string.IsNullOrWhiteSpace(term) || term.Length < 2)
                return Json(Array.Empty<object>());

            var phoneTerm = new string(term.Where(char.IsDigit).ToArray());
            var seniors = await _context.Seniors.AsNoTracking()
                .Where(s => s.EventId == eventId)
                .Select(s => new
                {
                    s.SeniorId,
                    SeniorName = s.Name,
                    s.PhoneNumber,
                    GuestsCount = s.Guests.Count
                })
                .ToListAsync();

            return Json(seniors
                .Select(s => new
                {
                    Senior = s,
                    Phone = PhoneNumberNormalizer.NormalizeForCheckIn(s.PhoneNumber)
                })
                .Where(x => x.Senior.SeniorName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (phoneTerm.Length >= 2 && (x.Phone?.Contains(phoneTerm, StringComparison.Ordinal) ?? false)))
                .OrderBy(x => x.Senior.SeniorName)
                .Take(20)
                .Select(x =>
                {
                    var digits = new string((x.Senior.PhoneNumber ?? x.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
                    return new
                    {
                        seniorId = x.Senior.SeniorId,
                        seniorName = x.Senior.SeniorName,
                        phoneLast4 = digits.Length > 4 ? digits[^4..] : digits,
                        guestsCount = x.Senior.GuestsCount
                    };
                }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckIn([FromBody] ScannerCheckInRequest request)
        {
            if (!request.EventId.HasValue || !await CanAccessEventAsync(request.EventId.Value))
                return Json(Result("wrong_event", "هذه الفعالية غير متاحة لهذا الحساب."));

            var token = ExtractToken(request.Code);
            if (token == null)
                return await LogAndResultAsync(request.EventId.Value, "QR", "invalid", "الكود المقروء ليس تذكرة صالحة.");

            var guest = await _context.Guests
                .Include(g => g.Senior)
                .ThenInclude(s => s!.Event)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.TicketToken == token);

            if (guest?.Senior?.Event == null)
                return await LogAndResultAsync(request.EventId.Value, "QR", "invalid", "التذكرة غير موجودة في النظام.");

            var eventId = guest.Senior.EventId;
            if (!eventId.HasValue || eventId.Value != request.EventId.Value)
                return await LogAndResultAsync(request.EventId.Value, "QR", "wrong_event", "هذه التذكرة لا تخص الفعالية الحالية.", guest);

            if (!guest.Senior.Event.IsActive)
                return await LogAndResultAsync(request.EventId.Value, "QR", "inactive", "تسجيل الدخول متوقف لهذه الفعالية.", guest);

            if (guest.IsAttended)
                return await LogAndResultAsync(
                    request.EventId.Value,
                    "QR",
                    "already_used",
                    "تم تسجيل دخول هذه التذكرة من قبل.",
                    guest,
                    guest.AttendanceTime);

            var checkIn = await _checkInService.TryCheckInAsync(guest, eventId.Value);
            if (checkIn.Status == GuestCheckInStatus.TicketAlreadyUsed)
            {
                return await LogAndResultAsync(
                    request.EventId.Value,
                    "QR",
                    "already_used",
                    "تم تسجيل دخول هذه التذكرة من قبل.",
                    guest,
                    checkIn.AttendanceTime);
            }

            if (checkIn.Status == GuestCheckInStatus.PhoneAlreadyUsed)
            {
                var previous = checkIn.ExistingPhoneCheckIn!;
                return await LogAndResultAsync(
                    request.EventId.Value,
                    "QR",
                    "phone_already_used",
                    $"رقم الموبايل ده دخل قبل كده من عند السينيور {previous.SeniorName}.",
                    guest,
                    previous.CheckedInAtUtc,
                    resultGuestName: previous.GuestName,
                    resultSeniorName: previous.SeniorName);
            }

            var checkedInAt = checkIn.AttendanceTime!.Value;

            await _auditService.LogAsync(
                "Mark",
                "Guest",
                guest.GuestId.ToString(),
                $"Scanner check-in for guest '{guest.Name}' (Senior ID: {guest.SeniorId})");

            var currentCount = await _context.Guests
                .CountAsync(g => g.Senior!.EventId == eventId.Value && g.IsAttended);

            await _hubContext.Clients.Group(eventId.Value.ToString()).SendAsync(
                "ReceiveAttendanceUpdate",
                currentCount,
                eventId.Value,
                guest.Name,
                "Just now",
                guest.Senior.Event.Name);

            await _hubContext.Clients.Group("GlobalMonitor").SendAsync(
                "ReceiveAttendanceUpdate",
                currentCount,
                eventId.Value,
                guest.Name,
                "Just now",
                guest.Senior.Event.Name);

            return await LogAndResultAsync(
                request.EventId.Value,
                "QR",
                "success",
                "تم تسجيل حضور الضيف بنجاح.",
                guest,
                checkedInAt,
                currentCount);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManualCheckIn([FromBody] ScannerManualCheckInRequest request)
        {
            if (!request.EventId.HasValue || !await CanAccessEventAsync(request.EventId.Value))
                return Json(Result("wrong_event", "هذه الفعالية غير متاحة لهذا الحساب."));

            var guest = await _context.Guests
                .Include(g => g.Senior)
                .ThenInclude(s => s!.Event)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.GuestId == request.GuestId);

            if (guest?.Senior?.Event == null)
                return await LogAndResultAsync(request.EventId.Value, "Manual Search", "invalid", "الجيست غير موجود في النظام.");

            var eventId = guest.Senior.EventId;
            if (!eventId.HasValue || eventId.Value != request.EventId.Value)
                return await LogAndResultAsync(request.EventId.Value, "Manual Search", "wrong_event", "الجيست لا يخص الفعالية الحالية.", guest);

            if (!guest.Senior.Event.IsActive)
                return await LogAndResultAsync(request.EventId.Value, "Manual Search", "inactive", "تسجيل الدخول متوقف لهذه الفعالية.", guest);

            var checkIn = await _checkInService.TryCheckInAsync(guest, eventId.Value);
            if (checkIn.Status == GuestCheckInStatus.TicketAlreadyUsed)
            {
                return await LogAndResultAsync(
                    request.EventId.Value,
                    "Manual Search",
                    "already_used",
                    "تم تسجيل دخول هذا الجيست من قبل.",
                    guest,
                    checkIn.AttendanceTime);
            }

            if (checkIn.Status == GuestCheckInStatus.PhoneAlreadyUsed)
            {
                var previous = checkIn.ExistingPhoneCheckIn!;
                return await LogAndResultAsync(
                    request.EventId.Value,
                    "Manual Search",
                    "phone_already_used",
                    $"رقم الموبايل ده دخل قبل كده من عند السينيور {previous.SeniorName}.",
                    guest,
                    previous.CheckedInAtUtc,
                    resultGuestName: previous.GuestName,
                    resultSeniorName: previous.SeniorName);
            }

            var checkedInAt = checkIn.AttendanceTime!.Value;
            await _auditService.LogAsync(
                "Mark",
                "Guest",
                guest.GuestId.ToString(),
                $"Manual scanner check-in for guest '{guest.Name}' (Senior ID: {guest.SeniorId})");

            var currentCount = await _context.Guests
                .CountAsync(g => g.Senior!.EventId == eventId.Value && g.IsAttended);

            await _hubContext.Clients.Group(eventId.Value.ToString()).SendAsync(
                "ReceiveAttendanceUpdate", currentCount, eventId.Value, guest.Name, "Just now", guest.Senior.Event.Name);
            await _hubContext.Clients.Group("GlobalMonitor").SendAsync(
                "ReceiveAttendanceUpdate", currentCount, eventId.Value, guest.Name, "Just now", guest.Senior.Event.Name);

            return await LogAndResultAsync(
                request.EventId.Value,
                "Manual Search",
                "success",
                "تم تسجيل حضور الجيست يدويًا بنجاح.",
                guest,
                checkedInAt,
                currentCount);
        }

        private async Task<JsonResult> LogAndResultAsync(
            int eventId,
            string source,
            string status,
            string message,
            Guest? guest = null,
            DateTime? attendanceTime = null,
            int? attendedCount = null,
            string? resultGuestName = null,
            string? resultSeniorName = null)
        {
            var log = new ScannerActivityLog
            {
                EventId = eventId,
                GuestId = guest?.GuestId,
                GuestName = guest?.Name,
                SeniorName = guest?.Senior?.Name,
                Status = status,
                Message = message,
                Source = source,
                ScannedByUsername = User.FindFirstValue("FullName") ?? User.Identity?.Name,
                ScannedAtUtc = DateTime.UtcNow
            };

            try
            {
                _context.ScannerActivityLogs.Add(log);
                await _context.SaveChangesAsync();
            }
            catch
            {
                _context.Entry(log).State = EntityState.Detached;
            }

            return Json(Result(
                status,
                message,
                resultGuestName ?? guest?.Name,
                resultSeniorName ?? guest?.Senior?.Name,
                attendanceTime,
                attendedCount));
        }

        private async Task<bool> CanAccessEventAsync(int eventId)
        {
            if (User.IsInRole("Admin"))
                return true;
            if (!User.IsInRole("User"))
                return false;

            return await _context.Events.AsNoTracking()
                .AnyAsync(e => e.EventId == eventId && e.IsActive);
        }

        private static string? ExtractToken(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var trimmed = value.Trim();
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            {
                var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length >= 3
                    && segments[^3].Equals("Ticket", StringComparison.OrdinalIgnoreCase)
                    && segments[^2].Equals("Scan", StringComparison.OrdinalIgnoreCase))
                {
                    trimmed = segments[^1];
                }
                else
                {
                    return null;
                }
            }

            return trimmed.Length is >= 20 and <= 64 && trimmed.All(char.IsLetterOrDigit)
                ? trimmed
                : null;
        }

        private static object Result(
            string status,
            string message,
            string? guestName = null,
            string? seniorName = null,
            DateTime? attendanceTime = null,
            int? attendedCount = null)
        {
            return new
            {
                status,
                message,
                guestName,
                seniorName,
                attendanceTime = ToUtcIsoString(attendanceTime),
                attendedCount
            };
        }

        private static string? ToUtcIsoString(DateTime? value)
        {
            if (!value.HasValue)
                return null;

            var utc = value.Value.Kind == DateTimeKind.Utc
                ? value.Value
                : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);

            return utc.ToString("O", CultureInfo.InvariantCulture);
        }
    }

    public sealed class ScannerCheckInRequest
    {
        public string? Code { get; set; }
        public int? EventId { get; set; }
    }

    public sealed class ScannerManualCheckInRequest
    {
        public int GuestId { get; set; }
        public int? EventId { get; set; }
    }

    public sealed class ScannerPageViewModel
    {
        public int? EventId { get; set; }
        public string EventName { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public IReadOnlyList<ScannerEventOption> Events { get; set; } = [];
    }

    public sealed class ScannerEventOption
    {
        public int EventId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}
