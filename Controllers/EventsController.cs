using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Models;
using System.Text;
using System.IO;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using ExcelDataReader;

using VivuqeQRSystem.Services;
using VivuqeQRSystem.Helpers;

namespace VivuqeQRSystem.Controllers
{
    [Authorize]
    public class EventsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly IAuditService _auditService;

        public EventsController(ApplicationDbContext context, IWebHostEnvironment environment, IAuditService auditService)
        {
            _context = context;
            _environment = environment;
            _auditService = auditService;
        }

        // GET: Events (Dashboard)
        [Authorize(Roles = "Admin,User")]
        public async Task<IActionResult> Index()
        {
            IQueryable<Event> eventsQuery = _context.Events
                .Include(e => e.Seniors)
                .ThenInclude(s => s.Guests)
                .AsNoTracking();

            if (!User.IsInRole("Admin"))
            {
                eventsQuery = eventsQuery.Where(e => e.IsActive);
            }

            var events = await eventsQuery.ToListAsync();
            
            // Check for legacy data (Seniors without EventId)
            var legacyCount = User.IsInRole("Admin")
                ? await _context.Seniors.CountAsync(s => s.EventId == null)
                : 0;
            ViewBag.LegacyCount = legacyCount;

            return View(events);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> NormalizeSeniorPhones(int id)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            if (!await _context.Events.AnyAsync(e => e.EventId == id))
                return NotFound();

            var seniors = await _context.Seniors.Where(s => s.EventId == id).ToListAsync();
            var updated = 0;
            foreach (var senior in seniors)
            {
                var normalized = PhoneNumberNormalizer.NormalizeEgyptianMobileForWhatsApp(senior.PhoneNumber);
                if (normalized == null || normalized == senior.PhoneNumber)
                    continue;

                senior.PhoneNumber = normalized;
                updated++;
            }

            if (updated > 0)
            {
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("NormalizeSeniorPhones", "Event", id.ToString(),
                    $"Updated {updated} senior mobile number(s) to Egyptian international format.");
            }

            await transaction.CommitAsync();
            TempData["SuccessMessage"] = updated == 0
                ? "No senior mobile numbers needed conversion."
                : $"Converted {updated} senior mobile number(s) to Egyptian international format.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // GET: Events/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            // Senior accounts stay limited to their assigned event. Staff users can view any active event.
            if (!User.IsInRole("Admin") && !User.IsInRole("User"))
            {
                var username = User.Identity?.Name;
                var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == username);
                if (user == null || user.AssignedEventId != id)
                {
                    return Forbid(); // Or redirect to their assigned event
                }
            }

            var @event = await _context.Events
                .Include(e => e.Seniors)
                .ThenInclude(s => s.Guests)
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.EventId == id);

            if (@event == null) return NotFound();
            if (!User.IsInRole("Admin") && !@event.IsActive) return Forbid();

            ViewBag.DuplicatePhoneCount = @event.Seniors
                .SelectMany(s => s.Guests)
                .Select(g => PhoneNumberNormalizer.NormalizeForCheckIn(g.NormalizedPhone ?? g.PhoneNumber))
                .Where(phone => !string.IsNullOrEmpty(phone))
                .GroupBy(phone => phone)
                .Count(group => group.Count() > 1);

            return View(@event);
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DuplicateGuestPhones(int id)
        {
            var eventInfo = await _context.Events.AsNoTracking()
                .Where(e => e.EventId == id)
                .Select(e => new { e.EventId, e.Name })
                .SingleOrDefaultAsync();
            if (eventInfo == null) return NotFound();

            var guests = await _context.Guests.AsNoTracking()
                .Where(g => g.Senior!.EventId == id)
                .Select(g => new
                {
                    g.GuestId,
                    GuestName = g.Name,
                    g.PhoneNumber,
                    g.NormalizedPhone,
                    g.SeniorId,
                    SeniorName = g.Senior!.Name,
                    g.IsAttended,
                    g.AttendanceTime
                })
                .ToListAsync();

            var groups = guests
                .Select(g => new
                {
                    Guest = g,
                    Phone = PhoneNumberNormalizer.NormalizeForCheckIn(g.NormalizedPhone ?? g.PhoneNumber)
                })
                .Where(x => !string.IsNullOrEmpty(x.Phone))
                .GroupBy(x => x.Phone!)
                .Where(group => group.Count() > 1)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key)
                .Select(group => new DuplicateGuestPhoneGroup
                {
                    NormalizedPhone = group.Key,
                    Guests = group
                        .OrderBy(x => x.Guest.SeniorName)
                        .ThenBy(x => x.Guest.GuestName)
                        .Select(x => new DuplicateGuestPhoneItem
                        {
                            GuestId = x.Guest.GuestId,
                            GuestName = x.Guest.GuestName,
                            SeniorId = x.Guest.SeniorId,
                            SeniorName = x.Guest.SeniorName,
                            IsAttended = x.Guest.IsAttended,
                            AttendanceTime = x.Guest.AttendanceTime
                        })
                        .ToList()
                })
                .ToList();

            return View(new DuplicateGuestPhonesViewModel
            {
                EventId = eventInfo.EventId,
                EventName = eventInfo.Name,
                Groups = groups
            });
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Readiness(int id)
        {
            var eventInfo = await _context.Events.AsNoTracking()
                .Where(e => e.EventId == id)
                .Select(e => new { e.EventId, e.Name, e.IsActive })
                .SingleOrDefaultAsync();
            if (eventInfo == null) return NotFound();

            var guests = await _context.Guests.AsNoTracking()
                .Where(g => g.Senior!.EventId == id)
                .Select(g => new
                {
                    g.GuestId,
                    GuestName = g.Name,
                    g.PhoneNumber,
                    g.NormalizedPhone,
                    g.TicketToken,
                    g.SeniorId,
                    SeniorName = g.Senior!.Name
                })
                .ToListAsync();

            var phones = guests
                .Select(g => PhoneNumberNormalizer.NormalizeForCheckIn(g.NormalizedPhone ?? g.PhoneNumber))
                .Where(phone => !string.IsNullOrEmpty(phone))
                .ToList();
            var duplicateGroups = phones.GroupBy(phone => phone!).Where(group => group.Count() > 1).ToList();
            var missingPhones = guests
                .Where(g => string.IsNullOrEmpty(PhoneNumberNormalizer.NormalizeForCheckIn(g.NormalizedPhone ?? g.PhoneNumber)))
                .OrderBy(g => g.SeniorName)
                .ThenBy(g => g.GuestName)
                .Select(g => new EventReadinessGuestItem
                {
                    GuestId = g.GuestId,
                    GuestName = g.GuestName,
                    SeniorId = g.SeniorId,
                    SeniorName = g.SeniorName
                })
                .ToList();
            var missingTokens = guests.Count(g => string.IsNullOrWhiteSpace(g.TicketToken));

            return View(new EventReadinessViewModel
            {
                EventId = eventInfo.EventId,
                EventName = eventInfo.Name,
                IsActive = eventInfo.IsActive,
                TotalGuests = guests.Count,
                ReadyTickets = guests.Count - missingTokens,
                MissingTicketTokens = missingTokens,
                GuestsWithoutPhones = missingPhones.Count,
                DuplicatePhoneNumbers = duplicateGroups.Count,
                GuestsAffectedByDuplicatePhones = duplicateGroups.Sum(group => group.Count()),
                GuestsMissingPhones = missingPhones
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GenerateMissingGuestTokens(int id)
        {
            if (!await _context.Events.AsNoTracking().AnyAsync(e => e.EventId == id))
                return NotFound();

            var guests = await _context.Guests
                .Where(g => g.Senior!.EventId == id && (g.TicketToken == null || g.TicketToken == string.Empty))
                .ToListAsync();

            foreach (var guest in guests)
                guest.TicketToken = Guid.NewGuid().ToString("N");

            await _context.SaveChangesAsync();
            await _auditService.LogAsync(
                "Update",
                "Event",
                id.ToString(),
                $"Generated {guests.Count} missing guest ticket token(s)");

            TempData["SuccessMessage"] = guests.Count == 0
                ? "All guest tickets were already ready."
                : $"Generated {guests.Count} missing ticket(s).";
            return RedirectToAction(nameof(Readiness), new { id });
        }

        // GET: Events/Create
        [Authorize(Roles = "Admin")]
        public IActionResult Create()
        {
            return View();
        }

        // POST: Events/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([Bind("EventId,Name,Date,Location,IsActive,PrimaryColor,SecondaryColor,LogoFile")] Event @event)
        {
            if (ModelState.IsValid)
            {
                // Handle Logo Upload
                if (@event.LogoFile != null && @event.LogoFile.Length > 0)
                {
                    var logoPath = await SaveLogoAsync(@event.LogoFile);
                    if (logoPath == null)
                    {
                        ModelState.AddModelError(nameof(Event.LogoFile), "Upload a PNG, JPG, JPEG, or WEBP image up to 5 MB.");
                        return View(@event);
                    }
                    @event.LogoPath = logoPath;
                }

                _context.Add(@event);
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("Create", "Event", @event.EventId.ToString(), $"Created event '{@event.Name}'");
                return RedirectToAction(nameof(Index));
            }
            return View(@event);
        }

        // GET: Events/Edit/5
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var @event = await _context.Events.FindAsync(id);
            if (@event == null) return NotFound();
            return View(@event);
        }

        // POST: Events/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(int id, [Bind("EventId,Name,Date,Location,IsActive,PrimaryColor,SecondaryColor,LogoFile")] Event @event)
        {
            if (id != @event.EventId) return NotFound();

            if (ModelState.IsValid)
            {
                try
                {
                    var eventToUpdate = await _context.Events.FirstOrDefaultAsync(e => e.EventId == id);
                    if (eventToUpdate == null) return NotFound();

                    if (@event.LogoFile != null && @event.LogoFile.Length > 0)
                    {
                        var logoPath = await SaveLogoAsync(@event.LogoFile);
                        if (logoPath == null)
                        {
                            ModelState.AddModelError(nameof(Event.LogoFile), "Upload a PNG, JPG, JPEG, or WEBP image up to 5 MB.");
                            return View(@event);
                        }
                        eventToUpdate.LogoPath = logoPath;
                    }

                    eventToUpdate.Name = @event.Name;
                    eventToUpdate.Date = @event.Date;
                    eventToUpdate.Location = @event.Location;
                    eventToUpdate.IsActive = @event.IsActive;
                    eventToUpdate.PrimaryColor = @event.PrimaryColor;
                    eventToUpdate.SecondaryColor = @event.SecondaryColor;
                    await _context.SaveChangesAsync();
                    await _auditService.LogAsync("Update", "Event", @event.EventId.ToString(), $"Updated event '{@event.Name}'");
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!EventExists(@event.EventId)) return NotFound();
                    else throw;
                }
                return RedirectToAction(nameof(Index));
            }
            return View(@event);
        }

        // POST: Events/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var @event = await _context.Events
                .Include(e => e.Seniors)
                    .ThenInclude(s => s.Guests)
                .FirstOrDefaultAsync(e => e.EventId == id);
            
            if (@event != null)
            {
                await _context.GuestPhoneCheckIns.Where(c => c.EventId == id).ExecuteDeleteAsync();
                // First, delete all guests for each senior
                foreach (var senior in @event.Seniors)
                {
                    _context.Guests.RemoveRange(senior.Guests);
                }
                
                // Then, delete all seniors
                _context.Seniors.RemoveRange(@event.Seniors);
                
                // Finally, delete the event
                _context.Events.Remove(@event);
                
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("Delete", "Event", id.ToString(), $"Deleted event '{@event.Name}' with {@event.Seniors.Count} seniors");
            }
            return RedirectToAction(nameof(Index));
        }
        
        // POST: Events/MigrateLegacy
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> MigrateLegacy()
        {
            // Find or Create "Legacy Event"
            var legacyEvent = await _context.Events.FirstOrDefaultAsync(e => e.Name == "Legacy Data");
            if (legacyEvent == null)
            {
                legacyEvent = new Event 
                { 
                    Name = "Legacy Data", 
                    Date = DateTime.Now, 
                    Location = "Migrated",
                    IsActive = true
                };
                _context.Events.Add(legacyEvent);
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("Create", "Event", legacyEvent.EventId.ToString(), "Auto-created Legacy Data event");
            }

            // Move duplicate seniors
            var seniors = await _context.Seniors.Where(s => s.EventId == null).ToListAsync();
            foreach (var s in seniors)
            {
                s.EventId = legacyEvent.EventId;
            }
            await _context.SaveChangesAsync();
            
            return RedirectToAction(nameof(Index));
        }

        // POST: Events/ClearData/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ClearData(int id)
        {
            var @event = await _context.Events
                .Include(e => e.Seniors)
                .ThenInclude(s => s.Guests)
                .FirstOrDefaultAsync(e => e.EventId == id);

            if (@event == null) return NotFound();

            await _context.GuestPhoneCheckIns.Where(c => c.EventId == id).ExecuteDeleteAsync();

            // Delete guests first
            foreach (var senior in @event.Seniors)
            {
                _context.Guests.RemoveRange(senior.Guests);
            }
            
            // Delete seniors
            _context.Seniors.RemoveRange(@event.Seniors);
            
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Delete", "EventData", id.ToString(), "Cleared all seniors and guests from event");

            TempData["SuccessMessage"] = "Event data cleared successfully. You can now re-import.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // GET: Events/Rollback/5
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Rollback(int id)
        {
            var @event = await _context.Events
                .Include(e => e.Seniors)
                .ThenInclude(s => s.Guests)
                .FirstOrDefaultAsync(e => e.EventId == id);

            if (@event == null) return NotFound();

            // Order by SeniorId DESC (Newest First)
            var viewModel = new RollbackViewModel
            {
                EventId = @event.EventId,
                EventName = @event.Name,
                Seniors = @event.Seniors.OrderByDescending(s => s.SeniorId).Select(s => new SeniorRollbackItem
                {
                    SeniorId = s.SeniorId,
                    Name = s.Name,
                    PhoneNumber = s.PhoneNumber,
                    GuestsCount = s.Guests.Count,
                    IsSelected = false
                }).ToList()
            };

            return View(viewModel);
        }

        // POST: Events/Rollback
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RollbackConfirmed(RollbackViewModel model)
        {
            var selectedIds = model.Seniors.Where(s => s.IsSelected).Select(s => s.SeniorId).ToList();

            if (selectedIds.Any())
            {
                await _context.GuestPhoneCheckIns
                    .Where(c => c.EventId == model.EventId && selectedIds.Contains(c.SeniorId))
                    .ExecuteDeleteAsync();
                var seniorsToDelete = await _context.Seniors
                    .Include(s => s.Guests)
                    .Where(s => selectedIds.Contains(s.SeniorId))
                    .ToListAsync();

                // Delete associated guests first
                foreach (var senior in seniorsToDelete)
                {
                    _context.Guests.RemoveRange(senior.Guests);
                }

                _context.Seniors.RemoveRange(seniorsToDelete);
                await _context.SaveChangesAsync();
                
                await _auditService.LogAsync("Delete", "BatchRollback", model.EventId.ToString(), $"Deleted {selectedIds.Count} seniors via rollback");
                TempData["SuccessMessage"] = $"Successfully deleted {selectedIds.Count} seniors.";
            }

            return RedirectToAction(nameof(Details), new { id = model.EventId });
        }

        private bool EventExists(int id)
        {
            return _context.Events.Any(e => e.EventId == id);
        }

        // GET: Events/AttendanceList/5
        [Authorize(Roles = "Admin,User")]
        public async Task<IActionResult> AttendanceList(int id)
        {
            var @event = await _context.Events
                .Include(e => e.Seniors)
                .ThenInclude(s => s.Guests)
                .FirstOrDefaultAsync(e => e.EventId == id);

            if (@event == null) return NotFound();
            if (!User.IsInRole("Admin") && !@event.IsActive) return Forbid();

            var attendedGuests = @event.Seniors
                .SelectMany(s => s.Guests)
                .Where(g => g.IsAttended)
                .OrderByDescending(g => g.AttendanceTime) // Newest first
                .Select(g => new GuestSearchResult 
                {
                    GuestId = g.GuestId,
                    Name = g.Name,
                    SeniorName = g.Senior?.Name ?? "Unknown",
                    SeniorId = g.SeniorId,
                    AttendanceTime = g.AttendanceTime,
                    PhoneNumber = g.PhoneNumber
                })
                .ToList();

            var attendedGuestIds = attendedGuests.Select(g => g.GuestId).ToList();
            var latestCheckIns = await _context.ScannerActivityLogs.AsNoTracking()
                .Where(log => log.EventId == id
                    && log.Status == "success"
                    && log.GuestId.HasValue
                    && attendedGuestIds.Contains(log.GuestId.Value))
                .OrderByDescending(log => log.ScannedAtUtc)
                .ToListAsync();
            var latestCheckInByGuest = latestCheckIns
                .GroupBy(log => log.GuestId!.Value)
                .ToDictionary(group => group.Key, group => group.First());

            foreach (var guest in attendedGuests)
            {
                if (latestCheckInByGuest.TryGetValue(guest.GuestId, out var checkInLog))
                {
                    guest.CheckedInByUsername = checkInLog.ScannedByUsername;
                    guest.CheckInSource = checkInLog.Source;
                }
            }

            // Older check-ins predate ScannerActivityLogs, but the existing audit log
            // can still identify the operator for most of them.
            var guestsWithoutOperator = attendedGuests
                .Where(g => string.IsNullOrWhiteSpace(g.CheckedInByUsername))
                .Select(g => g.GuestId.ToString(CultureInfo.InvariantCulture))
                .ToList();
            if (guestsWithoutOperator.Count > 0)
            {
                var olderAuditEntries = await _context.AuditLogs.AsNoTracking()
                    .Where(log => log.EntityName == "Guest"
                        && log.Action == "Mark"
                        && guestsWithoutOperator.Contains(log.EntityId))
                    .OrderByDescending(log => log.Timestamp)
                    .ToListAsync();
                var latestAuditByGuest = olderAuditEntries
                    .GroupBy(log => log.EntityId)
                    .ToDictionary(group => group.Key, group => group.First());

                foreach (var guest in attendedGuests.Where(g => string.IsNullOrWhiteSpace(g.CheckedInByUsername)))
                {
                    var guestIdText = guest.GuestId.ToString(CultureInfo.InvariantCulture);
                    if (latestAuditByGuest.TryGetValue(guestIdText, out var auditLog))
                    {
                        guest.CheckedInByUsername = auditLog.Username;
                        guest.CheckInSource = auditLog.Details.Contains("Scanner", StringComparison.OrdinalIgnoreCase)
                            ? "QR Scanner"
                            : "Attendance Management";
                    }
                }
            }

            ViewBag.EventName = @event.Name;
            ViewBag.EventId = @event.EventId;

            return View(attendedGuests);
        }

        // GET: Events/ShareLinks/5
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ShareLinks(int id)
        {
            var @event = await _context.Events
                .Include(e => e.Seniors)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.EventId == id);
            
            if (@event == null) return NotFound();

            ViewBag.BaseUrl = $"{Request.Scheme}://{Request.Host}";
            return View(@event);
        }

        // POST: Events/GenerateTokens/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GenerateTokens(int id)
        {
            var seniors = await _context.Seniors
                .Where(s => s.EventId == id)
                .ToListAsync();

            foreach (var senior in seniors)
            {
                if (string.IsNullOrEmpty(senior.ShareToken))
                {
                    senior.ShareToken = Guid.NewGuid().ToString("N").Substring(0, 10);
                }
            }

            await _context.SaveChangesAsync();
            await _auditService.LogAsync("GenerateTokens", "Event", id.ToString(), $"Generated share tokens for {seniors.Count} seniors");

            return RedirectToAction(nameof(ShareLinks), new { id });
        }

        // GET: Events/TicketSettings/5
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TicketSettings(int? id)
        {
            if (id == null) return NotFound();

            var @event = await _context.Events.FindAsync(id);
            if (@event == null) return NotFound();

            return View(@event);
        }

        // POST: Events/TicketSettings/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TicketSettings(int id, [Bind("EventId,TicketTitle,TicketDateDisplay,TicketLocationDisplay,TicketTimeDisplay,TicketMapUrl,TicketVisualMessage,WhatsAppMessage,LinkDescription")] Event eventSettings)
        {
            if (id != eventSettings.EventId) return NotFound();

            var eventToUpdate = await _context.Events.FindAsync(id);
            if (eventToUpdate == null) return NotFound();

            // validation workaround
            ModelState.Remove("Name");
            ModelState.Remove("Date");
            ModelState.Remove("Location");

            if (ModelState.IsValid)
            {
                // Sync all fields
                eventToUpdate.TicketTitle = eventSettings.TicketTitle;
                eventToUpdate.TicketDateDisplay = eventSettings.TicketDateDisplay;
                eventToUpdate.TicketLocationDisplay = eventSettings.TicketLocationDisplay;
                eventToUpdate.TicketTimeDisplay = eventSettings.TicketTimeDisplay;
                eventToUpdate.TicketMapUrl = eventSettings.TicketMapUrl;
                eventToUpdate.TicketVisualMessage = eventSettings.TicketVisualMessage;
                eventToUpdate.WhatsAppMessage = eventSettings.WhatsAppMessage;
                eventToUpdate.LinkDescription = eventSettings.LinkDescription;

                try
                {
                    _context.Update(eventToUpdate);
                    await _context.SaveChangesAsync();
                    await _auditService.LogAsync("Update", "Event", id.ToString(), "Updated ticket customization settings");
                    TempData["SuccessMessage"] = "Ticket settings updated successfully!";
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!EventExists(eventToUpdate.EventId)) return NotFound();
                    else throw;
                }
                return RedirectToAction(nameof(TicketSettings), new { id });
            }
            return View(eventToUpdate);
        }

        [Authorize(Roles = "Admin")]
        public IActionResult Import(int eventId)
        {
            var evt = _context.Events.Find(eventId);
            if (evt == null) return NotFound();
            ViewBag.EventName = evt.Name;
            ViewBag.EventId = eventId;
            return View();
        }

        [Authorize(Roles = "Admin")]
        public IActionResult DownloadTemplate()
        {
            // Simple CSV template still available
            var csv = "Name,PhoneNumber\nJohn Doe,01012345678";
            var bytes = Encoding.UTF8.GetBytes(csv);
            return File(bytes, "text/csv", "Seniors_Template.csv");
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DownloadCurrentSeniors(int eventId)
        {
            var evt = await _context.Events.AsNoTracking().FirstOrDefaultAsync(e => e.EventId == eventId);
            if (evt == null) return NotFound();

            var seniors = await _context.Seniors
                .AsNoTracking()
                .Where(s => s.EventId == eventId)
                .OrderBy(s => s.SeniorId)
                .Select(s => new { s.SeniorId, s.Name, s.PhoneNumber })
                .ToListAsync();

            var csv = new StringBuilder();
            csv.AppendLine("System_Senior_ID,Senior_Name,Senior_Phone,Import_Reference");
            foreach (var senior in seniors)
            {
                csv.AppendLine(string.Join(",",
                    CsvCell(senior.SeniorId.ToString(CultureInfo.InvariantCulture)),
                    CsvCell(senior.Name),
                    CsvCell(senior.PhoneNumber),
                    CsvCell($"EXISTING-{senior.SeniorId}")));
            }

            var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            var safeEventName = string.Concat(evt.Name.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));
            if (string.IsNullOrWhiteSpace(safeEventName)) safeEventName = $"Event-{eventId}";
            return File(content, "text/csv; charset=utf-8", $"{safeEventName}-Current-Seniors.csv");
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Import(int eventId, IFormFile file)
        {
            if (file == null || file.Length == 0)
            {
                ModelState.AddModelError("", "Please upload a valid file.");
                return Import(eventId);
            }

            var evt = await _context.Events.FindAsync(eventId);
            if (evt == null) return NotFound();

            int seniorsCount = 0;
            int guestsCount = 0;
            var errors = new List<string>();

            // Ensure we can read modern Excel formats
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            try
            {
                // 1. SIMPLE CSV MODE (Matches the template)
                if (file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    using var sreader = new StreamReader(file.OpenReadStream());
                    var header = await sreader.ReadLineAsync(); // Skip header
                    
                    while (!sreader.EndOfStream)
                    {
                        var line = await sreader.ReadLineAsync();
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        
                        // Parse CSV (Simple split, assumes no commas in names for now or standard quote handling needed for better robust csv)
                        // For simple Names/Phones, split is likely fine.
                        var parts = line.Split(',');
                        if (parts.Length < 1) continue;
                        
                        var name = parts[0].Trim();
                        // Handle potential quotes
                        name = name.Replace("\"", "");
                        
                        var phone = parts.Length > 1 ? parts[1].Trim() : null;

                        if (!string.IsNullOrEmpty(name))
                        {
                             var senior = new Senior 
                             { 
                                 Name = name, 
                                 PhoneNumber = formatPhone(phone), 
                                 EventId = eventId, 
                                 NumberOfGuests = 0 
                             };
                             _context.Seniors.Add(senior);
                             seniorsCount++;
                        }
                    }
                    await _context.SaveChangesAsync();
                }
                // 2. ADVANCED EXCEL MODE (2 Sheets)
                else
                {
                    using var stream = file.OpenReadStream();
                    using var reader = ExcelDataReader.ExcelReaderFactory.CreateReader(stream);
                    var result = reader.AsDataSet();

                    if (result.Tables.Count < 2)
                    {
                        ModelState.AddModelError("", "Excel file must have at least 2 sheets (Seniors, Guests).");
                        return Import(eventId);
                    }

                    var seniorsTable = result.Tables[0];
                    var guestsTable = result.Tables[1];
                    var newSeniorMap = new Dictionary<string, Senior>(StringComparer.OrdinalIgnoreCase);
                    var existingSeniors = await _context.Seniors
                        .Where(s => s.EventId == eventId)
                        .ToDictionaryAsync(s => s.SeniorId);

                    await using var transaction = await _context.Database.BeginTransactionAsync();

                    // Sheet 1 contains new seniors only. Recommended references: NEW-1, NEW-2, ...
                    for (int i = 1; i < seniorsTable.Rows.Count; i++)
                    {
                        var row = seniorsTable.Rows[i];
                        var importReference = CellText(row[0]);
                        var name = CellText(row[1]);
                        var phone = formatPhone(CellText(row[2]));

                        if (string.IsNullOrEmpty(importReference) || string.IsNullOrEmpty(name)) continue;

                        if (importReference.StartsWith("EXISTING-", StringComparison.OrdinalIgnoreCase))
                        {
                            errors.Add($"Senior row {i + 1}: use EXISTING references in the Guests sheet only.");
                            continue;
                        }

                        if (newSeniorMap.ContainsKey(importReference))
                        {
                            errors.Add($"Senior row {i + 1}: duplicate reference {importReference}.");
                            continue;
                        }

                        var senior = new Senior
                        {
                            Name = name,
                            PhoneNumber = phone,
                            EventId = eventId,
                            NumberOfGuests = 0
                        };

                        newSeniorMap.Add(importReference, senior);
                        _context.Seniors.Add(senior);
                        seniorsCount++;
                    }

                    // Generate database IDs for new seniors before linking their guests.
                    await _context.SaveChangesAsync();

                    // Sheet 2 accepts NEW-x references and EXISTING-<real system ID> references.
                    for (int i = 1; i < guestsTable.Rows.Count; i++)
                    {
                        var row = guestsTable.Rows[i];
                        var guestName = CellText(row[1]);
                        var guestPhone = formatPhone(CellText(row[2]));
                        var seniorReference = CellText(row[3]);

                        if (string.IsNullOrEmpty(guestName) || string.IsNullOrEmpty(seniorReference)) continue;

                        Senior? parentSenior = null;
                        if (newSeniorMap.TryGetValue(seniorReference, out var newSenior))
                        {
                            parentSenior = newSenior;
                        }
                        else if (TryParseExistingSeniorReference(seniorReference, out var existingSeniorId))
                        {
                            existingSeniors.TryGetValue(existingSeniorId, out parentSenior);
                        }

                        if (parentSenior == null)
                        {
                            errors.Add($"Guest row {i + 1}: {guestName} has unknown senior reference {seniorReference}.");
                            continue;
                        }

                        _context.Guests.Add(new Guest
                        {
                            Name = guestName,
                            PhoneNumber = guestPhone,
                            NormalizedPhone = guestPhone,
                            SeniorId = parentSenior.SeniorId,
                            IsAttended = false
                        });
                        parentSenior.NumberOfGuests++;
                        guestsCount++;
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                } // End Excel Mode Logic

                await _auditService.LogAsync("Import", "Seniors/Guests", eventId.ToString(), $"Imported {seniorsCount} seniors and {guestsCount} guests into Event ID {eventId}");
                
                TempData["ImportMessage"] = $"Imported {seniorsCount} seniors and {guestsCount} guests successfully.";
                if (errors.Any())
                {
                    TempData["ImportErrors"] = string.Join("; ", errors.Take(10));
                }
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Error processing file: {ex.Message}");
                return Import(eventId);
            }

            return RedirectToAction("Details", new { id = eventId });
        }

        private string? formatPhone(string? phone)
        {
            return PhoneNumberNormalizer.NormalizeForCheckIn(phone);
        }

        private static string? CellText(object? value)
        {
            if (value == null || value == DBNull.Value) return null;
            return value switch
            {
                double number when Math.Truncate(number) == number => number.ToString("0", CultureInfo.InvariantCulture),
                float number when MathF.Truncate(number) == number => number.ToString("0", CultureInfo.InvariantCulture),
                decimal number when decimal.Truncate(number) == number => number.ToString("0", CultureInfo.InvariantCulture),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim()
            };
        }

        private static bool TryParseExistingSeniorReference(string reference, out int seniorId)
        {
            seniorId = 0;
            const string prefix = "EXISTING-";
            if (!reference.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            return int.TryParse(reference[prefix.Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seniorId)
                && seniorId > 0;
        }

        private static string CsvCell(string? value)
        {
            value ??= string.Empty;
            if (value.Length > 0 && "=+-@".Contains(value[0])) value = "'" + value;
            return '"' + value.Replace("\"", "\"\"") + '"';
        }

        private async Task<string?> SaveLogoAsync(IFormFile file)
        {
            const long maxBytes = 5 * 1024 * 1024;
            var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { ".png", ".jpg", ".jpeg", ".webp" };
            var extension = Path.GetExtension(Path.GetFileName(file.FileName));
            if (file.Length <= 0 || file.Length > maxBytes || !allowedExtensions.Contains(extension))
                return null;

            var uploadsFolder = _environment.IsDevelopment()
                ? Path.Combine(_environment.WebRootPath, "images", "events")
                : Path.Combine("/data", "uploads", "events");
            Directory.CreateDirectory(uploadsFolder);
            var generatedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
            var filePath = Path.Combine(uploadsFolder, generatedName);
            await using var fileStream = new FileStream(filePath, FileMode.CreateNew);
            await file.CopyToAsync(fileStream);
            return "/images/events/" + generatedName;
        }
    }

    public class RollbackViewModel
    {
        public int EventId { get; set; }
        public string EventName { get; set; } = string.Empty;
        public List<SeniorRollbackItem> Seniors { get; set; } = new List<SeniorRollbackItem>();
    }

    public class SeniorRollbackItem
    {
        public int SeniorId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public int GuestsCount { get; set; }
        public bool IsSelected { get; set; }
    }
}
