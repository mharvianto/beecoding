using BeeCoding.Models;
using BeeCoding.Services;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<BoardMembership> BoardMemberships => Set<BoardMembership>();
    public DbSet<Problem> Problems => Set<Problem>();
    public DbSet<ProblemGroup> ProblemGroups => Set<ProblemGroup>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<WebPushSubscription> WebPushSubscriptions => Set<WebPushSubscription>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<MfaRecoveryCode> MfaRecoveryCodes => Set<MfaRecoveryCode>();
    public DbSet<UserPasskey> UserPasskeys => Set<UserPasskey>();
    public DbSet<ExternalLogin> ExternalLogins => Set<ExternalLogin>();
    public DbSet<EmailLoginCode> EmailLoginCodes => Set<EmailLoginCode>();
    public DbSet<ProblemLike> ProblemLikes => Set<ProblemLike>();
    public DbSet<SurveyResponse> SurveyResponses => Set<SurveyResponse>();
    public DbSet<StatementImage> StatementImages => Set<StatementImage>();
    public DbSet<ProblemReport> ProblemReports => Set<ProblemReport>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<PostReaction> PostReactions => Set<PostReaction>();
    public DbSet<PostComment> PostComments => Set<PostComment>();
    public DbSet<BankProblem> BankProblems => Set<BankProblem>();
    public DbSet<BankTestCase> BankTestCases => Set<BankTestCase>();
    public DbSet<BankProblemEmbedding> BankProblemEmbeddings => Set<BankProblemEmbedding>();
    public DbSet<BankSubmission> BankSubmissions => Set<BankSubmission>();
    public DbSet<ProblemProposal> ProblemProposals => Set<ProblemProposal>();
    public DbSet<SolveRecord> SolveRecords => Set<SolveRecord>();
    public DbSet<AiUsage> AiUsages => Set<AiUsage>();
    public DbSet<AiReviewResult> AiReviewResults => Set<AiReviewResult>();
    public DbSet<LtiSyncRetry> LtiSyncRetries => Set<LtiSyncRetry>();
    public DbSet<AiHintProgress> AiHintProgresses => Set<AiHintProgress>();
    public DbSet<AiHintEvent> AiHintEvents => Set<AiHintEvent>();
    public DbSet<BankProblemShare> BankProblemShares => Set<BankProblemShare>();
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();
    public DbSet<ExamIp> ExamIps => Set<ExamIp>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<OAuthClient> OAuthClients => Set<OAuthClient>();
    public DbSet<OAuthCode> OAuthCodes => Set<OAuthCode>();
    public DbSet<LspUsageSample> LspUsageSamples => Set<LspUsageSample>();
    public DbSet<PlatformRuntimeSettings> PlatformRuntimeSettings => Set<PlatformRuntimeSettings>();
    public DbSet<AiSettings> AiSettings => Set<AiSettings>();
    public DbSet<AiProviderConfig> AiProviderConfigs => Set<AiProviderConfig>();
    public DbSet<AiUserSetting> AiUserSettings => Set<AiUserSetting>();
    public DbSet<LtiPlatform> LtiPlatforms => Set<LtiPlatform>();
    public DbSet<LtiUserLink> LtiUserLinks => Set<LtiUserLink>();
    public DbSet<LtiResourceLink> LtiResourceLinks => Set<LtiResourceLink>();
    public DbSet<LtiToolKey> LtiToolKeys => Set<LtiToolKey>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();
    public DbSet<OrganizationInvite> OrganizationInvites => Set<OrganizationInvite>();
    public DbSet<Journey> Journeys => Set<Journey>();
    public DbSet<JourneyWorld> JourneyWorlds => Set<JourneyWorld>();
    public DbSet<JourneyItem> JourneyItems => Set<JourneyItem>();
    public DbSet<JourneySkip> JourneySkips => Set<JourneySkip>();
    public DbSet<UserBadge> UserBadges => Set<UserBadge>();

    // Postgres folds unquoted names to lower case, so a filtered index must quote the column there; SQLite keeps the bare text (the migrations' snapshot).

    private string NotNull(string column) => Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL" ? $"\"{column}\" IS NOT NULL" : $"{column} IS NOT NULL";


    /// <summary>Npgsql refuses a <see cref="DateTime"/> that is not UTC for a timestamptz column, and SQLite hands every value back as
    /// "unspecified". Every date in this app is UTC, so on Postgres they are read and written as such. SQLite is left as it was.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        if (Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
            configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();
        // Secrets are kept encrypted (see SecretBox); the stored text is several times longer than the secret, and the MaxLength attributes allow for it.
        b.Entity<User>().Property(u => u.TotpSecret).HasConversion(v => SecretBox.Seal(v), v => SecretBox.Open(v));
        b.Entity<AiProviderConfig>().Property(c => c.ApiKey).HasConversion(v => SecretBox.Seal(v), v => SecretBox.Open(v));
        b.Entity<AiProviderConfig>().Property(c => c.Fallbacks).HasConversion(v => SecretBox.Seal(v), v => SecretBox.Open(v));
        b.Entity<LtiToolKey>().Property(k => k.PrivateKeyPem).HasConversion(v => SecretBox.Seal(v)!, v => SecretBox.Open(v) ?? "");
        b.Entity<BankProblemEmbedding>().HasKey(e => e.BankProblemId);
        b.Entity<BankProblemEmbedding>().Property(e => e.BankProblemId).ValueGeneratedNever();

        b.Entity<Board>().HasIndex(x => x.JoinCode).IsUnique();
        b.Entity<Board>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<ExamIp>().HasIndex(x => new { x.BoardId, x.GroupId, x.UserId, x.Ip }).IsUnique();
        b.Entity<ExamIp>().HasIndex(x => x.LastAt);
        b.Entity<Board>().HasQueryFilter(x => x.DeletedAt == null);
        b.Entity<Board>()
            .HasOne(x => x.Owner).WithMany()
            .HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Board>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<BoardMembership>().HasIndex(x => new { x.BoardId, x.UserId }).IsUnique();
        b.Entity<BoardMembership>()
            .HasOne(x => x.Board).WithMany(x => x.Members)
            .HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BoardMembership>()
            .HasOne(x => x.User).WithMany(x => x.Memberships)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Problem>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<Problem>().HasQueryFilter(x => x.DeletedAt == null);
        b.Entity<Problem>()
            .HasOne(x => x.Board).WithMany(x => x.Problems)
            .HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<ProblemGroup>()
            .HasOne(x => x.Board).WithMany(x => x.Groups)
            .HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemGroup>().HasIndex(x => x.BoardId);
        // Deleting a group just ungroups its problems.
        b.Entity<Problem>()
            .HasOne(x => x.Group).WithMany(x => x.Problems)
            .HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<TestCase>()
            .HasOne(x => x.Problem).WithMany(x => x.TestCases)
            .HasForeignKey(x => x.ProblemId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Submission>()
            .HasOne(x => x.Problem).WithMany()
            .HasForeignKey(x => x.ProblemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Submission>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Submission>().HasIndex(x => new { x.ProblemId, x.UserId });

        b.Entity<Post>().HasIndex(x => new { x.ProblemId, x.UserId }).IsUnique();
        b.Entity<Post>().HasIndex(x => x.BoardId);
        b.Entity<Notification>().HasIndex(x => new { x.UserId, x.ReadAt });
        b.Entity<Notification>().HasIndex(x => x.PostId);
        b.Entity<EmailVerificationToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<EmailVerificationToken>().HasIndex(x => new { x.UserId, x.CreatedAt });
        b.Entity<EmailVerificationToken>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PasswordResetToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<PasswordResetToken>().HasIndex(x => new { x.UserId, x.CreatedAt });
        b.Entity<PasswordResetToken>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MfaRecoveryCode>().HasIndex(x => new { x.UserId, x.CodeHash });
        b.Entity<MfaRecoveryCode>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<StatementImage>().HasKey(x => x.Id);
        b.Entity<StatementImage>().HasIndex(x => x.OwnerId);
        b.Entity<ProblemLike>().HasIndex(x => new { x.UserId, x.BankProblemId }).IsUnique().HasFilter(NotNull("BankProblemId"));
        b.Entity<ProblemLike>().HasIndex(x => new { x.UserId, x.ProblemId }).IsUnique().HasFilter(NotNull("ProblemId"));
        b.Entity<SurveyResponse>().HasIndex(x => x.UserId).IsUnique();
        b.Entity<SurveyResponse>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemLike>().HasIndex(x => x.BankProblemId);
        b.Entity<ProblemLike>().HasIndex(x => x.ProblemId);
        b.Entity<ProblemLike>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemReport>().HasIndex(x => new { x.Status, x.CreatedAt });
        b.Entity<ProblemReport>().HasIndex(x => x.BankProblemId);
        b.Entity<ProblemReport>().HasIndex(x => x.ProblemId);
        b.Entity<ProblemProposal>().HasIndex(x => new { x.BoardId, x.Status });
        b.Entity<ProblemProposal>().HasIndex(x => x.ProposerId);
        b.Entity<ProblemProposal>().HasOne(x => x.Proposer).WithMany().HasForeignKey(x => x.ProposerId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemProposal>().HasOne(x => x.Board).WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemProposal>().HasOne(x => x.BankProblem).WithMany().HasForeignKey(x => x.BankProblemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProblemReport>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<EmailLoginCode>().HasIndex(x => new { x.UserId, x.CreatedAt });
        b.Entity<EmailLoginCode>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ExternalLogin>().HasIndex(x => new { x.Provider, x.Subject }).IsUnique();
        b.Entity<ExternalLogin>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<UserPasskey>().HasIndex(x => x.CredentialId).IsUnique();
        b.Entity<UserPasskey>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<WebPushSubscription>().HasIndex(x => x.Endpoint).IsUnique();
        b.Entity<WebPushSubscription>().HasIndex(x => x.UserId);
        b.Entity<WebPushSubscription>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Notification>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Post>()
            .HasOne(x => x.Board).WithMany()
            .HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Post>()
            .HasOne(x => x.Problem).WithMany()
            .HasForeignKey(x => x.ProblemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Post>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<PostReaction>().HasIndex(x => new { x.PostId, x.UserId, x.Emoji }).IsUnique();
        b.Entity<PostReaction>()
            .HasOne(x => x.Post).WithMany(p => p.Reactions)
            .HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PostReaction>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<BankProblem>().HasIndex(x => x.OwnerId);
        b.Entity<BankProblem>().HasIndex(x => x.IsPublic);
        b.Entity<BankProblem>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<BankProblem>().HasQueryFilter(x => x.DeletedAt == null);
        b.Entity<BankProblem>()
            .HasOne(x => x.Owner).WithMany()
            .HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BankTestCase>()
            .HasOne(x => x.BankProblem).WithMany(p => p.TestCases)
            .HasForeignKey(x => x.BankProblemId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<BankSubmission>().HasIndex(x => new { x.BankProblemId, x.UserId });
        b.Entity<BankSubmission>()
            .HasOne(x => x.BankProblem).WithMany()
            .HasForeignKey(x => x.BankProblemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BankSubmission>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<UserBadge>().HasIndex(x => new { x.UserId, x.Key }).IsUnique();
        b.Entity<UserBadge>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<JourneySkip>().HasIndex(x => new { x.UserId, x.BankProblemId }).IsUnique();
        b.Entity<JourneyWorld>().HasOne(x => x.Journey).WithMany(x => x.Worlds).HasForeignKey(x => x.JourneyId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<JourneyItem>().HasOne(x => x.World).WithMany(x => x.Items).HasForeignKey(x => x.WorldId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SolveRecord>().HasIndex(x => new { x.UserId, x.ProblemKey }).IsUnique();
        b.Entity<SolveRecord>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<PostComment>().HasIndex(x => x.PostId);
        b.Entity<PostComment>()
            .HasOne(x => x.Post).WithMany(p => p.Comments)
            .HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PostComment>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<AiUsage>().HasIndex(x => new { x.UserId, x.Day }).IsUnique();
        b.Entity<AiReviewResult>().HasIndex(x => x.Key).IsUnique();
        b.Entity<LtiSyncRetry>().HasIndex(x => new { x.Kind, x.TargetId, x.UserId }).IsUnique();
        b.Entity<LtiSyncRetry>().HasIndex(x => x.NextAttemptAt);
        b.Entity<AiUsage>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<AiHintProgress>().HasIndex(x => new { x.UserId, x.ProblemKey }).IsUnique();
        b.Entity<AiHintEvent>().HasIndex(x => x.At);
        b.Entity<BankProblemShare>().HasIndex(x => new { x.BankProblemId, x.UserId }).IsUnique();
        b.Entity<BankProblemShare>().HasIndex(x => x.UserId);
        b.Entity<AiHintProgress>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        // No FK to Users: an audit row must survive the actor being purged.
        b.Entity<AuditLogEntry>().HasIndex(x => x.CreatedAt);
        b.Entity<LspUsageSample>().HasIndex(x => x.At);
        b.Entity<ApiToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<ApiToken>().HasIndex(x => x.RefreshHash).IsUnique();
        b.Entity<OAuthClient>().HasIndex(x => x.ClientId).IsUnique();
        b.Entity<OAuthCode>().HasIndex(x => x.CodeHash).IsUnique();

        b.Entity<AiUserSetting>().HasKey(x => x.UserId);
        b.Entity<AiUserSetting>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<LtiPlatform>().HasIndex(x => new { x.Issuer, x.ClientId }).IsUnique();

        b.Entity<LtiUserLink>().HasIndex(x => new { x.LtiPlatformId, x.Subject }).IsUnique();
        b.Entity<LtiUserLink>()
            .HasOne(x => x.LtiPlatform).WithMany()
            .HasForeignKey(x => x.LtiPlatformId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<LtiUserLink>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<LtiResourceLink>().HasIndex(x => new { x.LtiPlatformId, x.DeploymentId, x.ContextId, x.ResourceLinkId }).IsUnique();
        b.Entity<LtiResourceLink>()
            .HasOne(x => x.LtiPlatform).WithMany()
            .HasForeignKey(x => x.LtiPlatformId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<LtiResourceLink>()
            .HasOne(x => x.Board).WithMany()
            .HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<LtiResourceLink>()
            .HasOne(x => x.BankProblem).WithMany()
            .HasForeignKey(x => x.BankProblemId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<LtiPlatform>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<Organization>().HasIndex(x => x.Slug).IsUnique();

        b.Entity<OrganizationMembership>().HasIndex(x => new { x.OrganizationId, x.UserId }).IsUnique();
        b.Entity<OrganizationMembership>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<OrganizationMembership>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<OrganizationInvite>().HasIndex(x => new { x.OrganizationId, x.UserId }).IsUnique();
        b.Entity<OrganizationInvite>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<OrganizationInvite>()
            .HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        // Id=1 is always the platform-wide default (OrganizationId == null); every other
        // row is one organization's own override.
        b.Entity<AiSettings>().HasIndex(x => x.OrganizationId).IsUnique().HasFilter(NotNull("OrganizationId"));
        b.Entity<AiSettings>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<AiProviderConfig>().HasIndex(x => x.OrganizationId).IsUnique().HasFilter(NotNull("OrganizationId"));
        b.Entity<AiProviderConfig>()
            .HasOne(x => x.Organization).WithMany()
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AssignSlugs();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AssignSlugs();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>Give every tracked <see cref="IHasSlug"/> that still lacks one a unique
    /// random slug (covers fresh inserts and any legacy row loaded for backfill).</summary>
    private void AssignSlugs()
    {
        // IgnoreQueryFilters(): the unique index on Slug applies to every row in the table,
        // soft-deleted or not, so uniqueness must be checked against all of them too.
        var pending = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in ChangeTracker.Entries<Problem>())
            if (e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged
                && string.IsNullOrEmpty(e.Entity.Slug))
                e.Entity.Slug = FreshSlug(pending, s => Problems.IgnoreQueryFilters().Any(p => p.Slug == s));
        foreach (var e in ChangeTracker.Entries<BankProblem>())
            if (e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged
                && string.IsNullOrEmpty(e.Entity.Slug))
                e.Entity.Slug = FreshSlug(pending, s => BankProblems.IgnoreQueryFilters().Any(p => p.Slug == s));
    }

    private static string FreshSlug(HashSet<string> pending, Func<string, bool> takenInDb)
    {
        for (var i = 0; i < 25; i++)
        {
            var s = Slug.New();
            if (pending.Add(s) && !takenInDb(s)) return s;
        }
        return Slug.New(12);   // astronomically unlikely; longer slug as a last resort
    }
}

/// <summary>Stores a DateTime as UTC and returns it with Kind = Utc.</summary>
public sealed class UtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
