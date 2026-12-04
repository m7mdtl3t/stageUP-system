using Microsoft.EntityFrameworkCore;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<Senior> Seniors { get; set; }
        public DbSet<Guest> Guests { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Event> Events { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<FinanceTransaction> FinanceTransactions { get; set; }
        public DbSet<FinanceContact> FinanceContacts { get; set; }
        public DbSet<Poll> Polls { get; set; }
        public DbSet<PollQuestion> PollQuestions { get; set; }
        public DbSet<PollOption> PollOptions { get; set; }
        public DbSet<PollVoter> PollVoters { get; set; }
        public DbSet<PollAnswer> PollAnswers { get; set; }
        public DbSet<PollVoteAttempt> PollVoteAttempts { get; set; }
        public DbSet<GuestPhoneCheckIn> GuestPhoneCheckIns { get; set; }
        public DbSet<ScannerActivityLog> ScannerActivityLogs { get; set; }

        public DbSet<FoodTruckMenuItem> FoodTruckMenuItems { get; set; }
        public DbSet<FoodTruckMenuImage> FoodTruckMenuImages { get; set; }
        public DbSet<FoodTruckDelivery> FoodTruckDeliveries { get; set; }
        public DbSet<FoodTruckOrder> FoodTruckOrders { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<FoodTruckMenuImage>().HasOne(i => i.MenuItem).WithOne()
                .HasForeignKey<FoodTruckMenuImage>(i => i.FoodTruckMenuItemId);
            modelBuilder.Entity<FoodTruckDelivery>()
                .HasIndex(d => new { d.EventId, d.SeniorId })
                .IsUnique().HasFilter("VoidedAtUtc IS NULL");
            modelBuilder.Entity<FoodTruckOrder>()
                .HasIndex(o => new { o.EventId, o.Number }).IsUnique();
            modelBuilder.Entity<FoodTruckOrder>()
                .HasIndex(o => new { o.EventId, o.RequestId }).IsUnique();


            // Configure Senior entity
            modelBuilder.Entity<Senior>(entity =>
            {
                entity.HasKey(e => e.SeniorId);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.QrUrl).HasMaxLength(500);
                
                // Indexes for performance
                entity.HasIndex(e => e.Name);
                entity.HasIndex(e => e.PhoneNumber);
                entity.HasIndex(e => e.EventId);
                entity.HasIndex(e => e.ShareToken);

                entity.HasMany(e => e.Guests)
                      .WithOne(e => e.Senior)
                      .HasForeignKey(e => e.SeniorId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GuestPhoneCheckIn>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.NormalizedPhone).IsRequired().HasMaxLength(30);
                entity.Property(e => e.GuestName).IsRequired().HasMaxLength(200);
                entity.Property(e => e.SeniorName).IsRequired().HasMaxLength(200);
                entity.HasIndex(e => new { e.EventId, e.NormalizedPhone }).IsUnique();
                entity.HasIndex(e => e.GuestId);
            });

            modelBuilder.Entity<ScannerActivityLog>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.GuestName).HasMaxLength(200);
                entity.Property(e => e.SeniorName).HasMaxLength(200);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(40);
                entity.Property(e => e.Message).IsRequired().HasMaxLength(300);
                entity.Property(e => e.Source).IsRequired().HasMaxLength(30);
                entity.Property(e => e.ScannedByUsername).HasMaxLength(100);
                entity.HasIndex(e => new { e.EventId, e.ScannedAtUtc });
            });

            // Configure Guest entity
            modelBuilder.Entity<Guest>(entity =>
            {
                entity.HasKey(e => e.GuestId);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                
                // Indexes for performance
                entity.HasIndex(e => e.Name);
                entity.HasIndex(e => e.PhoneNumber);
                entity.HasIndex(e => e.NormalizedPhone);
                entity.HasIndex(e => e.IsAttended);
                entity.HasIndex(e => e.TicketToken);

                entity.HasOne(e => e.Senior)
                      .WithMany(e => e.Guests)
                      .HasForeignKey(e => e.SeniorId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Configure Event entity
            modelBuilder.Entity<Event>(entity =>
            {
                entity.HasIndex(e => e.Date);
                entity.HasIndex(e => e.IsActive);
            });

            // Configure User entity
            modelBuilder.Entity<User>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Username).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.Username).IsUnique();
            });

            modelBuilder.Entity<FinanceTransaction>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Amount).HasPrecision(18, 2);
                entity.Property(e => e.Type).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Category).IsRequired().HasMaxLength(100);
                entity.Property(e => e.PartyName).IsRequired().HasMaxLength(150);
                entity.Property(e => e.AccountName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.PaymentMethod).IsRequired().HasMaxLength(50);
                entity.Property(e => e.CreatedByUsername).IsRequired().HasMaxLength(100);

                entity.HasIndex(e => e.TransactionDate);
                entity.HasIndex(e => e.Type);
                entity.HasIndex(e => e.Category);
                entity.HasIndex(e => e.EventId);
                entity.HasIndex(e => e.RelatedUserId);
                entity.HasIndex(e => e.RelatedContactId);
                entity.HasIndex(e => e.IsCancelled);

                entity.HasOne(e => e.Event)
                    .WithMany()
                    .HasForeignKey(e => e.EventId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.RelatedUser)
                    .WithMany()
                    .HasForeignKey(e => e.RelatedUserId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.RelatedContact)
                    .WithMany(e => e.Transactions)
                    .HasForeignKey(e => e.RelatedContactId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<FinanceContact>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
                entity.Property(e => e.JobTitle).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.Name);
                entity.HasIndex(e => e.IsActive);
            });

            modelBuilder.Entity<Poll>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
                entity.Property(e => e.PublicToken).IsRequired().HasMaxLength(64);
                entity.Property(e => e.LiveResultsToken).HasMaxLength(64);
                entity.Property(e => e.CreatedByUsername).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.PublicToken).IsUnique();
                entity.HasIndex(e => e.LiveResultsToken).IsUnique().HasFilter("LiveResultsToken IS NOT NULL");
                entity.HasIndex(e => e.EventId);
                entity.HasIndex(e => e.IsPublished);
                entity.HasOne(e => e.Event).WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PollQuestion>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Text).IsRequired().HasMaxLength(500);
                entity.HasIndex(e => new { e.PollId, e.SortOrder });
                entity.HasOne(e => e.Poll).WithMany(e => e.Questions).HasForeignKey(e => e.PollId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PollOption>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Text).IsRequired().HasMaxLength(300);
                entity.HasIndex(e => new { e.PollQuestionId, e.SortOrder });
                entity.HasOne(e => e.Question).WithMany(e => e.Options).HasForeignKey(e => e.PollQuestionId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PollVoter>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.PhoneNumber).IsRequired().HasMaxLength(30);
                entity.Property(e => e.NormalizedPhone).IsRequired().HasMaxLength(30);
                entity.HasIndex(e => new { e.PollId, e.NormalizedPhone }).IsUnique();
                entity.HasIndex(e => new { e.PollId, e.VoteDeviceHash }).IsUnique().HasFilter("VoteDeviceHash IS NOT NULL");
                entity.HasIndex(e => new { e.PollId, e.VoteFingerprintHash }).HasFilter("VoteFingerprintHash IS NOT NULL");
                entity.HasIndex(e => e.HasVoted);
                entity.HasOne(e => e.Poll).WithMany(e => e.Voters).HasForeignKey(e => e.PollId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PollAnswer>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.PollVoterId, e.PollQuestionId }).IsUnique();
                entity.HasIndex(e => e.PollOptionId);
                entity.HasOne(e => e.Voter).WithMany(e => e.Answers).HasForeignKey(e => e.PollVoterId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Question).WithMany(e => e.Answers).HasForeignKey(e => e.PollQuestionId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne(e => e.Option).WithMany(e => e.Answers).HasForeignKey(e => e.PollOptionId).OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<PollVoteAttempt>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Outcome).IsRequired().HasMaxLength(50);
                entity.HasIndex(e => new { e.PollId, e.OccurredAtUtc });
                entity.HasIndex(e => e.DeviceHash);
                entity.HasIndex(e => e.FingerprintHash);
                entity.HasIndex(e => e.IpHash);
                entity.HasOne(e => e.Poll).WithMany(e => e.Attempts).HasForeignKey(e => e.PollId).OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
