using System.Text;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using Microsoft.AspNetCore.Authorization;

using VivuqeQRSystem.Services;

using Microsoft.AspNetCore.SignalR;
using VivuqeQRSystem.Hubs;
using VivuqeQRSystem.Helpers;
using System.Security.Claims;

namespace VivuqeQRSystem.Controllers
{
    [Authorize]
    public class SeniorsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IAuditService _auditService;
        private readonly IGuestCheckInService _checkInService;
        private readonly IHubContext<AttendanceHub> _hubContext;

        public SeniorsController(ApplicationDbContext context, IConfiguration configuration, IAuditService auditService, IGuestCheckInService checkInService, IHubContext<AttendanceHub> hubContext)
        {
            _context = context;
            _configuration = configuration;
            _auditService = auditService;
            _checkInService = checkInService;
            _hubContext = hubContext;
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index(int? eventId, int pageNumber = 1)
        {
            const int pageSize = 12;
            var query = _context.Seniors.AsNoTracking();
            
            if (eventId.HasValue)
            {
                query = query.Where(s => s.EventId == eventId);
                ViewBag.EventId = eventId;
            }
            
            var paginatedSeniors = await PaginatedList<Senior>.CreateAsync(
                query.OrderBy(s => s.Name), pageNumber, pageSize);
            
            return View(paginatedSeniors);
        }

        [Authorize(Roles = "Admin")]
        public IActionResult Create(int? eventId)
        {
            if (eventId.HasValue)
            {
                ViewBag.EventId = eventId;
            }
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]

        public async Task<IActionResult> Create([Bind("Name,NumberOfGuests,EventId,PhoneNumber")] Senior senior)
        {
            if (!ModelState.IsValid) return View(senior);
            _context.Seniors.Add(senior);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Create", "Senior", senior.SeniorId.ToString(), $"Created senior '{senior.Name}'");
            return RedirectToAction(nameof(Details), new { id = senior.SeniorId });
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(int id)
        {
            var senior = await _context.Seniors.FindAsync(id);
            if (senior == null) return NotFound();
            return View(senior);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(int id, [Bind("SeniorId,Name,NumberOfGuests,PhoneNumber")] Senior senior)
        {
            if (id != senior.SeniorId) return NotFound();
            if (!ModelState.IsValid) return View(senior);
            
            // Get the existing senior to preserve EventId and ShareToken
            var existingSenior = await _context.Seniors.AsNoTracking().FirstOrDefaultAsync(s => s.SeniorId == id);
            if (existingSenior != null)
            {
                senior.EventId = existingSenior.EventId;
                senior.ShareToken = existingSenior.ShareToken;
            }
            
            _context.Update(senior);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Update", "Senior", senior.SeniorId.ToString(), $"Updated senior '{senior.Name}'");
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var senior = await _context.Seniors.FindAsync(id);
            if (senior != null)
            {
                _context.Seniors.Remove(senior);
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("Delete", "Senior", id.ToString(), $"Deleted senior '{senior.Name}'");
            }
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Details(int id, int? highlightGuest = null)
        {
            var senior = await _context.Seniors
                .Include(s => s.Guests)
                .Include(s => s.Event)
                .FirstOrDefaultAsync(s => s.SeniorId == id);
            
            if (senior == null) return NotFound();

            if (!await CanAccessEventAsync(senior.EventId)) return Forbid();

            // Build public URL
            var publicHost = _configuration["PublicHost"];
            var host = !string.IsNullOrWhiteSpace(publicHost) ? publicHost : $"http://{Request.Host}";
            var url = $"{host}/Seniors/Details/{id}";
            senior.QrUrl = url;

            return View(senior);
        }

        public async Task<IActionResult> QrImage(int id)
        {
            var senior = await _context.Seniors.FindAsync(id);
            if (senior == null) return NotFound();
            if (!await CanAccessEventAsync(senior.EventId)) return Forbid();

            var publicHost = _configuration["PublicHost"];
            var host = !string.IsNullOrWhiteSpace(publicHost) ? publicHost : $"http://{Request.Host}";
            var url = $"{host}/Seniors/Details/{id}";

            using var generator = new QRCodeGenerator();
            using QRCodeData data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
            var qrPng = new PngByteQRCode(data);
            byte[] pngBytes = qrPng.GetGraphic(20);

            var safeName = string.Join("_", (senior.Name ?? $"Senior_{id}").Split(Path.GetInvalidFileNameChars()));
            var downloadName = $"{safeName}.png";

            return File(pngBytes, "image/png", downloadName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,User")]
        public async Task<IActionResult> MarkAttendance(int guestId)
        {
            var guest = await _context.Guests
                .Include(g => g.Senior)
                .ThenInclude(s => s!.Event)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.GuestId == guestId);

            if (guest == null) return NotFound();
            if (!await CanAccessEventAsync(guest.Senior?.EventId)) return Forbid();

            // LOGIC CHECK: Ensure Event is Active & Today
            var evt = guest.Senior?.Event;
            if (evt != null)
            {
                if (!evt.IsActive)
                {
                    TempData["Error"] = "❌ Check-in BLOCKED: Event is Inactive.";
                    return RedirectToAction(nameof(Details), new { id = guest.SeniorId });
                }
                
            }

            var eventIdForCheckIn = guest.Senior?.EventId ?? 0;
            var checkIn = await _checkInService.TryCheckInAsync(guest, eventIdForCheckIn);
            if (checkIn.Status == GuestCheckInStatus.TicketAlreadyUsed)
            {
                TempData["Error"] = "This ticket has already been checked in.";
                return RedirectToAction(nameof(Details), new { id = guest.SeniorId, highlightGuest = guestId });
            }
            if (checkIn.Status == GuestCheckInStatus.PhoneAlreadyUsed)
            {
                var previous = checkIn.ExistingPhoneCheckIn!;
                TempData["Error"] = $"This phone number already entered as {previous.GuestName} under senior {previous.SeniorName}.";
                return RedirectToAction(nameof(Details), new { id = guest.SeniorId, highlightGuest = guestId });
            }
            await _auditService.LogAsync("Mark", "Guest", guest.GuestId.ToString(), $"Marked attendance for guest '{guest.Name}' (Senior ID: {guest.SeniorId})");

            var scannerLog = new ScannerActivityLog
            {
                EventId = eventIdForCheckIn,
                GuestId = guest.GuestId,
                GuestName = guest.Name,
                SeniorName = guest.Senior?.Name,
                Status = "success",
                Message = "تم تسجيل حضور الجيست يدويًا من صفحة السينيور.",
                Source = "Senior Details",
                ScannedByUsername = User.FindFirstValue("FullName") ?? User.Identity?.Name,
                ScannedAtUtc = checkIn.AttendanceTime ?? DateTime.UtcNow
            };
            try
            {
                _context.ScannerActivityLogs.Add(scannerLog);
                await _context.SaveChangesAsync();
            }
            catch
            {
                _context.Entry(scannerLog).State = EntityState.Detached;
            }

            // Real-time Update
            if (guest.Senior != null)
            {
                var eventId = guest.Senior.EventId ?? 0;
                var currentCount = await _context.Guests
                    .Where(g => g.Senior!.EventId == eventId && g.IsAttended)
                    .CountAsync();
                
                var eventName = guest.Senior.Event?.Name ?? "Unknown Event";

                await _hubContext.Clients.Group(eventId.ToString()).SendAsync("ReceiveAttendanceUpdate", 
                    currentCount, 
                    eventId, 
                    guest.Name, 
                    "Just now", 
                    eventName);

                // Broadcast to Global Admin Listeners
                await _hubContext.Clients.Group("GlobalMonitor").SendAsync("ReceiveAttendanceUpdate", 
                    currentCount, 
                    eventId, 
                    guest.Name, 
                    "Just now", 
                    eventName);
            }

            var seniorId = guest.SeniorId;
            return RedirectToAction(nameof(Details), new { id = seniorId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,User")]
        public async Task<IActionResult> UnmarkAttendance(int guestId)
        {
            var guest = await _context.Guests
                .Include(g => g.Senior)
                .FirstOrDefaultAsync(g => g.GuestId == guestId);
            if (guest == null) return NotFound();
            if (!await CanAccessEventAsync(guest.Senior?.EventId)) return Forbid();

            await _checkInService.UnmarkAsync(guest, guest.Senior?.EventId ?? 0);
            await _auditService.LogAsync("Unmark", "Guest", guest.GuestId.ToString(), $"Unmarked attendance for guest '{guest.Name}' (Senior ID: {guest.SeniorId})");

            // Real-time Update (Decrement Count)
            var senior = await _context.Seniors.Include(s => s.Event).FirstOrDefaultAsync(s => s.SeniorId == guest.SeniorId);
            if (senior != null)
            {
                var eventId = senior.EventId ?? 0;
                var currentCount = await _context.Guests
                    .Where(g => g.Senior!.EventId == eventId && g.IsAttended)
                    .CountAsync();
                
                var eventName = senior.Event?.Name ?? "Unknown Event";

                // Broadcast
                await _hubContext.Clients.Group(eventId.ToString()).SendAsync("ReceiveAttendanceUpdate", 
                    currentCount, 
                    eventId, 
                    guest.Name, 
                    "UNMARKED", // Special flag or just ignored by UI for table, but updates counter
                    eventName);

                await _hubContext.Clients.Group("GlobalMonitor").SendAsync("ReceiveAttendanceUpdate", 
                    currentCount, 
                    eventId, 
                    guest.Name, 
                    "UNMARKED", 
                    eventName);
            }

            return RedirectToAction(nameof(Details), new { id = guest.SeniorId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AddGuest(int seniorId, string name, string? phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return RedirectToAction(nameof(Details), new { id = seniorId });
            }

            var senior = await _context.Seniors.Include(s => s.Guests).FirstOrDefaultAsync(s => s.SeniorId == seniorId);
            if (senior == null)
            {
                return NotFound();
            }

            var currentGuests = senior.Guests.Count;
            if (currentGuests >= senior.NumberOfGuests)
            {
                TempData["GuestLimit"] = $"Guest limit reached ({senior.NumberOfGuests}).";
                return RedirectToAction(nameof(Details), new { id = seniorId });
            }

            _context.Guests.Add(new Guest
            {
                Name = name.Trim(),
                PhoneNumber = phoneNumber,
                NormalizedPhone = PhoneNumberNormalizer.NormalizeForCheckIn(phoneNumber),
                SeniorId = seniorId
            });
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Create", "Guest", "New", $"Added guest '{name}' to Senior ID {seniorId}");
            return RedirectToAction(nameof(Details), new { id = seniorId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteGuest(int id)
        {
            var guest = await _context.Guests.FindAsync(id);
            if (guest == null) return NotFound();
            var seniorId = guest.SeniorId;
            var guestName = guest.Name;
            await _context.GuestPhoneCheckIns
                .Where(c => c.GuestId == id)
                .ExecuteDeleteAsync();
            _context.Guests.Remove(guest);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Delete", "Guest", id.ToString(), $"Deleted guest '{guestName}' from Senior ID {seniorId}");
            return RedirectToAction(nameof(Details), new { id = seniorId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> EditGuest(int id, string name, string? phoneNumber)
        {
            var guest = await _context.Guests.FindAsync(id);
            if (guest == null) return NotFound();
            var seniorId = guest.SeniorId;

            if (string.IsNullOrWhiteSpace(name))
            {
                TempData["GuestEditError"] = "Guest name is required.";
                return RedirectToAction(nameof(Details), new { id = seniorId });
            }

            var cleanName = name.Trim();
            var normalizedPhone = PhoneNumberNormalizer.NormalizeForCheckIn(phoneNumber);
            var attendanceClaim = guest.IsAttended
                ? await _context.GuestPhoneCheckIns.FirstOrDefaultAsync(c => c.GuestId == guest.GuestId)
                : null;

            guest.Name = cleanName;
            guest.PhoneNumber = phoneNumber;
            guest.NormalizedPhone = normalizedPhone;
            if (attendanceClaim != null)
            {
                if (normalizedPhone == null)
                {
                    _context.GuestPhoneCheckIns.Remove(attendanceClaim);
                }
                else
                {
                    attendanceClaim.GuestName = cleanName;
                    attendanceClaim.NormalizedPhone = normalizedPhone;
                }
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TempData["GuestEditError"] = "This phone number has already entered this event. Unmark attendance before changing it.";
            }
            return RedirectToAction(nameof(Details), new { id = seniorId });
        }

        // GET: Seniors/ShareInvitations/5
        public async Task<IActionResult> ShareInvitations(int id)
        {
            var senior = await _context.Seniors
                .Include(s => s.Guests)
                .Include(s => s.Event)
                .FirstOrDefaultAsync(s => s.SeniorId == id);
            
            if (senior == null) return NotFound();

            // Ensure Ticket Tokens exist
            bool needsSave = false;
            foreach (var guest in senior.Guests)
            {
                if (string.IsNullOrEmpty(guest.TicketToken))
                {
                    guest.TicketToken = Guid.NewGuid().ToString("N");
                    needsSave = true;
                }
            }
            if (needsSave) await _context.SaveChangesAsync();

            return View(senior);
        }

        private async Task<bool> CanAccessEventAsync(int? eventId)
        {
            if (User.IsInRole("Admin")) return true;
            if (!eventId.HasValue) return false;

            if (User.IsInRole("User"))
            {
                return await _context.Events.AsNoTracking()
                    .AnyAsync(e => e.EventId == eventId.Value && e.IsActive);
            }

            if (!User.IsInRole("Senior")) return false;

            var username = User.Identity?.Name;
            var assignedEventId = await _context.Users.AsNoTracking()
                .Where(u => u.Username == username)
                .Select(u => u.AssignedEventId)
                .SingleOrDefaultAsync();
            return assignedEventId.HasValue && assignedEventId == eventId;
        }
    }
}
