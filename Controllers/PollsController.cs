using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;
using VivuqeQRSystem.Services;

namespace VivuqeQRSystem.Controllers
{
    [Authorize(Roles = "Admin")]
    public class PollsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IAuditService _auditService;

        public PollsController(ApplicationDbContext context, IAuditService auditService)
        {
            _context = context;
            _auditService = auditService;
        }

        public async Task<IActionResult> Index()
        {
            var polls = await _context.Polls
                .Include(p => p.Event)
                .Include(p => p.Questions)
                .Include(p => p.Voters)
                .AsNoTracking()
                .OrderByDescending(p => p.CreatedAtUtc)
                .ToListAsync();
            return View(polls);
        }

        public async Task<IActionResult> Create()
        {
            return View(new PollCreateViewModel { Events = await GetEventsAsync() });
        }

        [HttpPost]
        public async Task<IActionResult> Create(PollCreateViewModel model)
        {
            if (model.EventId.HasValue && !await _context.Events.AnyAsync(e => e.EventId == model.EventId))
                ModelState.AddModelError(nameof(model.EventId), "Select a valid event.");

            if (!ModelState.IsValid)
            {
                model.Events = await GetEventsAsync();
                return View(model);
            }

            var poll = new Poll
            {
                Title = model.Title.Trim(),
                Description = Clean(model.Description),
                EventId = model.EventId,
                PublicToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(18)).ToLowerInvariant(),
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUsername = User.Identity?.Name ?? "Unknown"
            };
            _context.Polls.Add(poll);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("Create", "Poll", poll.Id.ToString(), $"Created poll '{poll.Title}'");
            TempData["Success"] = "Poll created. Add questions and eligible voters, then publish it.";
            return RedirectToAction(nameof(Setup), new { id = poll.Id });
        }

        public async Task<IActionResult> Setup(int id)
        {
            var poll = await _context.Polls
                .Include(p => p.Event)
                .Include(p => p.Questions.OrderBy(q => q.SortOrder)).ThenInclude(q => q.Options.OrderBy(o => o.SortOrder))
                .Include(p => p.Voters.OrderBy(v => v.Name))
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            return View(new PollSetupViewModel { Poll = poll, Events = await GetEventsAsync() });
        }

        [HttpPost]
        public async Task<IActionResult> AddQuestion(int id, string? questionText, string? optionsText)
        {
            var poll = await _context.Polls.Include(p => p.Questions).ThenInclude(q => q.Options)
                .Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted)) return StructureLocked(id);

            var options = SplitLines(optionsText).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (string.IsNullOrWhiteSpace(questionText) || options.Count < 2)
            {
                TempData["Error"] = "Enter a question and at least two different options.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            var question = new PollQuestion
            {
                Text = questionText.Trim().Length > 500 ? questionText.Trim()[..500] : questionText.Trim(),
                SortOrder = poll.Questions.Count,
                Options = options.Take(20).Select((text, index) => new PollOption
                {
                    Text = text.Length > 300 ? text[..300] : text,
                    SortOrder = index
                }).ToList()
            };
            poll.Questions.Add(question);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Question added.";
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteQuestion(int id, int questionId)
        {
            var poll = await _context.Polls.Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted)) return StructureLocked(id);
            var question = await _context.PollQuestions.FirstOrDefaultAsync(q => q.Id == questionId && q.PollId == id);
            if (question != null)
            {
                _context.PollQuestions.Remove(question);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> AddVoters(int id, string? votersText)
        {
            var poll = await _context.Polls.Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted)) return StructureLocked(id);

            var added = 0;
            var skipped = 0;
            var existing = poll.Voters.Select(v => v.NormalizedPhone).ToHashSet();
            foreach (var line in SplitLines(votersText).Take(2000))
            {
                var parts = line.Split(new[] { ',', ';', '|', '\t' }, 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2) { skipped++; continue; }
                var name = parts[0].Trim();
                var phone = PhoneNumberNormalizer.Normalize(parts[1]);
                if (name.Length == 0 || !PhoneNumberNormalizer.IsValid(phone) || !existing.Add(phone))
                {
                    skipped++;
                    continue;
                }
                poll.Voters.Add(new PollVoter
                {
                    Name = name.Length > 200 ? name[..200] : name,
                    PhoneNumber = parts[1].Trim().Length > 30 ? parts[1].Trim()[..30] : parts[1].Trim(),
                    NormalizedPhone = phone
                });
                added++;
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = $"Added {added} voter(s)." + (skipped > 0 ? $" Skipped {skipped} invalid or duplicate line(s)." : string.Empty);
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> ImportEventSeniors(int id)
        {
            var poll = await _context.Polls.Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted)) return StructureLocked(id);
            if (!poll.EventId.HasValue)
            {
                TempData["Error"] = "Link the poll to an event before importing its seniors.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            var seniors = await _context.Seniors.AsNoTracking()
                .Where(s => s.EventId == poll.EventId && s.PhoneNumber != null)
                .Select(s => new { s.Name, s.PhoneNumber }).ToListAsync();
            var existing = poll.Voters.Select(v => v.NormalizedPhone).ToHashSet();
            var added = 0;
            foreach (var senior in seniors)
            {
                var phone = PhoneNumberNormalizer.Normalize(senior.PhoneNumber);
                if (!PhoneNumberNormalizer.IsValid(phone) || !existing.Add(phone)) continue;
                poll.Voters.Add(new PollVoter { Name = senior.Name, PhoneNumber = senior.PhoneNumber!, NormalizedPhone = phone });
                added++;
            }
            await _context.SaveChangesAsync();
            TempData["Success"] = $"Imported {added} senior(s) from the event.";
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> RemoveVoter(int id, int voterId)
        {
            var poll = await _context.Polls.Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted)) return StructureLocked(id);
            var voter = poll.Voters.FirstOrDefault(v => v.Id == voterId);
            if (voter != null)
            {
                _context.PollVoters.Remove(voter);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> TogglePublish(int id)
        {
            var poll = await _context.Polls.Include(p => p.Questions).ThenInclude(q => q.Options)
                .Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();

            if (poll.IsPublished)
            {
                poll.IsPublished = false;
                poll.ClosedAtUtc = DateTime.UtcNow;
                TempData["Success"] = "Poll closed. The public link no longer accepts votes.";
            }
            else
            {
                if (poll.Questions.Count == 0 || poll.Questions.Any(q => q.Options.Count < 2) || poll.Voters.Count == 0)
                {
                    TempData["Error"] = "Add at least one question with two options and one eligible voter before publishing.";
                    return RedirectToAction(nameof(Setup), new { id });
                }
                poll.IsPublished = true;
                poll.PublishedAtUtc ??= DateTime.UtcNow;
                poll.ClosedAtUtc = null;
                TempData["Success"] = "Poll published. The public voting link is active.";
            }
            await _context.SaveChangesAsync();
            await _auditService.LogAsync(poll.IsPublished ? "Publish" : "Close", "Poll", poll.Id.ToString(), poll.Title);
            return RedirectToAction(nameof(Setup), new { id });
        }

        public async Task<IActionResult> Results(int id)
        {
            var poll = await _context.Polls
                .Include(p => p.Event)
                .Include(p => p.Questions.OrderBy(q => q.SortOrder)).ThenInclude(q => q.Options.OrderBy(o => o.SortOrder)).ThenInclude(o => o.Answers)
                .Include(p => p.Voters.OrderBy(v => v.Name)).ThenInclude(v => v.Answers).ThenInclude(a => a.Option)
                .AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            var suspicious = await _context.PollVoteAttempts.AsNoTracking()
                .Where(a => a.PollId == id && (a.Outcome == "DeviceAlreadyUsed"
                    || a.Outcome == "FingerprintAlreadyUsed"
                    || a.Outcome == "PhoneAlreadyClaimed"
                    || a.Outcome == "AlreadyVoted"
                    || a.Outcome == "FingerprintMatchReview"
                    || a.Outcome == "RateLimited"))
                .OrderByDescending(a => a.OccurredAtUtc).Take(200).ToListAsync();
            return View(new PollResultsViewModel { Poll = poll, SuspiciousAttempts = suspicious });
        }

        [HttpPost]
        public async Task<IActionResult> ResetVoter(int id, int voterId)
        {
            var voter = await _context.PollVoters.Include(v => v.Answers)
                .FirstOrDefaultAsync(v => v.Id == voterId && v.PollId == id);
            if (voter == null) return NotFound();
            _context.PollAnswers.RemoveRange(voter.Answers);
            voter.HasVoted = false;
            voter.IdentifiedAtUtc = null;
            voter.VotedAtUtc = null;
            voter.VoteDeviceHash = null;
            voter.VoteFingerprintHash = null;
            voter.VoteIpHash = null;
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("ResetVote", "PollVoter", voter.Id.ToString(), $"Reset vote for {voter.Name}");
            TempData["Success"] = $"{voter.Name} can vote again.";
            return RedirectToAction(nameof(Results), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var poll = await _context.Polls.Include(p => p.Voters).FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (poll.Voters.Any(v => v.HasVoted))
            {
                TempData["Error"] = "A poll with recorded votes cannot be deleted. Close it instead.";
                return RedirectToAction(nameof(Setup), new { id });
            }
            _context.Polls.Remove(poll);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Poll deleted.";
            return RedirectToAction(nameof(Index));
        }

        private IActionResult StructureLocked(int id)
        {
            TempData["Error"] = "Questions and voter lists are locked after the first vote. Close the poll or reset recorded votes first.";
            return RedirectToAction(nameof(Setup), new { id });
        }

        private async Task<List<SelectListItem>> GetEventsAsync() => await _context.Events.AsNoTracking()
            .OrderByDescending(e => e.Date)
            .Select(e => new SelectListItem { Value = e.EventId.ToString(), Text = e.Name + " - " + e.Date.ToString("dd/MM/yyyy") })
            .ToListAsync();

        private static IEnumerable<string> SplitLines(string? text) => (text ?? string.Empty)
            .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0);

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
