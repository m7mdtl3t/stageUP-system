using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Controllers;

[Authorize(Roles = "Admin,FoodTruck")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class FoodTruckController(ApplicationDbContext db) : Controller
{
    [Authorize(Roles = "FoodTruck")]
    public async Task<IActionResult> Workstation()
    {
        var eventId = await AccessibleEvents().Select(e => (int?)e.EventId).SingleOrDefaultAsync();
        return eventId.HasValue ? RedirectToAction(nameof(Index), new { eventId }) : View();
    }

    public async Task<IActionResult> Index(int eventId, int? orderNumber)
    {
        var evt = await AccessibleEvents().AsNoTracking().SingleOrDefaultAsync(e => e.EventId == eventId);
        if (evt == null) return NotFound();

        var questions = await db.PollQuestions.AsNoTracking()
            .Where(q => q.Poll.EventId == eventId)
            .OrderBy(q => q.Poll.Title).ThenBy(q => q.SortOrder)
            .Select(q => new FoodTruckQuestion(q.Id, q.Poll.Title + " · " + q.Text)).ToArrayAsync();
        var question = await MealQuestion(evt);
        var mealOptions = question?.Options.OrderBy(o => o.SortOrder).ToArray() ?? [];
        var meals = await MealChoices(question);
        var seniors = await db.Seniors.AsNoTracking().Where(s => s.EventId == eventId)
            .OrderBy(s => s.Name).ThenBy(s => s.SeniorId).ToArrayAsync();
        var deliveries = await db.FoodTruckDeliveries.AsNoTracking()
            .Where(d => d.EventId == eventId).OrderByDescending(d => d.DeliveredAtUtc).ToArrayAsync();
        var activeDeliveries = deliveries.Where(d => d.VoidedAtUtc == null).ToDictionary(d => d.SeniorId);
        var menu = await db.FoodTruckMenuItems.AsNoTracking().Where(m => m.EventId == eventId)
            .OrderBy(m => m.Name).ToArrayAsync();
        var orders = await db.FoodTruckOrders.AsNoTracking().Where(o => o.EventId == eventId)
            .OrderByDescending(o => o.Number).ToArrayAsync();

        var sharedPhones = seniors.GroupBy(s => PhoneNumberNormalizer.Normalize(s.PhoneNumber))
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        foreach (var phone in sharedPhones)
            meals.Remove(phone);

        var visible = new List<FoodTruckSenior>();
        var hidden = new List<FoodTruckSenior>();
        foreach (var senior in seniors)
        {
            var entry = new FoodTruckSenior(senior.SeniorId, senior.Name,
                meals.GetValueOrDefault(PhoneNumberNormalizer.Normalize(senior.PhoneNumber)),
                activeDeliveries.GetValueOrDefault(senior.SeniorId), senior.FoodTruckExcludedEventId == eventId);
            if (entry.IsManuallyExcluded || (evt.FoodTruckVotersOnly && entry.Meal == null))
            {
                if (User.IsInRole("Admin")) hidden.Add(entry);
            }
            else
            {
                visible.Add(entry);
            }
        }

        return View(new FoodTruckViewModel(evt, questions, mealOptions, visible.ToArray(), menu, orders,
            orders.FirstOrDefault(o => o.Number == orderNumber), deliveries.Where(d => d.VoidedAtUtc != null).ToArray(),
            hidden.ToArray()));
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetMealQuestion(int eventId, int? questionId)
    {
        if (!ModelState.IsValid) return BadRequest();
        if (questionId.HasValue && !await db.PollQuestions.AnyAsync(q => q.Id == questionId && q.Poll.EventId == eventId))
            return BadRequest();
        await AccessibleEvents().Where(e => e.EventId == eventId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FoodTruckMealQuestionId, questionId));
        return Back(eventId, "Meal source saved.");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetVotersOnly(int eventId, bool votersOnly)
    {
        if (!ModelState.IsValid) return BadRequest();
        var updated = await db.Events.Where(e => e.EventId == eventId && (!votersOnly ||
            db.PollQuestions.Any(q => q.Id == e.FoodTruckMealQuestionId && q.Poll.EventId == e.EventId)))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FoodTruckVotersOnly, votersOnly));
        return Back(eventId, updated == 0 ? "اربط سؤال الوجبات الأول." :
            votersOnly ? "القائمة بتعرض اللي اختاروا وجبة فقط." : "القائمة بتعرض كل الأسماء المتاحة.");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetSeniorExcluded(int eventId, int seniorId, bool excluded)
    {
        if (!ModelState.IsValid) return BadRequest();
        int? excludedEventId = excluded ? eventId : null;
        var updated = await db.Seniors.Where(s => s.SeniorId == seniorId && s.EventId == eventId)
            .ExecuteUpdateAsync(s => s.SetProperty(s => s.FoodTruckExcludedEventId, excludedEventId));
        if (updated == 0) return NotFound();
        return Back(eventId, excluded ? "تم استبعاد الاسم من قائمة التسليم." : "تم إلغاء الاستبعاد اليدوي.");
    }

    [HttpPost]
    public async Task<IActionResult> DeliverMeal(int eventId, int seniorId, int? optionId)
    {
        if (!ModelState.IsValid) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var evt = await AccessibleEvents().AsNoTracking().SingleOrDefaultAsync(e => e.EventId == eventId);
        if (evt == null) return NotFound();
        var senior = await db.Seniors.AsNoTracking().SingleOrDefaultAsync(s => s.EventId == eventId && s.SeniorId == seniorId);
        if (senior == null) return NotFound();
        if (senior.FoodTruckExcludedEventId == eventId) return Back(eventId, "الاسم مستبعد من قائمة التسليم.");

        if (await db.FoodTruckDeliveries.AnyAsync(d => d.EventId == eventId && d.SeniorId == seniorId && d.VoidedAtUtc == null))
            return Back(eventId, "This senior has already received a meal.");

        var question = await MealQuestion(evt);
        var phone = PhoneNumberNormalizer.Normalize(senior.PhoneNumber);
        var sharesNumber = phone.Length > 0 && (await db.Seniors.AsNoTracking()
            .Where(s => s.EventId == eventId && s.SeniorId != seniorId).Select(s => s.PhoneNumber).ToListAsync())
            .Any(other => PhoneNumberNormalizer.Normalize(other) == phone);
        var requested = sharesNumber ? null : (await MealChoices(question)).GetValueOrDefault(phone);
        if (evt.FoodTruckVotersOnly && requested == null)
            return Back(eventId, "مفيش اختيار وجبة مرتبط بالاسم ده.");
        var delivered = optionId.HasValue
            ? question?.Options.FirstOrDefault(o => o.Id == optionId.Value)?.Text
            : requested;
        if (delivered == null) return Back(eventId, "Select a meal to confirm delivery.");

        db.FoodTruckDeliveries.Add(new FoodTruckDelivery
        {
            EventId = eventId, SeniorId = seniorId, SeniorName = senior.Name, RequestedMeal = requested,
            DeliveredMeal = delivered, DeliveredAtUtc = DateTime.UtcNow, DeliveredBy = Actor
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Back(eventId, $"Meal delivered to {senior.Name}.");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> VoidMeal(int eventId, int deliveryId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
            return Back(eventId, "Enter a reason of up to 250 characters.");
        var now = DateTime.UtcNow;
        var actor = Actor;
        var updated = await db.FoodTruckDeliveries
            .Where(d => d.Id == deliveryId && d.EventId == eventId && d.VoidedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.VoidedAtUtc, now)
                .SetProperty(d => d.VoidedBy, actor).SetProperty(d => d.VoidReason, reason.Trim()));
        return Back(eventId, updated == 1 ? "Meal delivery voided." : "Delivery already voided or unavailable.");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveMenuItem(int eventId, int? itemId, string? standardName, string? name, decimal price, IFormFile? image)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100 ||
            price is <= 0 or > 100000 || decimal.Round(price, 2) != price)
            return Back(eventId, "Enter an item name and a valid EGP price.", "sales");

        byte[]? imageBytes = null;
        string? imageType = null;
        if (image != null)
        {
            if (image.Length is <= 0 or > 2_000_000)
                return Back(eventId, "Choose an image under 2 MB.", "sales");
            await using var stream = new MemoryStream();
            await image.CopyToAsync(stream, HttpContext.RequestAborted);
            imageBytes = stream.ToArray();
            imageType = GetImageType(imageBytes);
            if (imageType == null)
                return Back(eventId, "Choose a PNG, JPEG or WebP image.", "sales");
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await AccessibleEvents().AnyAsync(e => e.EventId == eventId)) return NotFound();
        var item = await ResolveMenuItem(eventId, itemId, standardName);
        if (item == null || item.IsDeleted) return NotFound();

        item.Name = name.Trim();
        item.PricePiasters = (int)(price * 100);
        if (item.Id == 0) db.FoodTruckMenuItems.Add(item);
        if (imageBytes != null)
        {
            var stored = item.Id == 0 ? null : await db.FoodTruckMenuImages.FindAsync(item.Id);
            if (stored == null)
            {
                stored = new FoodTruckMenuImage { MenuItem = item };
                db.FoodTruckMenuImages.Add(stored);
            }
            stored.Data = imageBytes;
            stored.ContentType = imageType!;
            item.HasImage = true;
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Back(eventId, "Menu item saved.", "sales");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteMenuItem(int eventId, int? itemId, string? standardName)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await AccessibleEvents().AnyAsync(e => e.EventId == eventId)) return NotFound();
        var item = await ResolveMenuItem(eventId, itemId, standardName);
        if (item == null) return NotFound();

        item.IsDeleted = true;
        item.IsActive = false;
        if (item.Id == 0) db.FoodTruckMenuItems.Add(item);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Back(eventId, "Menu item deleted.", "sales");
    }

    [HttpGet]
    public async Task<IActionResult> MenuImage(int eventId, int itemId)
    {
        var image = await db.FoodTruckMenuImages.AsNoTracking().SingleOrDefaultAsync(i =>
            i.FoodTruckMenuItemId == itemId && i.MenuItem.EventId == eventId && !i.MenuItem.IsDeleted &&
            AccessibleEvents().Any(e => e.EventId == eventId));
        if (image == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(image.Data, image.ContentType);
    }

    private static string? GetImageType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (bytes.StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8))
            return "image/webp";
        return null;
    }

    private async Task<FoodTruckMenuItem?> ResolveMenuItem(int eventId, int? itemId, string? standardName)
    {
        var menu = db.FoodTruckMenuItems.Where(m => m.EventId == eventId);
        if (itemId.HasValue)
            return await menu.SingleOrDefaultAsync(m => m.Id == itemId);

        if (standardName == null || !FoodTruckMenuItem.StandardNames.Contains(standardName))
            return null;

        return await menu.SingleOrDefaultAsync(m => m.StandardName == standardName)
            ?? new FoodTruckMenuItem { EventId = eventId, Name = standardName, StandardName = standardName };
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddMenuItem(int eventId, string? name, decimal price)
    {
        if (!await AccessibleEvents().AnyAsync(e => e.EventId == eventId)) return NotFound();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100 ||
            price is <= 0 or > 100000 || decimal.Round(price, 2) != price)
            return Back(eventId, "Enter an item name and a valid EGP price.", "sales");
        db.FoodTruckMenuItems.Add(new FoodTruckMenuItem { EventId = eventId, Name = name.Trim(), PricePiasters = (int)(price * 100) });
        await db.SaveChangesAsync();
        return Back(eventId, "Menu item added.", "sales");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetMenuItemActive(int eventId, int itemId, bool active)
    {
        await db.FoodTruckMenuItems.Where(m => m.EventId == eventId && m.Id == itemId && !m.IsDeleted)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, active));
        return Back(eventId, "Menu updated.", "sales");
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder(int eventId, Guid requestId, string? customerName,
        Dictionary<int, int> quantities)
    {
        if (!ModelState.IsValid || requestId == Guid.Empty || customerName?.Trim().Length > 100 ||
            quantities.Count == 0 ||
            quantities.Values.Any(q => q is < 0 or > 99))
            return Back(eventId, "Check the customer name and quantities.", "sales");

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await AccessibleEvents().AnyAsync(e => e.EventId == eventId)) return NotFound();
        var existing = await db.FoodTruckOrders.AsNoTracking()
            .SingleOrDefaultAsync(o => o.EventId == eventId && o.RequestId == requestId);
        if (existing != null) return Receipt(eventId, existing.Number);

        var selected = quantities.Where(q => q.Value > 0).ToDictionary();
        var menu = await db.FoodTruckMenuItems.AsNoTracking()
            .Where(m => m.EventId == eventId && m.IsActive && !m.IsDeleted && selected.Keys.Contains(m.Id)).ToArrayAsync();
        if (menu.Length == 0 || menu.Length != selected.Count)
            return Back(eventId, "Select quantities for items currently on sale.", "sales");

        var items = menu.Select(m => new FoodTruckOrderLine(m.Name, m.PricePiasters, selected[m.Id])).ToArray();
        var total = items.Sum(l => (long)l.UnitPricePiasters * l.Quantity);
        if (total > int.MaxValue) return Back(eventId, "Order amount is too large.", "sales");
        var lastNumber = await db.FoodTruckOrders.Where(o => o.EventId == eventId).MaxAsync(o => (int?)o.Number);
        var order = new FoodTruckOrder
        {
            EventId = eventId, Number = (lastNumber ?? 0) + 1, RequestId = requestId, CustomerName = customerName?.Trim(),
            PaymentMethod = "Cash", ItemsJson = JsonSerializer.Serialize(items), TotalPiasters = (int)total,
            OrderedAtUtc = DateTime.UtcNow, OrderedBy = Actor
        };
        db.FoodTruckOrders.Add(order);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Receipt(eventId, order.Number);
    }

    [HttpPost]
    public async Task<IActionResult> MarkReady(int eventId, int orderId)
    {
        var order = AccessibleOrders(eventId, orderId);
        var now = DateTime.UtcNow;
        await order.Where(o => o.ReadyAtUtc == null && o.DeliveredAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ReadyAtUtc, now));
        var number = await order.Select(o => (int?)o.Number).SingleOrDefaultAsync();
        return number.HasValue ? Receipt(eventId, number.Value) : NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> DeliverOrder(int eventId, int orderId)
    {
        var order = AccessibleOrders(eventId, orderId);
        var now = DateTime.UtcNow;
        var actor = Actor;
        var updated = await order.Where(o => o.ReadyAtUtc != null && o.DeliveredAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.DeliveredAtUtc, now).SetProperty(o => o.DeliveredBy, actor));
        var number = await order.Select(o => (int?)o.Number).SingleOrDefaultAsync();
        if (!number.HasValue) return NotFound();
        if (updated == 0) TempData["FoodTruckMessage"] = "This order was already collected or is still being prepared.";
        return Receipt(eventId, number.Value);
    }

    private IQueryable<Event> AccessibleEvents()
    {
        if (User.IsInRole("Admin")) return db.Events;
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return db.Events.Where(e => false);
        return db.Events.Where(e => e.IsActive &&
            db.Users.Any(u => u.Id == userId && u.IsActive && u.Role == "FoodTruck" && u.AssignedEventId == e.EventId));
    }

    private IQueryable<FoodTruckOrder> AccessibleOrders(int eventId, int orderId) =>
        db.FoodTruckOrders.Where(o => o.EventId == eventId && o.Id == orderId &&
            AccessibleEvents().Any(e => e.EventId == o.EventId));

    private Task<PollQuestion?> MealQuestion(Event evt) => db.PollQuestions.AsNoTracking().Include(q => q.Options)
        .SingleOrDefaultAsync(q => q.Id == evt.FoodTruckMealQuestionId && q.Poll.EventId == evt.EventId);

    private async Task<Dictionary<string, string>> MealChoices(PollQuestion? question)
    {
        if (question == null) return new();
        return await db.PollAnswers.AsNoTracking()
            .Where(a => a.PollQuestionId == question.Id && a.Voter.PollId == question.PollId && a.Voter.HasVoted)
            .Select(a => new { Phone = a.Voter.NormalizedPhone, Meal = a.Option.Text })
            .ToDictionaryAsync(a => a.Phone, a => a.Meal);
    }

    private string Actor => User.Identity?.Name ?? "Unknown";
    private RedirectToActionResult Back(int eventId, string message, string tab = "meals")
    {
        TempData["FoodTruckMessage"] = message;
        return RedirectToAction(nameof(Index), new { eventId, tab });
    }

    private RedirectToActionResult Receipt(int eventId, int orderNumber) =>
        RedirectToAction(nameof(Index), new { eventId, tab = "sales", orderNumber });
}
