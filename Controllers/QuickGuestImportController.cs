using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;
using VivuqeQRSystem.Services;

namespace VivuqeQRSystem.Controllers;

[Authorize(Roles = "Admin")]
public sealed class QuickGuestImportController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IAuditService _auditService;

    public QuickGuestImportController(ApplicationDbContext context, IAuditService auditService)
    {
        _context = context;
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int eventId)
    {
        var model = new QuickGuestImportViewModel { EventId = eventId };
        return await LoadEventAsync(model) ? View(model) : NotFound();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(QuickGuestImportViewModel model, string command)
    {
        if (!await LoadEventAsync(model)) return NotFound();

        if (model.SeniorId == null || model.Seniors.All(s => s.Id != model.SeniorId))
            model.Errors.Add("Choose a senior from this event.");

        model.RawText ??= string.Empty;
        if (string.IsNullOrWhiteSpace(model.RawText))
            model.Errors.Add("Paste a guest list first.");
        else if (model.RawText.Length > 100_000)
            model.Errors.Add("The message is too long. Paste up to 100,000 characters at a time.");
        else if (model.RawText.Count(ch => ch == '\n') > 1_000)
            model.Errors.Add("The message has too many lines. Import up to 1,000 lines at a time.");
        else
        {
            model.Rows = QuickGuestListParser.Parse(model.RawText);
            if (model.Rows.Count == 0)
                model.Errors.Add("No guests were found in the message.");
            if (model.Rows.Count > 1_000)
                model.Errors.Add("Import up to 1,000 guests at a time.");
            var missingPhones = model.Rows.Count(row => row.Phone == null && row.Error == null);
            if (missingPhones > 0 && !model.AllowGuestsWithoutPhone)
                model.Errors.Add($"{missingPhones} name(s) have no phone. Add their numbers or explicitly allow guests without phones.");
        }

        model.IsPreview = model.Rows.Count > 0;
        if (model.Errors.Count > 0 || model.Rows.Any(row => row.Error != null))
            return View("Index", model);

        var fingerprint = GetFingerprint(model.EventId, model.SeniorId!.Value, model.AllowGuestsWithoutPhone, model.RawText);
        if (!string.Equals(command, "save", StringComparison.OrdinalIgnoreCase))
        {
            model.PreviewFingerprint = fingerprint;
            return View("Index", model);
        }

        if (!string.Equals(model.PreviewFingerprint, fingerprint, StringComparison.Ordinal))
        {
            model.Errors.Add("The preview is out of date. Preview the list again before adding guests.");
            model.PreviewFingerprint = null;
            return View("Index", model);
        }

        var senior = await _context.Seniors
            .FirstOrDefaultAsync(s => s.SeniorId == model.SeniorId.Value && s.EventId == model.EventId);
        if (senior == null) return NotFound();

        var currentCount = await _context.Guests.CountAsync(g => g.SeniorId == senior.SeniorId);
        var newCount = Math.Max(senior.NumberOfGuests, currentCount + model.Rows.Count);
        if (newCount > 1_000)
        {
            model.Errors.Add("This senior would exceed the 1,000-guest limit.");
            return View("Index", model);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        _context.Guests.AddRange(model.Rows.Select(row => new Guest
        {
            Name = row.Name,
            PhoneNumber = row.Phone,
            NormalizedPhone = row.Phone,
            SeniorId = senior.SeniorId,
            TicketToken = Guid.NewGuid().ToString("N")
        }));
        senior.NumberOfGuests = newCount;
        await _context.SaveChangesAsync();
        await _auditService.LogAsync("Import", "Guests", senior.SeniorId.ToString(),
            $"Added {model.Rows.Count} guests from a pasted list to senior '{senior.Name}' in event {model.EventId}");
        await transaction.CommitAsync();

        TempData["SuccessMessage"] = $"Added {model.Rows.Count} guests to {senior.Name}.";
        return RedirectToAction("Details", "Events", new { id = model.EventId });
    }

    private async Task<bool> LoadEventAsync(QuickGuestImportViewModel model)
    {
        var eventName = await _context.Events.AsNoTracking()
            .Where(e => e.EventId == model.EventId)
            .Select(e => e.Name)
            .FirstOrDefaultAsync();
        if (eventName == null) return false;

        model.EventName = eventName;
        model.Seniors = await _context.Seniors.AsNoTracking()
            .Where(s => s.EventId == model.EventId)
            .OrderBy(s => s.Name)
            .Select(s => new QuickGuestImportSenior { Id = s.SeniorId, Name = s.Name })
            .ToListAsync();
        return true;
    }

    private static string GetFingerprint(int eventId, int seniorId, bool allowGuestsWithoutPhone, string text)
    {
        var bytes = Encoding.UTF8.GetBytes($"{eventId}\n{seniorId}\n{allowGuestsWithoutPhone}\n{text}");
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}
