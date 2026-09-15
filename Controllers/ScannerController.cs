using System.Security.Claims;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Hubs;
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
                var assignedEventId = await GetAssignedEventIdAsync();
                if (!assignedEventId.HasValue)
                    return Forbid();

                eventsQuery = eventsQuery.Where(e => e.EventId == assignedEventId.Value);
                eventId = assignedEventId.Value;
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckIn([FromBody] ScannerCheckInRequest request)
        {
            if (!request.EventId.HasValue || !await CanAccessEventAsync(request.EventId.Value))
                return Json(Result("wrong_event", "هذه الفعالية غير متاحة لهذا الحساب."));

            var token = ExtractToken(request.Code);
            if (token == null)
                return Json(Result("invalid", "الكود المقروء ليس تذكرة صالحة."));

            var guest = await _context.Guests
                .Include(g => g.Senior)
                .ThenInclude(s => s!.Event)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.TicketToken == token);

            if (guest?.Senior?.Event == null)
                return Json(Result("invalid", "التذكرة غير موجودة في النظام."));

            var eventId = guest.Senior.EventId;
            if (!eventId.HasValue || eventId.Value != request.EventId.Value)
                return Json(Result("wrong_event", "هذه التذكرة لا تخص الفعالية الحالية."));

            if (!guest.Senior.Event.IsActive)
                return Json(Result("inactive", "تسجيل الدخول متوقف لهذه الفعالية."));

            if (guest.IsAttended)
                return Json(Result(
                    "already_used",
                    "تم تسجيل دخول هذه التذكرة من قبل.",
                    guest.Name,
                    guest.Senior.Name,
                    guest.AttendanceTime));

            var checkIn = await _checkInService.TryCheckInAsync(guest, eventId.Value);
            if (checkIn.Status == GuestCheckInStatus.TicketAlreadyUsed)
            {
                return Json(Result(
                    "already_used",
                    "تم تسجيل دخول هذه التذكرة من قبل.",
                    guest.Name,
                    guest.Senior.Name,
                    checkIn.AttendanceTime));
            }

            if (checkIn.Status == GuestCheckInStatus.PhoneAlreadyUsed)
            {
                var previous = checkIn.ExistingPhoneCheckIn!;
                return Json(Result(
                    "phone_already_used",
                    $"رقم الموبايل ده دخل قبل كده من عند السينيور {previous.SeniorName}.",
                    previous.GuestName,
                    previous.SeniorName,
                    previous.CheckedInAtUtc));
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

            return Json(Result(
                "success",
                "تم تسجيل حضور الضيف بنجاح.",
                guest.Name,
                guest.Senior.Name,
                checkedInAt,
                currentCount));
        }

        private async Task<int?> GetAssignedEventIdAsync()
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
                return null;

            return await _context.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.AssignedEventId)
                .SingleOrDefaultAsync();
        }

        private async Task<bool> CanAccessEventAsync(int eventId)
        {
            if (User.IsInRole("Admin"))
                return true;

            var assignedEventId = await GetAssignedEventIdAsync();
            return assignedEventId.HasValue && assignedEventId.Value == eventId;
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
