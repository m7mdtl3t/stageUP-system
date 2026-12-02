using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Helpers;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Controllers
{
    [AllowAnonymous]
    public class VoteController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IDataProtector _protector;

        public VoteController(ApplicationDbContext context, IDataProtectionProvider protectionProvider)
        {
            _context = context;
            _protector = protectionProvider.CreateProtector("VivuqeQRSystem.VoteSession.v1");
        }

        [HttpGet("Vote/{token}")]
        public async Task<IActionResult> Index(string token)
        {
            var poll = await _context.Polls.AsNoTracking().FirstOrDefaultAsync(p => p.PublicToken == token);
            if (poll == null) return NotFound();
            if (!poll.IsPublished) return StatusPage(poll.Title, "Voting is closed", "This poll is not accepting votes right now.", "closed");

            var completedVoterId = poll.RestrictToOneVoterPerBrowser ? ReadCompletedMarker(poll.Id) : null;
            if (completedVoterId.HasValue)
            {
                var completedVoter = await _context.PollVoters.AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Id == completedVoterId.Value && v.PollId == poll.Id);
                if (completedVoter?.HasVoted == true)
                    return StatusPage(poll.Title, "Vote already submitted", "This device has already completed its vote.", "warning");

                Response.Cookies.Delete(CompletedCookieName(poll.Id), new CookieOptions { Path = "/" });
            }

            var session = ReadSession(poll.Id);
            if (session != null)
            {
                var voter = await _context.PollVoters.AsNoTracking().FirstOrDefaultAsync(v => v.Id == session.Value.VoterId && v.PollId == poll.Id);
                if (voter?.HasVoted == true)
                    return StatusPage(poll.Title, "Vote already submitted", "You are allowed to vote once only.", "warning");
                if (voter != null)
                    return RedirectToAction(nameof(Ballot), new { token });
            }

            return View(new PollLoginViewModel
            {
                Token = token,
                PollTitle = poll.Title,
                PollDescription = poll.Description
            });
        }

        [HttpPost("Vote/{token}/CheckDevice")]
        public async Task<IActionResult> CheckDevice(string token, string? deviceId, string? fingerprint)
        {
            var poll = await _context.Polls.AsNoTracking().FirstOrDefaultAsync(p => p.PublicToken == token);
            if (poll == null) return NotFound();
            if (!poll.IsPublished || !poll.RestrictToOneVoterPerBrowser) return Json(new { blocked = false });
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 200)
                return Json(new { blocked = false });

            var deviceHash = Hash(poll.PublicToken, deviceId);
            var completedVoter = await _context.PollVoters.AsNoTracking()
                .FirstOrDefaultAsync(v => v.PollId == poll.Id && v.HasVoted
                    && v.VoteDeviceHash == deviceHash);

            if (completedVoter == null) return Json(new { blocked = false });

            WriteCompletedMarker(poll.Id, completedVoter.Id);
            return Json(new { blocked = true });
        }

        [HttpPost("Vote/{token}/Identify")]
        public async Task<IActionResult> Identify(string token, PollLoginViewModel model)
        {
            var poll = await _context.Polls.FirstOrDefaultAsync(p => p.PublicToken == token);
            if (poll == null) return NotFound();
            if (!poll.IsPublished) return StatusPage(poll.Title, "Voting is closed", "This poll is not accepting votes right now.", "closed");

            model.Token = token;
            model.PollTitle = poll.Title;
            model.PollDescription = poll.Description;
            if (!ModelState.IsValid || model.DeviceId.Length > 200 || model.Fingerprint.Length > 2000)
            {
                ModelState.AddModelError(string.Empty, "Your browser could not be verified. Refresh the page and try again.");
                return View("Index", model);
            }

            var normalizedPhone = PhoneNumberNormalizer.Normalize(model.PhoneNumber);
            var deviceHash = Hash(poll.PublicToken, model.DeviceId);
            var fingerprintHash = Hash(poll.PublicToken, model.Fingerprint);
            var ipHash = Hash(poll.PublicToken, GetClientIp());
            var cutoff = DateTime.UtcNow.AddMinutes(-15);
            var deviceFailures = await _context.PollVoteAttempts.CountAsync(a => a.PollId == poll.Id && a.OccurredAtUtc >= cutoff
                && a.DeviceHash == deviceHash
                && (a.Outcome == "InvalidPhone" || a.Outcome == "PhoneAlreadyClaimed"));
            var ipFailures = await _context.PollVoteAttempts.CountAsync(a => a.PollId == poll.Id && a.OccurredAtUtc >= cutoff
                && a.IpHash == ipHash && a.Outcome == "InvalidPhone");
            if (deviceFailures >= 5 || ipFailures >= 30)
            {
                await RecordAttempt(poll.Id, null, normalizedPhone, deviceHash, fingerprintHash, ipHash, "RateLimited");
                return StatusPage(poll.Title, "Too many attempts", "Please wait 15 minutes before trying again.", "danger");
            }

            var voter = await _context.PollVoters.FirstOrDefaultAsync(v => v.PollId == poll.Id && v.NormalizedPhone == normalizedPhone);
            if (voter == null || !PhoneNumberNormalizer.IsValid(normalizedPhone))
            {
                await RecordAttempt(poll.Id, null, normalizedPhone, deviceHash, fingerprintHash, ipHash, "InvalidPhone");
                ModelState.AddModelError(nameof(model.PhoneNumber), "This phone number is not eligible for this poll.");
                return View("Index", model);
            }

            if (voter.HasVoted)
            {
                await RecordAttempt(poll.Id, voter.Id, normalizedPhone, deviceHash, fingerprintHash, ipHash, "AlreadyVoted");
                return StatusPage(poll.Title, "Vote already submitted", "This phone number has already voted. You are allowed to vote once only.", "warning");
            }

            if (poll.RestrictToOneVoterPerBrowser && voter.VoteDeviceHash != null && voter.VoteDeviceHash != deviceHash)
            {
                await RecordAttempt(poll.Id, voter.Id, normalizedPhone, deviceHash, fingerprintHash, ipHash, "PhoneAlreadyClaimed");
                return StatusPage(poll.Title, "Access rejected", "This phone number is already active on another device. Contact the administrator if this was you.", "danger");
            }

            var deviceOwner = poll.RestrictToOneVoterPerBrowser && await _context.PollVoters.AsNoTracking()
                .AnyAsync(v => v.PollId == poll.Id && v.Id != voter.Id && v.VoteDeviceHash == deviceHash);
            if (deviceOwner)
            {
                await RecordAttempt(poll.Id, voter.Id, normalizedPhone, deviceHash, fingerprintHash, ipHash, "DeviceAlreadyUsed");
                return StatusPage(poll.Title, "Access rejected", "This browser has already been used in this poll. Only one voter is allowed per browser.", "danger");
            }

            var similarFingerprintExists = poll.RestrictToOneVoterPerBrowser && await _context.PollVoters.AsNoTracking().AnyAsync(v => v.PollId == poll.Id
                && v.Id != voter.Id && v.VoteFingerprintHash == fingerprintHash);
            if (similarFingerprintExists)
            {
                _context.PollVoteAttempts.Add(NewAttempt(poll.Id, voter.Id, normalizedPhone,
                    deviceHash, fingerprintHash, ipHash, "FingerprintMatchReview"));
            }

            voter.IdentifiedAtUtc ??= DateTime.UtcNow;
            voter.VoteDeviceHash = poll.RestrictToOneVoterPerBrowser ? deviceHash : null;
            voter.VoteFingerprintHash = fingerprintHash;
            voter.VoteIpHash = ipHash;
            _context.PollVoteAttempts.Add(NewAttempt(poll.Id, voter.Id, normalizedPhone, deviceHash, fingerprintHash, ipHash, "Identified"));
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return StatusPage(poll.Title, "Access rejected", "This device has already been used in this poll.", "danger");
            }

            WriteSession(poll.Id, voter.Id, voter.VoteDeviceHash ?? string.Empty, fingerprintHash);
            return RedirectToAction(nameof(Ballot), new { token });
        }

        [HttpGet("Vote/{token}/Ballot")]
        public async Task<IActionResult> Ballot(string token)
        {
            var poll = await LoadPollForBallot(token);
            if (poll == null) return NotFound();
            if (!poll.IsPublished) return StatusPage(poll.Title, "Voting is closed", "This poll is not accepting votes right now.", "closed");
            var session = ReadSession(poll.Id);
            if (session == null) return RedirectToAction(nameof(Index), new { token });
            var voter = poll.Voters.FirstOrDefault(v => v.Id == session.Value.VoterId);
            if (voter == null) return RedirectToAction(nameof(Index), new { token });
            if (voter.HasVoted) return StatusPage(poll.Title, "Vote already submitted", "You are allowed to vote once only.", "warning");
            if ((poll.RestrictToOneVoterPerBrowser && voter.VoteDeviceHash == null)
                || (voter.VoteDeviceHash ?? string.Empty) != session.Value.DeviceHash
                || voter.VoteFingerprintHash != session.Value.FingerprintHash)
                return StatusPage(poll.Title, "Session expired", "Open the voting link and enter your phone number again.", "warning");
            return View(new PollBallotViewModel { Poll = poll, Voter = voter });
        }

        [HttpPost("Vote/{token}/Submit")]
        public async Task<IActionResult> Submit(string token, PollBallotViewModel model)
        {
            var poll = await LoadPollForBallot(token);
            if (poll == null) return NotFound();
            if (!poll.IsPublished) return StatusPage(poll.Title, "Voting is closed", "This poll is not accepting votes right now.", "closed");
            var session = ReadSession(poll.Id);
            if (session == null) return RedirectToAction(nameof(Index), new { token });
            var voter = poll.Voters.FirstOrDefault(v => v.Id == session.Value.VoterId);
            if (voter == null) return RedirectToAction(nameof(Index), new { token });
            if (voter.HasVoted) return StatusPage(poll.Title, "Vote already submitted", "You are allowed to vote once only.", "warning");
            if ((poll.RestrictToOneVoterPerBrowser && voter.VoteDeviceHash == null)
                || (voter.VoteDeviceHash ?? string.Empty) != session.Value.DeviceHash
                || voter.VoteFingerprintHash != session.Value.FingerprintHash)
                return StatusPage(poll.Title, "Session expired", "Open the voting link and enter your phone number again.", "warning");

            model.Answers ??= [];
            foreach (var question in poll.Questions)
            {
                if (!model.Answers.TryGetValue(question.Id, out var optionId) || !question.Options.Any(o => o.Id == optionId))
                    ModelState.AddModelError(string.Empty, $"Choose one answer for: {question.Text}");
            }
            if (!ModelState.IsValid)
            {
                model.Poll = poll;
                model.Voter = voter;
                return View("Ballot", model);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var trackedVoter = await _context.PollVoters.FirstAsync(v => v.Id == voter.Id && v.PollId == poll.Id);
            if (trackedVoter.HasVoted)
            {
                await transaction.RollbackAsync();
                return StatusPage(poll.Title, "Vote already submitted", "You are allowed to vote once only.", "warning");
            }

            foreach (var question in poll.Questions)
            {
                _context.PollAnswers.Add(new PollAnswer
                {
                    PollVoterId = trackedVoter.Id,
                    PollQuestionId = question.Id,
                    PollOptionId = model.Answers[question.Id]
                });
            }
            trackedVoter.HasVoted = true;
            trackedVoter.VotedAtUtc = DateTime.UtcNow;
            _context.PollVoteAttempts.Add(NewAttempt(poll.Id, trackedVoter.Id, trackedVoter.NormalizedPhone,
                trackedVoter.VoteDeviceHash, trackedVoter.VoteFingerprintHash, trackedVoter.VoteIpHash, "Completed"));
            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                return StatusPage(poll.Title, "Vote already submitted", "The vote could not be submitted twice.", "warning");
            }

            Response.Cookies.Delete(CookieName(poll.Id), new CookieOptions { Path = "/" });
            if (poll.RestrictToOneVoterPerBrowser)
                WriteCompletedMarker(poll.Id, trackedVoter.Id);
            else
                ViewBag.NextVoterToken = token;
            return StatusPage(poll.Title, "Vote submitted", $"Thank you, {trackedVoter.Name}. Your answers were recorded successfully.", "success");
        }

        private async Task<Poll?> LoadPollForBallot(string token) => await _context.Polls
            .Include(p => p.Questions.OrderBy(q => q.SortOrder)).ThenInclude(q => q.Options.OrderBy(o => o.SortOrder))
            .Include(p => p.Voters)
            .FirstOrDefaultAsync(p => p.PublicToken == token);

        private IActionResult StatusPage(string pollTitle, string title, string message, string kind) =>
            View("Status", new VoteStatusViewModel { PollTitle = pollTitle, Title = title, Message = message, Kind = kind });

        private async Task RecordAttempt(int pollId, int? voterId, string phone, string? deviceHash, string? fingerprintHash, string? ipHash, string outcome)
        {
            _context.PollVoteAttempts.Add(NewAttempt(pollId, voterId, phone, deviceHash, fingerprintHash, ipHash, outcome));
            await _context.SaveChangesAsync();
        }

        private static PollVoteAttempt NewAttempt(int pollId, int? voterId, string? phone, string? deviceHash, string? fingerprintHash, string? ipHash, string outcome) => new()
        {
            PollId = pollId,
            PollVoterId = voterId,
            EnteredPhoneLast4 = string.IsNullOrEmpty(phone) ? null : phone[^Math.Min(4, phone.Length)..],
            DeviceHash = deviceHash,
            FingerprintHash = fingerprintHash,
            IpHash = ipHash,
            Outcome = outcome,
            OccurredAtUtc = DateTime.UtcNow
        };

        private string Hash(string pollToken, string? value)
        {
            var bytes = Encoding.UTF8.GetBytes(pollToken + "|" + (value ?? "unknown"));
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        private string GetClientIp()
        {
            var flyIp = Request.Headers["Fly-Client-IP"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(flyIp)) return flyIp.Trim();
            var forwarded = Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim();
            return string.IsNullOrWhiteSpace(forwarded) ? HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown" : forwarded;
        }

        private void WriteSession(int pollId, int voterId, string deviceHash, string fingerprintHash)
        {
            var protectedValue = _protector.Protect($"{pollId}|{voterId}|{deviceHash}|{fingerprintHash}");
            Response.Cookies.Append(CookieName(pollId), protectedValue, new CookieOptions
            {
                HttpOnly = true,
                Secure = !HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment(),
                SameSite = SameSiteMode.Strict,
                IsEssential = true,
                Path = "/",
                MaxAge = TimeSpan.FromHours(2)
            });
        }

        private void WriteCompletedMarker(int pollId, int voterId)
        {
            var protectedValue = _protector.Protect($"completed|{pollId}|{voterId}");
            Response.Cookies.Append(CompletedCookieName(pollId), protectedValue, new CookieOptions
            {
                HttpOnly = true,
                Secure = !HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment(),
                SameSite = SameSiteMode.Strict,
                IsEssential = true,
                Path = "/",
                MaxAge = TimeSpan.FromDays(365)
            });
        }

        private int? ReadCompletedMarker(int pollId)
        {
            if (!Request.Cookies.TryGetValue(CompletedCookieName(pollId), out var value)) return null;
            try
            {
                var parts = _protector.Unprotect(value).Split('|');
                return parts.Length == 3 && parts[0] == "completed"
                    && int.TryParse(parts[1], out var storedPollId) && storedPollId == pollId
                    && int.TryParse(parts[2], out var voterId)
                        ? voterId
                        : null;
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        private (int VoterId, string DeviceHash, string FingerprintHash)? ReadSession(int pollId)
        {
            if (!Request.Cookies.TryGetValue(CookieName(pollId), out var value)) return null;
            try
            {
                var parts = _protector.Unprotect(value).Split('|');
                if (parts.Length != 4 || !int.TryParse(parts[0], out var storedPollId) || storedPollId != pollId || !int.TryParse(parts[1], out var voterId))
                    return null;
                return (voterId, parts[2], parts[3]);
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        private static string CookieName(int pollId) => $"StageUp.Vote.{pollId}";
        private static string CompletedCookieName(int pollId) => $"StageUp.Vote.Completed.v2.{pollId}";
    }
}
