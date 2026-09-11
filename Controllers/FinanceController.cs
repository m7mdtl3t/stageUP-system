using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Authorization;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;
using VivuqeQRSystem.Services;

namespace VivuqeQRSystem.Controllers
{
    [Authorize]
    public class FinanceController : Controller
    {
        private const int PageSize = 50;
        private const long MaxReceiptBytes = 5 * 1024 * 1024;
        private static readonly HashSet<string> AllowedReceiptExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };

        private readonly ApplicationDbContext _context;
        private readonly IAuditService _auditService;
        private readonly IWebHostEnvironment _environment;

        public FinanceController(
            ApplicationDbContext context,
            IAuditService auditService,
            IWebHostEnvironment environment)
        {
            _context = context;
            _auditService = auditService;
            _environment = environment;
        }

        [Authorize(Policy = AppPermissions.FinanceViewPolicy)]
        public async Task<IActionResult> Index(
            int? eventId,
            string? type,
            DateTime? from,
            DateTime? to,
            string? search,
            int page = 1)
        {
            if (page < 1) page = 1;

            var query = _context.FinanceTransactions
                .AsNoTracking()
                .Include(t => t.Event)
                .Include(t => t.RelatedUser)
                .Include(t => t.RelatedContact)
                .AsQueryable();

            if (eventId.HasValue)
                query = query.Where(t => t.EventId == eventId);
            if (FinanceTransactionTypes.All.Contains(type))
                query = query.Where(t => t.Type == type);
            if (from.HasValue)
                query = query.Where(t => t.TransactionDate >= from.Value.Date);
            if (to.HasValue)
            {
                var exclusiveEnd = to.Value.Date.AddDays(1);
                query = query.Where(t => t.TransactionDate < exclusiveEnd);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(t =>
                    t.Category.Contains(term) ||
                    t.PartyName.Contains(term) ||
                    t.AccountName.Contains(term) ||
                    (t.ReferenceNumber != null && t.ReferenceNumber.Contains(term)) ||
                    (t.Notes != null && t.Notes.Contains(term)));
            }

            var matching = await query.OrderByDescending(t => t.TransactionDate)
                .ThenByDescending(t => t.Id)
                .ToListAsync();
            var active = matching.Where(t => !t.IsCancelled).ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(matching.Count / (double)PageSize));
            if (page > totalPages) page = totalPages;

            var hasFilters = eventId.HasValue || FinanceTransactionTypes.All.Contains(type)
                || from.HasValue || to.HasValue || !string.IsNullOrWhiteSpace(search);
            var allActive = hasFilters
                ? await _context.FinanceTransactions.AsNoTracking()
                    .Include(t => t.Event)
                    .Where(t => !t.IsCancelled)
                    .ToListAsync()
                : active;

            var model = new FinanceDashboardViewModel
            {
                TotalIncome = active.Where(t => FinanceTransactionTypes.IsActualIncome(t.Type)).Sum(t => t.Amount),
                TotalExpenses = active.Where(t => FinanceTransactionTypes.IsActualExpense(t.Type)).Sum(t => t.Amount),
                CashIn = active.Where(t => FinanceTransactionTypes.IsCashIn(t.Type)).Sum(t => t.Amount),
                CashOut = active.Where(t => FinanceTransactionTypes.IsCashOut(t.Type)).Sum(t => t.Amount),
                OutstandingAdvances = active.Where(t => t.Type == FinanceTransactionTypes.AdvanceGiven).Sum(t => t.Amount)
                    - active.Where(t => t.Type == FinanceTransactionTypes.AdvanceSpent).Sum(t => t.Amount)
                    - active.Where(t => t.Type == FinanceTransactionTypes.AdvanceReturned).Sum(t => t.Amount),
                TransactionCount = active.Count,
                CurrentPage = page,
                TotalPages = totalPages,
                EventId = eventId,
                Type = type,
                From = from,
                To = to,
                Search = search,
                Events = await GetEventItemsAsync(includeAll: true),
                Transactions = matching.Skip((page - 1) * PageSize).Take(PageSize).ToList(),
                EventSummaries = allActive
                    .GroupBy(t => new { t.EventId, Name = t.Event != null ? t.Event.Name : "عام / بدون حفلة" })
                    .Select(g => new FinanceEventSummaryViewModel
                    {
                        EventId = g.Key.EventId,
                        EventName = g.Key.Name,
                        Income = g.Where(t => FinanceTransactionTypes.IsActualIncome(t.Type)).Sum(t => t.Amount),
                        Expenses = g.Where(t => FinanceTransactionTypes.IsActualExpense(t.Type)).Sum(t => t.Amount)
                    })
                    .OrderByDescending(x => x.EventId.HasValue)
                    .ThenByDescending(x => x.Net)
                    .ToList()
            };

            return View(model);
        }

        [Authorize(Policy = AppPermissions.FinanceAddPolicy)]
        public async Task<IActionResult> Create(string? type = null, int? eventId = null, int? contactId = null)
        {
            var model = new FinanceTransactionFormViewModel
            {
                Type = FinanceTransactionTypes.All.Contains(type) ? type! : FinanceTransactionTypes.Expense,
                EventId = eventId,
                RelatedContactId = contactId,
                TransactionDate = EgyptTime.FromUtc(DateTime.UtcNow).Date
            };
            if (contactId.HasValue)
            {
                var contact = await _context.FinanceContacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contactId.Value);
                if (contact != null) model.PartyName = contact.Name;
            }
            await PopulateFormAsync(model);
            return View(model);
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceAddPolicy)]
        public async Task<IActionResult> Create(FinanceTransactionFormViewModel model)
        {
            ValidateForm(model);
            await ValidateLinksAsync(model);
            if (!ModelState.IsValid)
            {
                await PopulateFormAsync(model);
                return View(model);
            }

            string? storedReceipt = null;
            FinanceTransaction transaction;
            try
            {
                storedReceipt = await SaveReceiptAsync(model.ReceiptFile);
                transaction = new FinanceTransaction
                {
                    Type = model.Type,
                    Amount = model.Amount,
                    TransactionDate = model.TransactionDate.Date,
                    Category = model.Category.Trim(),
                    PartyName = model.PartyName.Trim(),
                    AccountName = model.AccountName.Trim(),
                    PaymentMethod = model.PaymentMethod.Trim(),
                    ReferenceNumber = Clean(model.ReferenceNumber),
                    Notes = Clean(model.Notes),
                    EventId = model.EventId,
                    RelatedContactId = model.RelatedContactId,
                    ReceiptOriginalName = model.ReceiptFile == null ? null : Path.GetFileName(model.ReceiptFile.FileName),
                    ReceiptStoredName = storedReceipt,
                    ReceiptContentType = model.ReceiptFile?.ContentType,
                    CreatedByUsername = User.Identity?.Name ?? "Unknown",
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.FinanceTransactions.Add(transaction);
                await _context.SaveChangesAsync();
            }
            catch
            {
                DeleteReceipt(storedReceipt);
                throw;
            }

            await _auditService.LogAsync("Create", "FinanceTransaction", transaction.Id.ToString(),
                $"Created {transaction.Type} transaction of {transaction.Amount:0.00} for '{transaction.PartyName}'");
                TempData["Success"] = "تم حفظ الحركة المالية بنجاح.";
            return AppPermissions.Has(User, AppPermissions.FinanceView)
                ? RedirectToAction(nameof(Index), new { eventId = model.EventId })
                : RedirectToAction(nameof(Create), new { type = model.Type, eventId = model.EventId });
        }

        [Authorize(Policy = AppPermissions.FinanceManagePolicy)]
        public async Task<IActionResult> Edit(int id)
        {
            var transaction = await _context.FinanceTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (transaction == null) return NotFound();
            if (transaction.IsCancelled)
            {
                TempData["Error"] = "لا يمكن تعديل حركة ملغاة.";
                return RedirectToAction(nameof(Index));
            }

            var model = new FinanceTransactionFormViewModel
            {
                Id = transaction.Id,
                Type = transaction.Type,
                Amount = transaction.Amount,
                TransactionDate = transaction.TransactionDate,
                Category = transaction.Category,
                PartyName = transaction.PartyName,
                AccountName = transaction.AccountName,
                PaymentMethod = transaction.PaymentMethod,
                ReferenceNumber = transaction.ReferenceNumber,
                Notes = transaction.Notes,
                EventId = transaction.EventId,
                RelatedContactId = transaction.RelatedContactId,
                ExistingReceiptName = transaction.ReceiptOriginalName
            };
            await PopulateFormAsync(model);
            return View(model);
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceManagePolicy)]
        public async Task<IActionResult> Edit(int id, FinanceTransactionFormViewModel model)
        {
            if (id != model.Id) return NotFound();
            ValidateForm(model);
            await ValidateLinksAsync(model);
            var transaction = await _context.FinanceTransactions.FirstOrDefaultAsync(t => t.Id == id);
            if (transaction == null) return NotFound();
            if (transaction.IsCancelled)
                ModelState.AddModelError(string.Empty, "لا يمكن تعديل حركة ملغاة.");

            if (!ModelState.IsValid)
            {
                model.ExistingReceiptName = transaction.ReceiptOriginalName;
                await PopulateFormAsync(model);
                return View(model);
            }

            var oldReceipt = transaction.ReceiptStoredName;
            string? newReceipt = null;
            try
            {
                if (model.ReceiptFile != null)
                    newReceipt = await SaveReceiptAsync(model.ReceiptFile);

                transaction.Type = model.Type;
                transaction.Amount = model.Amount;
                transaction.TransactionDate = model.TransactionDate.Date;
                transaction.Category = model.Category.Trim();
                transaction.PartyName = model.PartyName.Trim();
                transaction.AccountName = model.AccountName.Trim();
                transaction.PaymentMethod = model.PaymentMethod.Trim();
                transaction.ReferenceNumber = Clean(model.ReferenceNumber);
                transaction.Notes = Clean(model.Notes);
                transaction.EventId = model.EventId;
                transaction.RelatedContactId = model.RelatedContactId;
                transaction.UpdatedByUsername = User.Identity?.Name ?? "Unknown";
                transaction.UpdatedAtUtc = DateTime.UtcNow;

                if (newReceipt != null)
                {
                    transaction.ReceiptStoredName = newReceipt;
                    transaction.ReceiptOriginalName = Path.GetFileName(model.ReceiptFile!.FileName);
                    transaction.ReceiptContentType = model.ReceiptFile.ContentType;
                }
                else if (model.RemoveReceipt)
                {
                    transaction.ReceiptStoredName = null;
                    transaction.ReceiptOriginalName = null;
                    transaction.ReceiptContentType = null;
                }

                await _context.SaveChangesAsync();
            }
            catch
            {
                DeleteReceipt(newReceipt);
                throw;
            }

            if (newReceipt != null || model.RemoveReceipt)
                DeleteReceipt(oldReceipt);
            await _auditService.LogAsync("Update", "FinanceTransaction", transaction.Id.ToString(),
                $"Updated {transaction.Type} transaction of {transaction.Amount:0.00}");
            TempData["Success"] = "تم تعديل الحركة المالية بنجاح.";
            return RedirectToAction(nameof(Index), new { eventId = transaction.EventId });
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceManagePolicy)]
        public async Task<IActionResult> Cancel(int id, string? reason)
        {
            var transaction = await _context.FinanceTransactions.FirstOrDefaultAsync(t => t.Id == id);
            if (transaction == null) return NotFound();
            if (transaction.IsCancelled)
            {
                TempData["Error"] = "هذه الحركة ملغاة بالفعل.";
                return RedirectToAction(nameof(Index));
            }
            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "اكتب سبب إلغاء الحركة.";
                return RedirectToAction(nameof(Index));
            }

            transaction.IsCancelled = true;
            transaction.CancellationReason = reason.Trim().Length > 300 ? reason.Trim()[..300] : reason.Trim();
            transaction.CancelledByUsername = User.Identity?.Name ?? "Unknown";
            transaction.CancelledAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Cancel", "FinanceTransaction", transaction.Id.ToString(),
                $"Cancelled transaction. Reason: {transaction.CancellationReason}");
            TempData["Success"] = "تم إلغاء الحركة وستظل محفوظة في السجل.";
            return RedirectToAction(nameof(Index), new { eventId = transaction.EventId });
        }

        [Authorize(Policy = AppPermissions.FinanceViewPolicy)]
        public async Task<IActionResult> Receipt(int id)
        {
            var transaction = await _context.FinanceTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (transaction?.ReceiptStoredName == null) return NotFound();
            var path = Path.Combine(GetReceiptRoot(), transaction.ReceiptStoredName);
            if (!System.IO.File.Exists(path)) return NotFound();
            return PhysicalFile(path, transaction.ReceiptContentType ?? "application/octet-stream",
                transaction.ReceiptOriginalName ?? "receipt");
        }

        [Authorize(Policy = AppPermissions.FinanceViewPolicy)]
        public async Task<IActionResult> People()
        {
            var contacts = await _context.FinanceContacts.AsNoTracking()
                .OrderByDescending(c => c.IsActive)
                .ThenBy(c => c.Name)
                .ToListAsync();
            var transactions = await _context.FinanceTransactions.AsNoTracking()
                .Where(t => !t.IsCancelled && t.RelatedContactId != null)
                .ToListAsync();

            var models = contacts.Select(contact =>
                BuildPersonSummary(contact, transactions.Where(t => t.RelatedContactId == contact.Id))).ToList();
            return View(models);
        }

        [Authorize(Policy = AppPermissions.FinanceViewPolicy)]
        public async Task<IActionResult> Person(int id)
        {
            var contact = await _context.FinanceContacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (contact == null) return NotFound();
            var transactions = await _context.FinanceTransactions.AsNoTracking()
                .Include(t => t.Event)
                .Where(t => t.RelatedContactId == id)
                .OrderByDescending(t => t.TransactionDate)
                .ThenByDescending(t => t.Id)
                .ToListAsync();
            var active = transactions.Where(t => !t.IsCancelled);
            var summary = BuildPersonSummary(contact, active);
            var model = new FinancePersonLedgerViewModel
            {
                Contact = summary.Contact,
                AdvanceReceived = summary.AdvanceReceived,
                SpentFromAdvance = summary.SpentFromAdvance,
                AdvanceReturned = summary.AdvanceReturned,
                DirectPayments = summary.DirectPayments,
                PaidToCompany = summary.PaidToCompany,
                Transactions = transactions
            };
            return View(model);
        }

        [Authorize(Policy = AppPermissions.FinanceAddPolicy)]
        public IActionResult CreatePerson()
        {
            return View(new FinanceContactFormViewModel());
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceAddPolicy)]
        public async Task<IActionResult> CreatePerson(FinanceContactFormViewModel model)
        {
            if (!ModelState.IsValid) return View(model);
            var contact = MapContact(model);
            _context.FinanceContacts.Add(contact);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Create", "FinanceContact", contact.Id.ToString(),
                $"Created finance person '{contact.Name}' ({contact.JobTitle})");
            TempData["Success"] = "تمت إضافة الشخص بنجاح.";
            return AppPermissions.Has(User, AppPermissions.FinanceView)
                ? RedirectToAction(nameof(Person), new { id = contact.Id })
                : RedirectToAction(nameof(Create), new { contactId = contact.Id });
        }

        [Authorize(Policy = AppPermissions.FinanceManagePolicy)]
        public async Task<IActionResult> EditPerson(int id)
        {
            var contact = await _context.FinanceContacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (contact == null) return NotFound();
            return View(new FinanceContactFormViewModel
            {
                Id = contact.Id,
                Name = contact.Name,
                JobTitle = contact.JobTitle,
                GroupName = contact.GroupName,
                Phone = contact.Phone,
                Notes = contact.Notes,
                IsActive = contact.IsActive
            });
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceManagePolicy)]
        public async Task<IActionResult> EditPerson(int id, FinanceContactFormViewModel model)
        {
            if (id != model.Id) return NotFound();
            if (!ModelState.IsValid) return View(model);
            var contact = await _context.FinanceContacts.FirstOrDefaultAsync(c => c.Id == id);
            if (contact == null) return NotFound();
            contact.Name = model.Name.Trim();
            contact.JobTitle = model.JobTitle.Trim();
            contact.GroupName = Clean(model.GroupName);
            contact.Phone = Clean(model.Phone);
            contact.Notes = Clean(model.Notes);
            contact.IsActive = model.IsActive;
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Update", "FinanceContact", contact.Id.ToString(),
                $"Updated finance person '{contact.Name}'");
            TempData["Success"] = "تم تعديل بيانات الشخص بنجاح.";
            return RedirectToAction(nameof(Person), new { id = contact.Id });
        }

        [HttpPost]
        [Authorize(Policy = AppPermissions.FinanceAddPolicy)]
        public async Task<IActionResult> QuickCreatePerson(string? name, string? jobTitle, string? groupName)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(jobTitle))
                return BadRequest(new { message = "الاسم والوظيفة مطلوبان." });

            var cleanName = name.Trim();
            var cleanJob = jobTitle.Trim();
            var cleanGroup = Clean(groupName);
            if (cleanName.Length > 150 || cleanJob.Length > 100 || (cleanGroup?.Length ?? 0) > 150)
                return BadRequest(new { message = "إحدى البيانات المكتوبة أطول من المسموح." });

            var existing = await _context.FinanceContacts.FirstOrDefaultAsync(c =>
                c.Name == cleanName && c.JobTitle == cleanJob && c.GroupName == cleanGroup);
            if (existing != null)
            {
                if (!existing.IsActive)
                {
                    existing.IsActive = true;
                    await _context.SaveChangesAsync();
                }
                return Json(new { id = existing.Id, text = ContactDisplay(existing), existing = true });
            }

            var contact = new FinanceContact
            {
                Name = cleanName,
                JobTitle = cleanJob,
                GroupName = cleanGroup,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            _context.FinanceContacts.Add(contact);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Create", "FinanceContact", contact.Id.ToString(),
                $"Quick-created finance person '{contact.Name}' ({contact.JobTitle})");
            return Json(new { id = contact.Id, text = ContactDisplay(contact), existing = false });
        }

        private void ValidateForm(FinanceTransactionFormViewModel model)
        {
            if (!FinanceTransactionTypes.All.Contains(model.Type))
                ModelState.AddModelError(nameof(model.Type), "اختر نوع الحركة المالية.");
            if (model.TransactionDate == default)
                ModelState.AddModelError(nameof(model.TransactionDate), "تاريخ الحركة مطلوب.");
            if (model.ReceiptFile != null)
            {
                var extension = Path.GetExtension(model.ReceiptFile.FileName);
                if (!AllowedReceiptExtensions.Contains(extension))
                    ModelState.AddModelError(nameof(model.ReceiptFile), "الإيصال يجب أن يكون JPG أو PNG أو WEBP أو PDF.");
                if (model.ReceiptFile.Length <= 0 || model.ReceiptFile.Length > MaxReceiptBytes)
                    ModelState.AddModelError(nameof(model.ReceiptFile), "حجم الإيصال يجب ألا يتجاوز 5 ميجابايت.");
            }
        }

        private async Task PopulateFormAsync(FinanceTransactionFormViewModel model)
        {
            model.Events = await GetEventItemsAsync(includeAll: false);
            model.Contacts = await _context.FinanceContacts.AsNoTracking()
                .Where(c => c.IsActive || c.Id == model.RelatedContactId)
                .OrderBy(c => c.Name)
                .Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.Name + " — " + c.JobTitle + (c.GroupName == null ? "" : " — " + c.GroupName)
                })
                .ToListAsync();
        }

        private async Task ValidateLinksAsync(FinanceTransactionFormViewModel model)
        {
            if (model.EventId.HasValue && !await _context.Events.AnyAsync(e => e.EventId == model.EventId.Value))
                ModelState.AddModelError(nameof(model.EventId), "اختر حفلة صحيحة.");
            FinanceContact? contact = null;
            if (model.RelatedContactId.HasValue)
            {
                contact = await _context.FinanceContacts.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == model.RelatedContactId.Value && c.IsActive);
                if (contact == null)
                    ModelState.AddModelError(nameof(model.RelatedContactId), "اختر شخصًا مفعّلًا.");
            }

            if (model.Type is FinanceTransactionTypes.AdvanceGiven
                or FinanceTransactionTypes.AdvanceSpent
                or FinanceTransactionTypes.AdvanceReturned)
            {
                if (contact == null)
                    ModelState.AddModelError(nameof(model.RelatedContactId), "اختيار الشخص مطلوب في حركات العهدة.");
            }

            if (contact != null && string.IsNullOrWhiteSpace(model.PartyName))
            {
                model.PartyName = contact.Name;
                ModelState.Remove(nameof(model.PartyName));
            }
        }

        private static FinancePersonSummaryViewModel BuildPersonSummary(
            FinanceContact contact,
            IEnumerable<FinanceTransaction> transactions)
        {
            var items = transactions.ToList();
            return new FinancePersonSummaryViewModel
            {
                Contact = contact,
                AdvanceReceived = items.Where(t => t.Type == FinanceTransactionTypes.AdvanceGiven).Sum(t => t.Amount),
                SpentFromAdvance = items.Where(t => t.Type == FinanceTransactionTypes.AdvanceSpent).Sum(t => t.Amount),
                AdvanceReturned = items.Where(t => t.Type == FinanceTransactionTypes.AdvanceReturned).Sum(t => t.Amount),
                DirectPayments = items.Where(t => t.Type == FinanceTransactionTypes.Expense).Sum(t => t.Amount),
                PaidToCompany = items.Where(t => t.Type == FinanceTransactionTypes.Income).Sum(t => t.Amount)
            };
        }

        private static FinanceContact MapContact(FinanceContactFormViewModel model)
        {
            return new FinanceContact
            {
                Name = model.Name.Trim(),
                JobTitle = model.JobTitle.Trim(),
                GroupName = Clean(model.GroupName),
                Phone = Clean(model.Phone),
                Notes = Clean(model.Notes),
                IsActive = model.IsActive,
                CreatedAtUtc = DateTime.UtcNow
            };
        }

        private static string ContactDisplay(FinanceContact contact)
        {
            return contact.Name + " — " + contact.JobTitle
                + (string.IsNullOrWhiteSpace(contact.GroupName) ? "" : " — " + contact.GroupName);
        }

        private async Task<List<SelectListItem>> GetEventItemsAsync(bool includeAll)
        {
            var items = await _context.Events.AsNoTracking()
                .OrderByDescending(e => e.Date)
                .Select(e => new SelectListItem
                {
                    Value = e.EventId.ToString(),
                    Text = e.Name + " - " + e.Date.ToString("dd/MM/yyyy")
                })
                .ToListAsync();
            if (includeAll)
                items.Insert(0, new SelectListItem { Value = "", Text = "كل الحفلات" });
            return items;
        }

        private async Task<string?> SaveReceiptAsync(IFormFile? file)
        {
            if (file == null) return null;
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var storedName = Guid.NewGuid().ToString("N") + extension;
            var root = GetReceiptRoot();
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, storedName);
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await file.CopyToAsync(stream);
            return storedName;
        }

        private string GetReceiptRoot()
        {
            return _environment.IsProduction()
                ? "/data/finance-receipts"
                : Path.Combine(_environment.ContentRootPath, "App_Data", "finance-receipts");
        }

        private void DeleteReceipt(string? storedName)
        {
            if (string.IsNullOrWhiteSpace(storedName)) return;
            try
            {
                var safeName = Path.GetFileName(storedName);
                var path = Path.Combine(GetReceiptRoot(), safeName);
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
            catch (IOException)
            {
                // The transaction remains valid even if an old receipt cannot be cleaned up immediately.
            }
            catch (UnauthorizedAccessException)
            {
                // The transaction remains valid even if an old receipt cannot be cleaned up immediately.
            }
        }

        private static string? Clean(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
