using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace VivuqeQRSystem.Models
{
    public class PollCreateViewModel
    {
        [Required, StringLength(200)]
        [Display(Name = "Poll title")]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [Display(Name = "Related event (optional)")]
        public int? EventId { get; set; }

        public List<SelectListItem> Events { get; set; } = [];
    }

    public class PollSetupViewModel
    {
        public Poll Poll { get; set; } = null!;
        public List<SelectListItem> Events { get; set; } = [];
    }

    public class PollLoginViewModel
    {
        public string Token { get; set; } = string.Empty;
        public string PollTitle { get; set; } = string.Empty;
        public string? PollDescription { get; set; }

        [Required(ErrorMessage = "Enter your registered phone number.")]
        [Display(Name = "Phone number")]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required]
        public string DeviceId { get; set; } = string.Empty;

        [Required]
        public string Fingerprint { get; set; } = string.Empty;
    }

    public class PollBallotViewModel
    {
        [ValidateNever]
        public Poll Poll { get; set; } = null!;

        [ValidateNever]
        public PollVoter Voter { get; set; } = null!;
        public Dictionary<int, int> Answers { get; set; } = [];
    }

    public class PollResultsViewModel
    {
        public Poll Poll { get; set; } = null!;
        public List<PollVoteAttempt> SuspiciousAttempts { get; set; } = [];
        public HashSet<int> AdminSubmittedVoterIds { get; set; } = [];
    }

    public class AdminVoteViewModel
    {
        [ValidateNever]
        public Poll Poll { get; set; } = null!;

        public int VoterId { get; set; }

        [ValidateNever]
        public PollVoter Voter { get; set; } = null!;

        public Dictionary<int, int> Answers { get; set; } = [];
    }

    public class LivePollResultsViewModel
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsPollOpen { get; set; }
        public int SubmittedVotes { get; set; }
        public List<LivePollQuestionViewModel> Questions { get; set; } = [];
    }

    public class LivePollQuestionViewModel
    {
        public int Id { get; set; }
        public string Text { get; set; } = string.Empty;
        public List<LivePollOptionViewModel> Options { get; set; } = [];
    }

    public class LivePollOptionViewModel
    {
        public int Id { get; set; }
        public string Text { get; set; } = string.Empty;
        public int Count { get; set; }
        public decimal Percentage { get; set; }
        public List<string> VoterNames { get; set; } = [];
    }

    public class VoteStatusViewModel
    {
        public string PollTitle { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Kind { get; set; } = "warning";
    }
}
