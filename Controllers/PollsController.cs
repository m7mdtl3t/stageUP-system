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
                .AsSplitQuery()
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
                .AsSplitQuery()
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
        public async Task<IActionResult> AddOption(int id, int questionId, string? optionText)
        {
            var text = optionText?.Trim();
            if (!ModelState.IsValid || string.IsNullOrEmpty(text) || text.Length > 300)
            {
                TempData["Error"] = "Enter an option name of up to 300 characters.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var question = await _context.PollQuestions.Include(q => q.Options)
                .SingleOrDefaultAsync(q => q.Id == questionId && q.PollId == id);
            if (question == null) return NotFound();

            if (question.Options.Count >= 20)
            {
                TempData["Error"] = "A question can have up to 20 options.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            if (question.Options.Any(o => string.Equals(o.Text, text, StringComparison.OrdinalIgnoreCase)))
            {
                TempData["Error"] = "Another option already uses this name.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            var option = new PollOption
            {
                Text = text,
                SortOrder = question.Options.Select(o => o.SortOrder).DefaultIfEmpty(-1).Max() + 1
            };
            question.Options.Add(option);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("AddOption", "PollOption", option.Id.ToString(),
                $"Added an option to question {questionId} in poll {id}.");
            await transaction.CommitAsync();

            TempData["Success"] = "Option added.";
            return RedirectToAction(nameof(Setup), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> EditOption(int id, int optionId, string? optionText)
        {
            var option = await _context.Set<PollOption>()
                .Include(o => o.Question).ThenInclude(q => q.Options)
                .SingleOrDefaultAsync(o => o.Id == optionId && o.Question.PollId == id);
            if (option == null) return NotFound();

            var text = optionText?.Trim();
            if (!ModelState.IsValid || string.IsNullOrEmpty(text) || text.Length > 300)
            {
                TempData["Error"] = "Enter an option name of up to 300 characters.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            if (option.Question.Options.Any(o => o.Id != optionId &&
                string.Equals(o.Text, text, StringComparison.OrdinalIgnoreCase)))
            {
                TempData["Error"] = "Another option already uses this name.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            if (option.Text != text)
            {
                option.Text = text;
                await _auditService.LogAsync("EditOption", "PollOption", optionId.ToString(),
                    $"Updated option text for poll {id}.");
            }

            TempData["Success"] = "Option updated. Existing votes are still counted for this option.";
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
        public async Task<IActionResult> SetBrowserRestriction(int id, bool? restricted)
        {
            if (!ModelState.IsValid || !restricted.HasValue) return BadRequest();

            var poll = await _context.Polls.FindAsync(id);
            if (poll == null) return NotFound();
            if (poll.RestrictToOneVoterPerBrowser != restricted.Value)
            {
                poll.RestrictToOneVoterPerBrowser = restricted.Value;
                await _context.SaveChangesAsync();
                await _auditService.LogAsync("UpdateBrowserRestriction", "Poll", id.ToString(),
                    $"One voter per browser: {restricted.Value}");
            }

            TempData["Success"] = "Browser restriction updated.";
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
                .AsSplitQuery()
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
            var adminSubmittedVoterIds = (await _context.PollVoteAttempts.AsNoTracking()
                .Where(a => a.PollId == id && a.PollVoterId.HasValue && a.Outcome == "AdminCompleted")
                .Select(a => a.PollVoterId!.Value)
                .ToListAsync()).ToHashSet();
            return View(new PollResultsViewModel
            {
                Poll = poll,
                SuspiciousAttempts = suspicious,
                AdminSubmittedVoterIds = adminSubmittedVoterIds
            });
        }

        [HttpPost]
        public async Task<IActionResult> ToggleLiveResults(int id)
        {
            var poll = await _context.Polls.FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();

            poll.LiveResultsToken ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(18)).ToLowerInvariant();
            poll.IsLiveResultsEnabled = !poll.IsLiveResultsEnabled;
            await _context.SaveChangesAsync();
            await _auditService.LogAsync(poll.IsLiveResultsEnabled ? "EnableLiveResults" : "DisableLiveResults",
                "Poll", poll.Id.ToString(), poll.Title);
            TempData["Success"] = poll.IsLiveResultsEnabled
                ? "The public live results link is active."
                : "The public live results link is disabled.";
            return RedirectToAction(nameof(Setup), new { id });
        }

        public async Task<IActionResult> AdminVote(int id, int voterId)
        {
            var model = await LoadAdminVoteAsync(id, voterId);
            if (model == null) return NotFound();
            if (!model.Poll.IsPublished)
            {
                TempData["Error"] = "Open the poll before submitting an assisted vote.";
                return RedirectToAction(nameof(Results), new { id });
            }
            if (model.Voter.HasVoted)
            {
                TempData["Error"] = "This voter has already submitted a vote.";
                return RedirectToAction(nameof(Results), new { id });
            }
            return View(model);
        }

        [HttpPost]
        public async Task<IActionResult> AdminVote(int id, AdminVoteViewModel model)
        {
            var poll = await _context.Polls
                .AsSplitQuery()
                .Include(p => p.Questions.OrderBy(q => q.SortOrder))
                .ThenInclude(q => q.Options.OrderBy(o => o.SortOrder))
                .FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return NotFound();
            if (!poll.IsPublished)
            {
                TempData["Error"] = "Open the poll before submitting an assisted vote.";
                return RedirectToAction(nameof(Results), new { id });
            }

            var voter = await _context.PollVoters.FirstOrDefaultAsync(v => v.Id == model.VoterId && v.PollId == id);
            if (voter == null) return NotFound();
            if (voter.HasVoted)
            {
                TempData["Error"] = "This voter has already submitted a vote.";
                return RedirectToAction(nameof(Results), new { id });
            }

            foreach (var question in poll.Questions)
            {
                if (!model.Answers.TryGetValue(question.Id, out var optionId)
                    || !question.Options.Any(o => o.Id == optionId))
                {
                    ModelState.AddModelError(string.Empty, "Select one answer for every question.");
                    break;
                }
            }

            if (!ModelState.IsValid)
            {
                model.Poll = poll;
                model.Voter = voter;
                return View(model);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            foreach (var question in poll.Questions)
            {
                _context.PollAnswers.Add(new PollAnswer
                {
                    PollVoterId = voter.Id,
                    PollQuestionId = question.Id,
                    PollOptionId = model.Answers[question.Id]
                });
            }
            voter.HasVoted = true;
            voter.IdentifiedAtUtc ??= DateTime.UtcNow;
            voter.VotedAtUtc = DateTime.UtcNow;
            _context.PollVoteAttempts.Add(new PollVoteAttempt
            {
                PollId = poll.Id,
                PollVoterId = voter.Id,
                EnteredPhoneLast4 = voter.NormalizedPhone[^Math.Min(4, voter.NormalizedPhone.Length)..],
                DeviceHash = voter.VoteDeviceHash,
                FingerprintHash = voter.VoteFingerprintHash,
                IpHash = voter.VoteIpHash,
                Outcome = "AdminCompleted",
                OccurredAtUtc = DateTime.UtcNow
            });

            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "The voter submitted at the same time. No second vote was added.";
                return RedirectToAction(nameof(Results), new { id });
            }

            await _auditService.LogAsync("AdminVote", "PollVoter", voter.Id.ToString(),
                $"{User.Identity?.Name ?? "Admin"} submitted a vote for {voter.Name} in '{poll.Title}'");
            TempData["Success"] = $"Vote submitted for {voter.Name} by the administrator.";
            return RedirectToAction(nameof(Results), new { id });
        }

        [AllowAnonymous]
        [HttpGet("/Vote/Live/{token}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Live(string token)
        {
            var model = await BuildLiveResultsAsync(token);
            if (model == null) return NotFound();
            return View("Live", model);
        }

        [AllowAnonymous]
        [HttpGet("/Vote/Live/{token}/Data")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> LiveData(string token)
        {
            var model = await BuildLiveResultsAsync(token);
            if (model == null) return NotFound();
            return Json(new
            {
                title = model.Title,
                isPollOpen = model.IsPollOpen,
                submittedVotes = model.SubmittedVotes,
                updatedAtUtc = DateTime.UtcNow,
                questions = model.Questions.Select(q => new
                {
                    id = q.Id,
                    text = q.Text,
                    options = q.Options.Select(o => new
                    {
                        id = o.Id,
                        text = o.Text,
                        count = o.Count,
                        percentage = o.Percentage,
                        voterNames = o.VoterNames
                    })
                })
            });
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
            var adminAttempts = await _context.PollVoteAttempts
                .Where(a => a.PollId == id && a.PollVoterId == voterId && a.Outcome == "AdminCompleted")
                .ToListAsync();
            _context.PollVoteAttempts.RemoveRange(adminAttempts);
            await _context.SaveChangesAsync();
            await _auditService.LogAsync("ResetVote", "PollVoter", voter.Id.ToString(), $"Reset vote for {voter.Name}");
            TempData["Success"] = $"{voter.Name} can vote again.";
            return RedirectToAction(nameof(Results), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var deleted = await _context.Polls.Where(p => p.Id == id && !p.IsPublished).ExecuteDeleteAsync();
            if (deleted == 0)
            {
                if (!await _context.Polls.AnyAsync(p => p.Id == id)) return NotFound();
                TempData["Error"] = "Close this poll before deleting it.";
                return RedirectToAction(nameof(Setup), new { id });
            }

            await _auditService.LogAsync("Delete", "Poll", id.ToString(), "Permanently deleted poll and its responses.");
            await transaction.CommitAsync();
            TempData["Success"] = "Poll deleted.";
            return RedirectToAction(nameof(Index));
        }

        private IActionResult StructureLocked(int id)
        {
            TempData["Error"] = "Questions and existing voters are locked after the first vote. You can still add new eligible voters.";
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

        private async Task<AdminVoteViewModel?> LoadAdminVoteAsync(int id, int voterId)
        {
            var poll = await _context.Polls.AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Questions.OrderBy(q => q.SortOrder))
                .ThenInclude(q => q.Options.OrderBy(o => o.SortOrder))
                .FirstOrDefaultAsync(p => p.Id == id);
            if (poll == null) return null;
            var voter = await _context.PollVoters.AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == voterId && v.PollId == id);
            return voter == null ? null : new AdminVoteViewModel { Poll = poll, Voter = voter, VoterId = voter.Id };
        }

        private async Task<LivePollResultsViewModel?> BuildLiveResultsAsync(string token)
        {
            var poll = await _context.Polls.AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Questions.OrderBy(q => q.SortOrder))
                .ThenInclude(q => q.Options.OrderBy(o => o.SortOrder))
                .FirstOrDefaultAsync(p => p.LiveResultsToken == token && p.IsLiveResultsEnabled);
            if (poll == null) return null;

            var optionCounts = await _context.PollAnswers.AsNoTracking()
                .Where(a => a.Question.PollId == poll.Id)
                .GroupBy(a => a.PollOptionId)
                .Select(group => new { OptionId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.OptionId, item => item.Count);

            var optionVoters = await _context.PollAnswers.AsNoTracking()
                .Where(a => a.Question.PollId == poll.Id && a.Voter.HasVoted)
                .Select(a => new { a.PollOptionId, VoterName = a.Voter.Name })
                .ToListAsync();

            return new LivePollResultsViewModel
            {
                Title = poll.Title,
                Description = poll.Description,
                IsPollOpen = poll.IsPublished,
                SubmittedVotes = await _context.PollVoters.AsNoTracking().CountAsync(v => v.PollId == poll.Id && v.HasVoted),
                Questions = poll.Questions.Select(q =>
                {
                    var total = q.Options.Sum(o => optionCounts.GetValueOrDefault(o.Id));
                    return new LivePollQuestionViewModel
                    {
                        Id = q.Id,
                        Text = q.Text,
                        Options = q.Options.Select(o => new LivePollOptionViewModel
                        {
                            Id = o.Id,
                            Text = o.Text,
                            Count = optionCounts.GetValueOrDefault(o.Id),
                            Percentage = total == 0 ? 0 : Math.Round(optionCounts.GetValueOrDefault(o.Id) * 100m / total, 1),
                            VoterNames = optionVoters
                                .Where(v => v.PollOptionId == o.Id)
                                .Select(v => v.VoterName)
                                .OrderBy(name => name)
                                .ToList()
                        }).ToList()
                    };
                }).ToList()
            };
        }
    }
}
