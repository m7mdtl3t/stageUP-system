using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models
{
    public class Poll
    {
        public int Id { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [Required, StringLength(64)]
        public string PublicToken { get; set; } = string.Empty;

        [StringLength(64)]
        public string? LiveResultsToken { get; set; }

        public bool IsLiveResultsEnabled { get; set; }

        public int? EventId { get; set; }
        public Event? Event { get; set; }

        public bool RestrictToOneVoterPerBrowser { get; set; } = true;
        public bool IsPublished { get; set; }
        public DateTime? PublishedAtUtc { get; set; }
        public DateTime? ClosedAtUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        [Required, StringLength(100)]
        public string CreatedByUsername { get; set; } = string.Empty;

        public ICollection<PollQuestion> Questions { get; set; } = new List<PollQuestion>();
        public ICollection<PollVoter> Voters { get; set; } = new List<PollVoter>();
        public ICollection<PollVoteAttempt> Attempts { get; set; } = new List<PollVoteAttempt>();
    }

    public class PollQuestion
    {
        public int Id { get; set; }
        public int PollId { get; set; }
        public Poll Poll { get; set; } = null!;

        [Required, StringLength(500)]
        public string Text { get; set; } = string.Empty;

        public int SortOrder { get; set; }
        public ICollection<PollOption> Options { get; set; } = new List<PollOption>();
        public ICollection<PollAnswer> Answers { get; set; } = new List<PollAnswer>();
    }

    public class PollOption
    {
        public int Id { get; set; }
        public int PollQuestionId { get; set; }
        public PollQuestion Question { get; set; } = null!;

        [Required, StringLength(300)]
        public string Text { get; set; } = string.Empty;

        public int SortOrder { get; set; }
        public ICollection<PollAnswer> Answers { get; set; } = new List<PollAnswer>();
    }

    public class PollVoter
    {
        public int Id { get; set; }
        public int PollId { get; set; }
        public Poll Poll { get; set; } = null!;

        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;

        [Required, StringLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required, StringLength(30)]
        public string NormalizedPhone { get; set; } = string.Empty;

        public bool HasVoted { get; set; }
        public DateTime? IdentifiedAtUtc { get; set; }
        public DateTime? VotedAtUtc { get; set; }

        [StringLength(64)]
        public string? VoteDeviceHash { get; set; }

        [StringLength(64)]
        public string? VoteFingerprintHash { get; set; }

        [StringLength(64)]
        public string? VoteIpHash { get; set; }

        public ICollection<PollAnswer> Answers { get; set; } = new List<PollAnswer>();
    }

    public class PollAnswer
    {
        public int Id { get; set; }
        public int PollVoterId { get; set; }
        public PollVoter Voter { get; set; } = null!;
        public int PollQuestionId { get; set; }
        public PollQuestion Question { get; set; } = null!;
        public int PollOptionId { get; set; }
        public PollOption Option { get; set; } = null!;
    }

    public class PollVoteAttempt
    {
        public int Id { get; set; }
        public int PollId { get; set; }
        public Poll Poll { get; set; } = null!;
        public int? PollVoterId { get; set; }

        [StringLength(8)]
        public string? EnteredPhoneLast4 { get; set; }

        [StringLength(64)]
        public string? DeviceHash { get; set; }

        [StringLength(64)]
        public string? FingerprintHash { get; set; }

        [StringLength(64)]
        public string? IpHash { get; set; }

        [Required, StringLength(50)]
        public string Outcome { get; set; } = string.Empty;

        public DateTime OccurredAtUtc { get; set; }
    }
}
