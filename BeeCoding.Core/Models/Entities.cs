using System.ComponentModel.DataAnnotations;

namespace BeeCoding.Models;

public enum UserRole { Teacher, Student }

public enum ProblemLevel { Easy = 1, Medium = 2, Hard = 3 }

public enum MembershipRole { Owner, Teacher, Student }

/// <summary>Entities whose public URL uses an unguessable slug instead of the int Id.</summary>
public interface IHasSlug
{
    string Slug { get; set; }
}

public enum SubmissionStatus { Queued, Running, Done }

public enum Verdict
{
    None,
    Accepted,
    WrongAnswer,
    TimeLimit,
    MemoryLimit,
    RuntimeError,
    CompileError
}

public class User
{
    public int Id { get; set; }

    [MaxLength(256)]
    public string Email { get; set; } = "";

    public string PasswordHash { get; set; } = "";

    /// <summary>The one placeholder account ("Deleted user") that takes over the public problems of a deleted account (see AccountErasure).
    /// It is created soft-deleted, so nobody can sign in as it; it is never listed in the Trash and never purged.</summary>
    public bool IsSystem { get; set; }

    /// <summary>False for accounts created through "Sign in with Google": <see cref="PasswordHash"/> is
    /// then a random value nobody knows, until the user sets a password themselves.</summary>
    public bool HasPassword { get; set; } = true;

    /// <summary>When the user proved they own <see cref="Email"/> (by following an emailed link, or an
    /// admin / LMS vouching for it). Null = not verified. Only enforced when outgoing email is
    /// configured and, for a hard gate, <c>Auth:RequireVerifiedEmail</c> is on.</summary>
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>Base32 secret of the user's authenticator app (TOTP, RFC 6238). Set at the start of
    /// setup but only counts once <see cref="TotpEnabledAt"/> is set (after a first valid code).</summary>
    [MaxLength(512)]   // the stored text is sealed (enc1:...), several times longer than the secret
    public string? TotpSecret { get; set; }

    /// <summary>When the authenticator app was confirmed. Null = no TOTP second factor.</summary>
    public DateTime? TotpEnabledAt { get; set; }

    /// <summary>The user's display preferences as a JSON object of localStorage-style string values (editor theme
    /// and font, site theme, default language, table/board view, chart granularity...). Synced from the browser —
    /// see PreferencesController for the allowlist.</summary>
    public string? Preferences { get; set; }

    /// <summary>The "turn on two-step verification" banner stays hidden until this moment ("Not now" = two weeks,
    /// "Don't ask again" = far future). Kept on the server so it follows the user across devices.</summary>
    public DateTime? MfaOfferHiddenUntil { get; set; }

    /// <summary>The browser's last reported offset from UTC, in minutes (WIB = 420). Sent on every request as
    /// <c>X-UTC-Offset</c> (see <c>UtcOffsetMiddleware</c>). Lets the server work out the user's local calendar day
    /// where no request is at hand, e.g. the AI daily quota (<see cref="AiUsage.Day"/>).</summary>
    public int UtcOffsetMinutes { get; set; }

    /// <summary>Notification kinds this user turned off (comma-separated, see NotificationKinds) and the ones they also want by email.
    /// Email is opt-in: empty = none. Both only narrow what the platform allows (PlatformRuntimeSettings).</summary>
    public string? NotifyOffKinds { get; set; }
    public string? NotifyEmailKinds { get; set; }

    /// <summary>When the user turned on "email me a code" as a second factor. Null = off.</summary>
    public DateTime? EmailMfaEnabledAt { get; set; }

    /// <summary>Time step (unix seconds / 30) of the last accepted TOTP code, so a code can't be replayed.</summary>
    public long TotpLastStep { get; set; }

    [MaxLength(120)]
    public string DisplayName { get; set; } = "";

    public UserRole Role { get; set; }

    /// <summary>Admin granted from the admin panel, as opposed to the <c>Admin:Emails</c>
    /// config list (which always wins and can't be revoked from the UI).</summary>
    public bool IsAdmin { get; set; }

    /// <summary>Total experience points earned by solving problems (see <see cref="SolveRecord"/>).</summary>
    public int Xp { get; set; }

    /// <summary>Consecutive local-calendar days (client-reported, not server UTC) with at
    /// least one Accepted practice solve. See ProgressService.UpdateStreakAsync.</summary>
    public int CurrentStreak { get; set; }

    /// <summary>Last local day that counted toward <see cref="CurrentStreak"/>.</summary>
    public DateOnly? StreakLocalDay { get; set; }

    /// <summary>Highest <see cref="CurrentStreak"/> ever reached — a personal-best record
    /// that survives a broken streak (CurrentStreak itself resets to 1 on a missed day).</summary>
    public int LongestStreak { get; set; }

    /// <summary>Most Accepted solves (board + practice combined, see
    /// ProgressService.CountSolvedOnLocalDayAsync) ever recorded on a single local day.</summary>
    public int MaxSolvedInADay { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Soft-delete marker (admin-only action). Not a global query filter — the
    /// row keeps showing up via existing relations (submissions, posts, ...) so past
    /// activity still renders correctly; enforced explicitly at login and active-session
    /// checks, and in the admin user list. See <c>SoftDelete.CanRestore</c> for the
    /// 30-second undo window.</summary>
    public DateTime? DeletedAt { get; set; }

    public List<BoardMembership> Memberships { get; set; } = new();
}

public class Board
{
    public int Id { get; set; }

    [MaxLength(160)]
    public string Title { get; set; } = "";

    /// <summary>Human-typed code to join the board (short, rotatable).</summary>
    [MaxLength(12)]
    public string JoinCode { get; set; } = "";

    /// <summary>Unguessable public identifier used in URLs (the int Id stays internal).</summary>
    [MaxLength(24)]
    public string Slug { get; set; } = "";

    public int OwnerId { get; set; }
    public User? Owner { get; set; }

    /// <summary>Which organization (if any) this class belongs to — null for a board with
    /// no institutional affiliation. Scopes Org Admin visibility and (via the board) which
    /// organization's AI settings apply. Set automatically for a board auto-created by an
    /// LTI launch (from the platform's own OrganizationId); otherwise chosen by the owner
    /// at creation time if they belong to more than one organization.</summary>
    public int? OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    /// <summary>Exam mode for the board's UNGROUPED problems (a grouped problem uses its
    /// group's own <see cref="ProblemGroup.ExamMode"/>): students never see peers' answers/progress.</summary>
    public bool ExamMode { get; set; }

    /// <summary>For ungrouped problems: students cannot paste into the editor.</summary>
    public bool BlockPaste { get; set; }
    /// <summary>For ungrouped problems: the AI tutor refuses students.</summary>
    public bool NoAiHints { get; set; }
    /// <summary>For ungrouped problems: networks the exam is expected to be taken from ("10.0.0.0/24, 203.0.113.7"). Empty = no expectation.
    /// Only ever used to flag a student to the teacher, never to refuse one.</summary>
    [MaxLength(300)]
    public string AllowedIps { get; set; } = "";

    /// <summary>Lecturing / live-coding mode: the teacher's editor buffer is streamed to
    /// students (read-only) so they can follow along; students still code, run and ask the AI.</summary>
    public bool LecturingMode { get; set; }

    /// <summary>Deter casual copying/screenshots of problem statements (select/copy blocked,
    /// blur-on-leave, name watermark). Cannot truly stop a camera — makes leaks attributable.</summary>
    public bool ProtectContent { get; set; }

    /// <summary>Whether members may propose problems from their own bank to this board (see ProblemProposal).</summary>
    public bool AllowProposals { get; set; } = true;

    /// <summary>Comma-separated, lowercase tags for the owner's own organizing/filtering
    /// (e.g. by class, semester, cohort) — purely descriptive, no access-control meaning.</summary>
    [MaxLength(300)]
    public string Tags { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Soft-delete marker — excluded from all normal queries via a global query
    /// filter (see AppDbContext). Restorable within <c>SoftDelete.UndoWindow</c>.</summary>
    public DateTime? DeletedAt { get; set; }

    public List<BoardMembership> Members { get; set; } = new();
    public List<Problem> Problems { get; set; } = new();
    public List<ProblemGroup> Groups { get; set; } = new();
}

/// <summary>A one-level folder/session that groups a board's problems. Carries its own
/// hide flag, exam mode and open/close window. A problem with no group falls back to the
/// board's own <see cref="Board.ExamMode"/> and is always "open".</summary>
public class ProblemGroup
{
    public int Id { get; set; }

    public int BoardId { get; set; }
    public Board? Board { get; set; }

    [MaxLength(120)]
    public string Title { get; set; } = "";

    public int Position { get; set; }

    /// <summary>Teacher-hidden: every problem in the group is hidden from students.</summary>
    public bool Hidden { get; set; }

    /// <summary>"Hide other students' work": students never see peers' work on this group's problems. (Named ExamMode from when it was the only switch.)</summary>
    public bool ExamMode { get; set; }
    public bool BlockPaste { get; set; }
    public bool NoAiHints { get; set; }
    /// <summary>Like <see cref="Board.AllowedIps"/>, for this group's problems.</summary>
    [MaxLength(300)]
    public string AllowedIps { get; set; } = "";

    /// <summary>A finished session kept for reference and re-practice: listed apart from the current ones, readable AND open for
    /// submissions even after <see cref="ClosesAt"/>. <see cref="Hidden"/> and <see cref="OpensAt"/> still keep it invisible.</summary>
    public bool Archived { get; set; }

    /// <summary>UTC. Before this the group is invisible to students. Null = open from the start.</summary>
    public DateTime? OpensAt { get; set; }

    /// <summary>UTC. From this instant students can still read the problems but not submit.
    /// Null = never closes.</summary>
    public DateTime? ClosesAt { get; set; }

    /// <summary>When students were told this group opened / is about to close (GroupScheduleNotifier). Cleared when the date is edited, so a new date notifies again.</summary>
    public DateTime? OpenNotifiedAt { get; set; }
    public DateTime? CloseNotifiedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<Problem> Problems { get; set; } = new();
}

public class BoardMembership
{
    public int Id { get; set; }

    public int BoardId { get; set; }
    public Board? Board { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public MembershipRole Role { get; set; }

    /// <summary>Feature 5 (per-student): teacher hides this student's cells from other students.</summary>
    public bool HiddenByTeacher { get; set; }

    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

public class Problem : IHasSlug
{
    public int Id { get; set; }

    /// <summary>Unguessable public identifier used in URLs (the int Id stays internal).
    /// Assigned automatically on insert (see <c>AppDbContext.SaveChangesAsync</c>).</summary>
    [MaxLength(16)]
    public string Slug { get; set; } = "";

    public int BoardId { get; set; }
    public Board? Board { get; set; }

    /// <summary>Optional folder/session this problem belongs to (null = ungrouped).</summary>
    public int? GroupId { get; set; }
    public ProblemGroup? Group { get; set; }

    [MaxLength(200)]
    public string Title { get; set; } = "";

    public string StatementMarkdown { get; set; } = "";

    /// <summary>Comma-separated list of languages a submission may use ("c", "cpp").
    /// Empty = every supported language is allowed.</summary>
    [MaxLength(32)]
    public string AllowedLanguages { get; set; } = "";

    /// <summary>Comma-separated, lowercase topic tags, e.g. "array,graph,dp".</summary>
    [MaxLength(300)]
    public string Tags { get; set; } = "";

    public ProblemLevel Level { get; set; } = ProblemLevel.Medium;

    /// <summary>True when this problem was written by the AI generator.</summary>
    public bool GeneratedByAi { get; set; }

    /// <summary>Comma-separated header names a submission may NOT #include, e.g.
    /// "algorithm,numeric". When set, umbrella headers (bits/stdc++.h) are also blocked.</summary>
    [MaxLength(300)]
    public string? BannedHeaders { get; set; }

    /// <summary>Comma-separated identifiers a submission may not use, e.g. "std::sort,qsort".</summary>
    [MaxLength(300)]
    public string? BannedSymbols { get; set; }

    /// <summary>When set, a submission's stdin content is written to this filename in the
    /// sandbox work directory instead of being piped to stdin — for problems that require
    /// fopen()-style file I/O. Null = stdin (the default). See InputFilePolicy.</summary>
    [MaxLength(64)]
    public string? InputFileName { get; set; }

    public int TimeLimitMs { get; set; } = 1000;

    public int MemoryLimitKb { get; set; } = 32768;

    public int Position { get; set; }

    /// <summary>Teacher-hidden: excluded from the student-facing problem list/wall and
    /// can't be opened or submitted to by a student, while staff still see and can edit it.
    /// For a draft/not-ready problem — distinct from <see cref="DeletedAt"/>, which removes
    /// it for everyone including staff.</summary>
    public bool Hidden { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Provenance when this problem was copied in from the bank.</summary>
    public int? SourceBankProblemId { get; set; }

    /// <summary>The bank problem that holds this problem's content of record (the bank is the one place problems
    /// live). Equals <see cref="SourceBankProblemId"/> when copied in from the bank; for a problem made on the board
    /// it is a private <see cref="BankProblem.BoardOnly"/> row. Separate from the source on purpose:
    /// <c>ProgressService</c> keys XP on the source, and giving old problems a source would re-award XP.</summary>
    public int? BankProblemId { get; set; }

    /// <summary>Soft-delete marker — excluded from all normal queries via a global query
    /// filter (see AppDbContext). Restorable within <c>SoftDelete.UndoWindow</c>.</summary>
    public DateTime? DeletedAt { get; set; }

    public List<TestCase> TestCases { get; set; } = new();
}

/// <summary>
/// A reusable problem in a teacher's private bank. Adding one to a board COPIES it into
/// <see cref="Problem"/> — the board copy is independent afterwards.
/// </summary>
public class BankProblem : IHasSlug
{
    public int Id { get; set; }

    /// <summary>Unguessable public identifier used in URLs (the int Id stays internal).
    /// Assigned automatically on insert (see <c>AppDbContext.SaveChangesAsync</c>).</summary>
    [MaxLength(16)]
    public string Slug { get; set; } = "";

    public int OwnerId { get; set; }
    public User? Owner { get; set; }

    [MaxLength(200)]
    public string Title { get; set; } = "";

    public string StatementMarkdown { get; set; } = "";

    /// <summary>Comma-separated list of languages a submission may use ("c", "cpp").
    /// Empty = every supported language is allowed.</summary>
    [MaxLength(32)]
    public string AllowedLanguages { get; set; } = "";

    /// <summary>True when this problem was written by the AI generator.</summary>
    public bool GeneratedByAi { get; set; }

    /// <summary>An AI-generated problem starts here — kept out of the public/shared listing
    /// (IsPublic stays false) until an admin reviews it. See AdminUiController's AI review
    /// queue. Never set for a teacher-authored problem.</summary>
    public bool PendingReview { get; set; }

    /// <summary>Comma-separated header names a submission may NOT #include (see Problem).</summary>
    [MaxLength(300)]
    public string? BannedHeaders { get; set; }

    /// <summary>Comma-separated identifiers a submission may not use, e.g. "std::sort,qsort".</summary>
    [MaxLength(300)]
    public string? BannedSymbols { get; set; }

    /// <summary>When set, a submission's stdin content is written to this filename in the
    /// sandbox work directory instead of being piped to stdin (see Problem.InputFileName).</summary>
    [MaxLength(64)]
    public string? InputFileName { get; set; }

    public int TimeLimitMs { get; set; } = 1000;

    public int MemoryLimitKb { get; set; } = 32_768;

    public ProblemLevel Level { get; set; } = ProblemLevel.Medium;

    /// <summary>Comma-separated, lowercase topic tags.</summary>
    [MaxLength(300)]
    public string Tags { get; set; } = "";

    /// <summary>Other teachers may browse and copy it (hidden tests are never sent to them).</summary>
    public bool IsPublic { get; set; }

    /// <summary>Content of record for a problem made on a board: private, kept out of the teacher's bank list until
    /// they use "Save to bank" (which just clears this). Board edits are written through to it while it is set.</summary>
    public bool BoardOnly { get; set; }

    /// <summary>Why a reviewer sent the problem back (practice review queue); cleared on resubmit.</summary>
    [MaxLength(300)]
    public string? ReviewNote { get; set; }

    /// <summary>Set on a student's private draft that revises one of their published problems (a plain id, no FK). Approving
    /// the draft writes its content into that problem (same slug, likes, solves) and retires the draft; the published
    /// problem stays untouched until then.</summary>
    public int? RevisionOfId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Soft-delete marker — excluded from all normal queries via a global query
    /// filter (see AppDbContext). Restorable within <c>SoftDelete.UndoWindow</c>.</summary>
    public DateTime? DeletedAt { get; set; }

    public List<BankTestCase> TestCases { get; set; } = new();
}

public enum ProposalStatus { Pending, Approved, Rejected, Withdrawn }

/// <summary>A board member's request to put one of their bank problems on a board. Approval by
/// the board owner copies the problem onto the board (hidden), like Bank "copy to board".</summary>
public class ProblemProposal
{
    public int Id { get; set; }

    public int BankProblemId { get; set; }
    public BankProblem? BankProblem { get; set; }

    public int BoardId { get; set; }
    public Board? Board { get; set; }

    public int ProposerId { get; set; }
    public User? Proposer { get; set; }

    public ProposalStatus Status { get; set; } = ProposalStatus.Pending;

    /// <summary>Optional message from the proposer to the board owner.</summary>
    [MaxLength(300)]
    public string? Note { get; set; }

    /// <summary>The reviewer's reason when rejected.</summary>
    [MaxLength(300)]
    public string? ReviewNote { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}

public class BankTestCase
{
    public int Id { get; set; }

    public int BankProblemId { get; set; }
    public BankProblem? BankProblem { get; set; }

    public string Stdin { get; set; } = "";
    public string ExpectedStdout { get; set; } = "";
    public bool IsSample { get; set; }
    public int Points { get; set; } = 1;
    public int Position { get; set; }
}

public class TestCase
{
    public int Id { get; set; }

    public int ProblemId { get; set; }
    public Problem? Problem { get; set; }

    public string Stdin { get; set; } = "";

    public string ExpectedStdout { get; set; } = "";

    public bool IsSample { get; set; }

    public int Points { get; set; } = 1;

    public int Position { get; set; }
}

public class Submission
{
    public int Id { get; set; }

    public int ProblemId { get; set; }
    public Problem? Problem { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public string Code { get; set; } = "";

    /// <summary>"c" or "cpp" the student chose to compile with; null = the problem's language.</summary>
    [MaxLength(8)]
    public string? Language { get; set; }

    public SubmissionStatus Status { get; set; } = SubmissionStatus.Queued;

    public Verdict Verdict { get; set; } = Verdict.None;

    public int RuntimeMs { get; set; }

    public int MemoryKb { get; set; }

    /// <summary>0..1 fraction of testcase points passed.</summary>
    public double Score { get; set; }

    /// <summary>Feature 4: student hides their own answer from other students.</summary>
    public bool HiddenByStudent { get; set; }

    public string CompilerOutput { get; set; } = "";

    /// <summary>"Test N of M / input / expected / your output" for the first testcase that
    /// didn't pass — null on Accepted or CompileError. Staff-only once served over the API
    /// (see Mapping.ToDto), since it can reveal a hidden test's expected output.</summary>
    public string? FailedTest { get; set; }

    /// <summary>XP this specific submission earned — only >0 the one time a problem is
    /// newly, fully solved (see ProgressService.AwardSolveAsync). Lets the client tell a
    /// genuine first-time solve apart from a repeat Accepted, so it can celebrate even when
    /// discovered on reload/reopen rather than via the live SignalR push.</summary>
    public int XpAwarded { get; set; }

    /// <summary>Client's local calendar day at submit time — see BankSubmission.LocalDay
    /// (same field, same purpose: daily-streak/solved-today bucketing by the student's
    /// local day, not server UTC). Null for submissions made before this existed.</summary>
    public DateOnly? LocalDay { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? JudgedAt { get; set; }

    /// <summary>Set when the retention sweep blanked <c>Code</c>, <c>CompilerOutput</c> and <c>FailedTest</c> (SubmissionCodeJanitor). The verdict, score and times stay: grades and XP never depend on the code.</summary>
    public DateTime? CodePurgedAt { get; set; }
}

/// <summary>
/// A student's living "post" on the board wall for one problem. Persists across
/// resubmissions (always shows the latest submission) and carries the social bits.
/// </summary>
public class Post
{
    public int Id { get; set; }

    public int BoardId { get; set; }
    public Board? Board { get; set; }

    public int ProblemId { get; set; }
    public Problem? Problem { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>Free-text caption the author can add ("stuck on test 3").</summary>
    public string Note { get; set; } = "";

    /// <summary>Student hides this problem's work (live draft + submitted card) from peers.</summary>
    public bool HiddenByStudent { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When the author last acknowledged feedback on this post. Reactions and
    /// comments by others newer than this show up to the author as "new" on the wall.</summary>
    public DateTime ActivitySeenAt { get; set; } = DateTime.UtcNow;

    public List<PostReaction> Reactions { get; set; } = new();
    public List<PostComment> Comments { get; set; } = new();
}

public class PostReaction
{
    public int Id { get; set; }
    public int PostId { get; set; }
    public Post? Post { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(16)]
    public string Emoji { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class PostComment
{
    public int Id { get; set; }
    public int PostId { get; set; }
    public Post? Post { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(2000)]
    public string Body { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A sign-in identity from an external provider (Google), tied to a local account. Matched on
/// (<see cref="Provider"/>, <see cref="Subject"/>) — the provider's stable user id — never on email.</summary>
public class ExternalLogin
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(32)]
    public string Provider { get; set; } = "";

    [MaxLength(255)]
    public string Subject { get; set; } = "";

    /// <summary>The provider's email for this identity when it was linked (display only).</summary>
    [MaxLength(256)]
    public string Email { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

/// <summary>A 6-digit code emailed to the user as a second factor (or to prove the email works when turning
/// the factor on). Only a hash is stored; it expires quickly and burns after too many wrong guesses.</summary>
public class EmailLoginCode
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(64)]
    public string CodeHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public int Attempts { get; set; }
}

/// <summary>A single-use backup code for signing in when the second-factor device is lost. Only the
/// SHA-256 of the code is stored; the plain codes are shown once when generated.</summary>
public class MfaRecoveryCode
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(64)]
    public string CodeHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UsedAt { get; set; }
}

/// <summary>A registered WebAuthn credential (passkey / security key) used as a second factor.</summary>
public class UserPasskey
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>The authenticator's credential id, unique across all users.</summary>
    [MaxLength(1024)]
    public byte[] CredentialId { get; set; } = Array.Empty<byte>();

    /// <summary>COSE-encoded public key.</summary>
    public byte[] PublicKey { get; set; } = Array.Empty<byte>();

    public long SignCount { get; set; }

    /// <summary>Label the user gave the device ("iPhone", "YubiKey").</summary>
    [MaxLength(80)]
    public string Name { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}

/// <summary>A single-use, time-limited password-reset link. Only the SHA-256 of the token is
/// stored — the raw token exists only in the emailed (or admin-issued) link.</summary>
public class PasswordResetToken
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(64)]
    public string TokenHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }

    /// <summary>True when the link was delivered by email — following it proves the user owns
    /// the address, so redeeming it also verifies their email. Admin-issued links don't.</summary>
    public bool ProvesEmail { get; set; }
}

/// <summary>A single-use link emailed to confirm an address. Like reset tokens, only the hash is stored.
/// <see cref="Email"/> is the address it was sent to, so changing the account's email voids it.</summary>
public class EmailVerificationToken
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(256)]
    public string Email { get; set; } = "";

    [MaxLength(64)]
    public string TokenHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

public enum ReportCategory { WrongInput, ConstraintViolation, WrongOutput, StatementUnclear, Other }
public enum ReportStatus { Open, Resolved, Dismissed }

/// <summary>A picture used in a problem statement (<c>![](/api/images/{Id})</c>). Always stored as a re-encoded PNG,
/// so whatever was uploaded (metadata, odd formats, polyglot files) never reaches a reader as-is.</summary>
public class StatementImage
{
    /// <summary>Unguessable public id (22 URL-safe characters) — the only thing a statement carries.</summary>
    [MaxLength(32)]
    public string Id { get; set; } = "";
    public int OwnerId { get; set; }
    public byte[] Data { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When StatementImageJanitor first saw that no statement names this picture; cleared when one does again.
    /// The picture is deleted a while after this, so removing it from a statement always leaves time to change your mind.</summary>
    public DateTime? UnusedSince { get; set; }
}

/// <summary>A user's "like" on a problem. Exactly one of <see cref="BankProblemId"/> (a practice / bank
/// problem) or <see cref="ProblemId"/> (a problem on a board) is set; one like per user per problem.</summary>
public class ProblemLike
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public int? BankProblemId { get; set; }
    public int? ProblemId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A user's report that a problem is wrong: test input that doesn't match the statement or breaks
/// its constraints, an expected output that looks off, an unclear statement. Reviewed by the problem's owner
/// (or any platform admin), who resolves or dismisses it. Same either-or target as <see cref="ProblemLike"/>.</summary>
public class ProblemReport
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public int? BankProblemId { get; set; }
    public int? ProblemId { get; set; }

    public ReportCategory Category { get; set; }

    [MaxLength(1200)]
    public string Message { get; set; } = "";

    public ReportStatus Status { get; set; } = ReportStatus.Open;

    /// <summary>The reviewer's reply / what was done about it.</summary>
    [MaxLength(1200)]
    public string Note { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public int? ResolvedByUserId { get; set; }
}

/// <summary>An in-app notification for a wall-post author: someone reacted to or commented on
/// their card. Reactions on the same post coalesce into one unread row (see NotificationService)
/// so a burst of emoji doesn't flood the bell.</summary>
public class Notification
{
    public int Id { get; set; }

    /// <summary>Recipient.</summary>
    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"reaction" / "comment" (wall cards), "report" (a problem of yours was reported) or
    /// "report-update" (your report was resolved or dismissed).</summary>
    [MaxLength(16)]
    public string Kind { get; set; } = "";

    public int BoardId { get; set; }
    public int ProblemId { get; set; }
    public int PostId { get; set; }
    public int? CommentId { get; set; }

    public int ActorUserId { get; set; }
    [MaxLength(120)]
    public string ActorName { get; set; } = "";
    public bool ActorIsStaff { get; set; }

    /// <summary>Latest emoji, for a reaction notification.</summary>
    [MaxLength(16)]
    public string? Emoji { get; set; }

    /// <summary>First part of the comment, for a comment notification.</summary>
    [MaxLength(200)]
    public string? Snippet { get; set; }

    /// <summary>Set for the two report kinds (which have no board/post: BoardId/ProblemId/PostId stay 0).</summary>
    public int? ReportId { get; set; }

    /// <summary>Set for the problem-proposal / practice-review kinds (also board-less like reports).</summary>
    public int? ProposalId { get; set; }

    /// <summary>The problem's title as it was when the report notification was created.</summary>
    [MaxLength(200)]
    public string? TargetTitle { get; set; }

    /// <summary>App-relative page the notification opens (report kinds).</summary>
    [MaxLength(300)]
    public string? Link { get; set; }

    /// <summary>How many reactions this (coalesced) row stands for.</summary>
    public int Count { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}

/// <summary>One row per distinct problem a user has fully solved (first Accepted).
/// De-dupes XP: a bank problem and its board copies share the same <see cref="ProblemKey"/>.</summary>
public class SolveRecord
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"bank:{bankProblemId}" for bank/board-copied problems, "board:{problemId}" otherwise.</summary>
    [MaxLength(40)]
    public string ProblemKey { get; set; } = "";

    public ProblemLevel Level { get; set; }

    public int XpAwarded { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A student's submission to a bank problem in practice mode (independent of any board).</summary>
public class BankSubmission
{
    public int Id { get; set; }

    public int BankProblemId { get; set; }
    public BankProblem? BankProblem { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public string Code { get; set; } = "";

    /// <summary>"c" or "cpp" the student chose to compile with; null = the problem's language.</summary>
    [MaxLength(8)]
    public string? Language { get; set; }

    public SubmissionStatus Status { get; set; } = SubmissionStatus.Queued;
    public Verdict Verdict { get; set; } = Verdict.None;
    public int RuntimeMs { get; set; }
    public int MemoryKb { get; set; }
    public double Score { get; set; }
    public string CompilerOutput { get; set; } = "";

    /// <summary>"Test N of M / input / expected / your output" for the first testcase that
    /// didn't pass — null on Accepted or CompileError. Staff-only once served over the API
    /// (see Mapping.ToDto), same as Submission.FailedTest — even the student whose attempt
    /// this is shouldn't see a hidden test's expected output.</summary>
    public string? FailedTest { get; set; }

    /// <summary>XP this specific submission earned — see Submission.XpAwarded.</summary>
    public int XpAwarded { get; set; }

    /// <summary>Client's local calendar day at submit time, e.g. "2026-09-16" — used for
    /// daily-streak bucketing, since a streak day means the student's local day, not
    /// server UTC. Null for submissions made before this existed.</summary>
    public DateOnly? LocalDay { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? JudgedAt { get; set; }

    /// <summary>Set when the retention sweep blanked <c>Code</c>, <c>CompilerOutput</c> and <c>FailedTest</c> (SubmissionCodeJanitor). The verdict, score and times stay: grades and XP never depend on the code.</summary>
    public DateTime? CodePurgedAt { get; set; }
}

/// <summary>A grade that could not be sent to the LMS (LTI), to be sent again by <c>LtiSyncRetryJanitor</c>. One row per
/// (Kind "board"|"practice", TargetId = board / bank problem, user): the score is recomputed on every try, so repeats collapse.</summary>
public class LtiSyncRetry
{
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(16)] public string Kind { get; set; } = "board";
    public int TargetId { get; set; }
    public int UserId { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>The last admin "AI check" / "AI triage" result for one subject (Key = "check:bank:{id}" or "triage:{reportId}"), kept so
/// it is not paid for twice. ContentHash is of what the AI was shown; a different hash now means the problem changed since. No FK:
/// <c>AiReviewJanitor</c> drops rows after 180 days.</summary>
public class AiReviewResult
{
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(64)] public string Key { get; set; } = "";
    [System.ComponentModel.DataAnnotations.MaxLength(64)] public string ContentHash { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An address a student worked on an exam problem from: one row per student, scope (board + group, 0 = ungrouped) and address, so the
/// teacher can see a student who moved between networks. Written only while the problem is in exam mode or its group names allowed networks;
/// deleted by ExamIpJanitor after Exam:IpRetentionDays. Shown to board staff only.</summary>
public class ExamIp
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public int BoardId { get; set; }
    public Board? Board { get; set; }
    /// <summary>0 = the board's ungrouped problems.</summary>
    public int GroupId { get; set; }
    [MaxLength(45)]
    public string Ip { get; set; } = "";
    public DateTime FirstAt { get; set; } = DateTime.UtcNow;
    public DateTime LastAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Per-day rollup of a user's AI usage (hint + recommendation calls).</summary>
public class AiUsage
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>The user's local calendar day (UTC plus <see cref="User.UtcOffsetMinutes"/>). Rows from before
    /// that offset was tracked are UTC days.</summary>
    public DateOnly Day { get; set; }

    public int Calls { get; set; }
    public long PromptTokens { get; set; }
    public long CompletionTokens { get; set; }
}

/// <summary>Singleton row (Id=1) of admin-tunable AI runtime settings — global pause
/// ("kill switch") and the default daily request quota per role. See AiRuntimeSettings
/// for the in-memory cache this backs.</summary>
public class AiSettings
{
    // No "= 1" default: that was fine while this was a true singleton, but now every
    // organization gets its own row too (see OrganizationId below) — Program.cs sets Id=1
    // explicitly for the one platform-default row it seeds; every other row auto-increments.
    public int Id { get; set; }

    /// <summary>Null = the platform-wide default (always row Id=1 — seeded at startup, see
    /// Program.cs). A non-null value is one organization's own override, editable only by
    /// that org's Org Admin (or a super admin) — see OrgAdminController. An organization
    /// with no row here just uses the platform default.</summary>
    public int? OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    /// <summary>An org's own pause only stops that org's AI usage; the platform default row's
    /// Paused is the one true kill switch — it wins even over an org that isn't paused.</summary>
    public bool Paused { get; set; }

    [MaxLength(300)]
    public string? PausedReason { get; set; }

    public int DailyQuotaStudent { get; set; } = 20;
    public int DailyQuotaTeacher { get; set; } = 50;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Which AI provider/credential to bill — layered the same way as AiSettings (Id=1 row is
/// the platform-wide default, OrganizationId != null rows are one org's own override), but
/// kept as its own table since this is about WHICH account is billed, not usage limits.
/// Any field left null/empty falls through to the next layer: org row -> platform DB row ->
/// appsettings.json's Ai:* (so a fresh deployment with no rows here still works unchanged).
/// See AiProviderRuntime for the in-memory cache and AiTutorService.Effective() for the
/// actual per-request resolution.
/// </summary>
public class AiProviderConfig
{
    public int Id { get; set; }

    /// <summary>Null = the platform-wide default row. Non-null = one organization's own
    /// override, editable by that org's Org Admin (or a super admin).</summary>
    public int? OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    /// <summary>Bearer token for the OpenAI-compatible endpoint. Never returned to a client
    /// once saved — the admin/org-admin API exposes only whether one is set.</summary>
    [MaxLength(1000)]   // stored sealed (enc1:...)
    public string? ApiKey { get; set; }

    [MaxLength(500)]
    public string? BaseUrl { get; set; }

    [MaxLength(200)]
    public string? Model { get; set; }

    [MaxLength(200)]
    public string? GenerateModel { get; set; }

    // Platform row only (an organization's row leaves these null): tuning and backup providers an admin edits without server access.
    /// <summary>Output token cap for a hint. Null = appsettings Ai:MaxTokens.</summary>
    public int? MaxTokens { get; set; }
    /// <summary>"low" | "medium" | "high" for reasoning models. Null = appsettings Ai:ReasoningEffort.</summary>
    [MaxLength(20)]
    public string? ReasoningEffort { get; set; }
    /// <summary>Model for the admin AI check and report triage. Null = the generate-problem model.</summary>
    [MaxLength(200)]
    public string? ReviewModel { get; set; }
    /// <summary>"low" | "medium" | "high" for problem generation and AI review (with thinking on). Null = quiet default (low, no thinking).</summary>
    [MaxLength(20)]
    public string? JobEffort { get; set; }
    /// <summary>JSON list of backup providers [{id, apiKey, baseUrl, model}], sealed like ApiKey because it holds keys.</summary>
    public string? Fallbacks { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Per-user AI override: a custom daily quota and/or an outright ban. No row for a
/// user means "use the role default from AiSettings, not banned".</summary>
public class AiUserSetting
{
    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>Null = use the role default.</summary>
    public int? DailyQuotaOverride { get; set; }

    public bool Banned { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// How many times a user has asked the AI tutor for a hint on one problem recently.
/// Drives progressive hints: the more they ask, the more the tutor reveals (still never
/// the full solution). Resets after a quiet gap.
/// </summary>
public class AiHintProgress
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"bank:{id}" or "board:{id}".</summary>
    [MaxLength(40)]
    public string ProblemKey { get; set; } = "";

    public int Count { get; set; }

    /// <summary>Short hash of the code at the last hint — used to tell whether the student
    /// tried something between asks (if so, the tutor doesn't escalate).</summary>
    [MaxLength(32)]
    public string? LastCodeHash { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One AI hint asked: who, on which problem, at which level, when. No text. Feeds the Admin "are hints
/// helping" numbers; <see cref="AiHintProgress"/> only keeps the latest state and cannot answer that.</summary>
public class AiHintEvent
{
    public int Id { get; set; }
    public int UserId { get; set; }

    /// <summary>"bank:{id}" or "board:{id}".</summary>
    [MaxLength(40)]
    public string ProblemKey { get; set; } = "";

    public int Level { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/// <summary>A teacher the owner of a private bank problem lets read it and copy it to their own boards. Read-only: only the owner
/// edits, deletes or publishes it. Teachers only (see BankController.AddShare); a copy already made stays with the recipient.</summary>
public class BankProblemShare
{
    public int Id { get; set; }

    public int BankProblemId { get; set; }
    public BankProblem? BankProblem { get; set; }

    /// <summary>The teacher it is shared with.</summary>
    public int UserId { get; set; }
    public User? User { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Trail of moderation actions (soft-delete, restore, permanent purge) for the admin panel.
/// Actor/target are denormalized (email, label) so the row still reads sensibly after the
/// actor or target account is itself deleted or purged.
/// </summary>
/// <summary>One minute of clangd (IntelliSense) use on one web instance, written by LspUsageSampler while anyone is attached
/// (plus the minute it drops to zero). Students = distinct people with an editor attached; Processes = shared clangd processes here.</summary>
/// <summary>A personal access token for the read-only MCP endpoint (<c>/mcp</c>): a teacher connects an AI assistant to their own
/// boards with it. Only the SHA-256 of the token is kept (it is 256 random bits, so a plain hash is enough); the text is shown once.
/// It carries the owner's rights, never more, and stops working at <see cref="ExpiresAt"/> or when its owner is deleted.</summary>
public class ApiToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    [MaxLength(80)]
    public string Name { get; set; } = "";
    [MaxLength(64)]
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Access-token expiry. A hand-made token lives 90 days; one issued through OAuth ("Connect" in claude.ai) one hour.</summary>
    public DateTime ExpiresAt { get; set; }
    public DateTime? LastUsedAt { get; set; }

    /// <summary>Set for a connection made through OAuth (<see cref="OAuthClient.ClientId"/>): one row per person and app, its access
    /// token is renewed with the refresh token (hash kept, rotated at every use) until <see cref="RefreshExpiresAt"/>.</summary>
    [MaxLength(64)]
    public string? ClientId { get; set; }
    [MaxLength(64)]
    public string? RefreshHash { get; set; }
    public DateTime? RefreshExpiresAt { get; set; }
}

/// <summary>An app that registered itself (RFC 7591, <c>POST /oauth/register</c>) to ask a teacher for access to <c>/mcp</c>. A public
/// client: no secret, every authorization is bound to a PKCE verifier. Redirect addresses are checked against an allow-list when it registers.</summary>
public class OAuthClient
{
    public int Id { get; set; }
    [MaxLength(64)]
    public string ClientId { get; set; } = "";
    [MaxLength(120)]
    public string Name { get; set; } = "";
    /// <summary>Exact redirect addresses, one per line.</summary>
    [MaxLength(2000)]
    public string RedirectUris { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A one-time authorization code (hash only), valid 5 minutes, deleted when exchanged for tokens.</summary>
public class OAuthCode
{
    public int Id { get; set; }
    [MaxLength(64)]
    public string CodeHash { get; set; } = "";
    [MaxLength(64)]
    public string ClientId { get; set; } = "";
    public int UserId { get; set; }
    [MaxLength(500)]
    public string RedirectUri { get; set; } = "";
    [MaxLength(128)]
    public string CodeChallenge { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

public class LspUsageSample
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    [MaxLength(128)]
    public string Host { get; set; } = "";
    public int Students { get; set; }
    public int Processes { get; set; }
    /// <summary>Resident memory (MB) of this instance's clangd processes at that minute.</summary>
    public int RssMb { get; set; }
}

public class AuditLogEntry
{
    public int Id { get; set; }

    public int ActorUserId { get; set; }

    [MaxLength(256)]
    public string ActorEmail { get; set; } = "";

    /// <summary>"delete" | "restore" | "purge".</summary>
    [MaxLength(64)]
    public string Action { get; set; } = "";

    /// <summary>"User" | "Board" | "Problem" | "BankProblem".</summary>
    [MaxLength(20)]
    public string TargetType { get; set; } = "";

    public int TargetId { get; set; }

    /// <summary>Title/email/display name at the time of the action, for a readable log
    /// even once the target row is purged.</summary>
    [MaxLength(4000)]
    public string TargetLabel { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Platform-wide runtime overrides for the handful of judge/LSP knobs that are actually
/// safe to flip without a restart — the rest of JudgeOptions/LspOptions (queue backend,
/// concurrency limits sized into a semaphore at startup, RequireSandbox's fail-fast check)
/// stays appsettings.json-only since those are process-topology decisions, not live-tunable
/// values. Single row, Id fixed at 1 — seeded at startup from whatever appsettings.json
/// already says (see Program.cs), then edited from /admin/reports from then on.
/// </summary>
public class PlatformRuntimeSettings
{
    public int Id { get; set; }

    /// <summary>Master switch for the clangd bridge (completion/hover/format). Checked live
    /// on every /api/lsp/enabled call and every /lsp/cpp connection attempt.</summary>
    public bool LspEnabled { get; set; }

    /// <summary>Share one clangd between students (SharedClangd) instead of a process each. Off by default.</summary>
    public bool LspShared { get; set; }

    /// <summary>Whether IntelliSense starts on for a person who never chose (the browser's own choice, once made, wins).</summary>
    public bool LspDefaultOn { get; set; }

    /// <summary>Limits that override the matching Lsp:* setting once an admin saved them (null = appsettings.json).</summary>
    public int? LspMaxConcurrent { get; set; }
    public int? LspIdleTimeoutSeconds { get; set; }
    public int? LspMemoryLimitMb { get; set; }
    public int? LspSharedMaxSessions { get; set; }
    public int? LspSharedMaxProcesses { get; set; }

    /// <summary>Minimum spacing (ms) between a user's run/submit requests — see RateLimiter.</summary>
    public int JudgeRateLimitMs { get; set; } = 1500;

    /// <summary>Two-step verification policy: accounts in these groups must have an authenticator app or
    /// email code turned on before they can use the app (see MfaRequirementGate). Off by default.</summary>
    public bool MfaRequireAdmin { get; set; }
    public bool MfaRequireOrgAdmin { get; set; }
    public bool MfaRequireTeacher { get; set; }

    /// <summary>How many problems a student may keep in their own bank (see BankController). 0 = students can't create any.</summary>
    public int StudentMaxProblems { get; set; } = 50;

    /// <summary>Largest stored statement picture (KB, after compressing) and how many pictures one user may keep — see ImagesController.</summary>
    public int ImageMaxKb { get; set; } = 1024;
    public int ImageMaxPerUser { get; set; } = 100;

    /// <summary>Days a notification stays in the bell after it was read, then it is deleted (0 = never; read ones then go with the 30-day sweep).</summary>
    public int NotificationReadRetentionDays { get; set; } = 7;

    /// <summary>Days after a submission its source code is blanked (board / practice). 0 = keep forever. See SubmissionCodeJanitor.</summary>
    public int BoardCodeRetentionDays { get; set; } = 365;
    public int PracticeCodeRetentionDays { get; set; } = 180;

    /// <summary>Days an admin-deleted (trashed) account stays restorable before it is purged for good (0 = never). See DeletedUserJanitor.</summary>
    public int DeletedUserRetentionDays { get; set; } = 90;

    /// <summary>Feature switch for Journey: off = students see no journeys (the menu goes, the API answers 404), the admin editor still works.</summary>
    public bool JourneyEnabled { get; set; } = true;

    /// <summary>Notification kinds switched off for everyone, and the kinds that may be emailed at all (comma-separated, see NotificationKinds). Null email list = the built-in default.</summary>
    public string? NotifyOffKinds { get; set; }
    public string? NotifyEmailKinds { get; set; }
    /// <summary>Kinds every user must get in the bell: their own mute is ignored (switched off for everyone still wins).</summary>
    public string? NotifyLockedKinds { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One browser's Web Push subscription for a user (the service-worker side of the bell). The endpoint is
/// unique: re-subscribing from the same browser, even as another user, moves the row instead of duplicating it.</summary>
public class WebPushSubscription
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(1000)]
    public string Endpoint { get; set; } = "";
    [MaxLength(200)]
    public string P256dh { get; set; } = "";
    [MaxLength(100)]
    public string Auth { get; set; } = "";
    [MaxLength(300)]
    public string? UserAgent { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Sentence embedding of a bank problem's title + statement (multilingual-e5-small, 384 floats), kept so the
/// admin's "similar problems" does not re-embed the whole bank on each click. <see cref="TextHash"/> says which text
/// (and model) it was made from; a stale row is simply recomputed. No foreign key: rows of problems that stop being
/// candidates are swept by the backfill.</summary>
public class BankProblemEmbedding
{
    public int BankProblemId { get; set; }
    [MaxLength(64)]
    public string TextHash { get; set; } = "";
    public byte[] Vector { get; set; } = [];
}

/// <summary>A user's answers to the in-app feedback survey (one per user, editable). <see cref="Answers"/> is a JSON object
/// {questionId: answer}; the questions live in the browser (ClientApp/src/lib/surveyQuestions.js), so adding one needs no migration.
/// <see cref="Role"/> is the user's role when they answered. Results shown to admins carry no user identity.</summary>
public class SurveyResponse
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Role { get; set; } = "";
    public string Answers { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A badge a user has earned (definitions live in BadgeService; the key is its stable id). Kept even if the rule or the data behind it later changes.
/// <see cref="SeenAt"/> null = the browser has not shown the "new badge" toast yet.</summary>
public class UserBadge
{
    public int Id { get; set; }
    public int UserId { get; set; }

    [MaxLength(40)]
    public string Key { get; set; } = "";

    public DateTime EarnedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SeenAt { get; set; }
}

/// <summary>A guided path through Practice: worlds of ordered public bank problems, each ending in a boss. Built by platform admins.</summary>
public class Journey
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Title { get; set; } = "";

    /// <summary>Students see only published journeys.</summary>
    public bool Published { get; set; }

    public List<JourneyWorld> Worlds { get; set; } = [];
}

public class JourneyWorld
{
    public int Id { get; set; }
    public int JourneyId { get; set; }
    public Journey? Journey { get; set; }
    public int Position { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = "";

    /// <summary>The boss opens once this many of the world's problems are solved (skipped ones don't count).</summary>
    public int UnlockAfter { get; set; }

    /// <summary>A public bank problem (plain id, like <c>BankProblem.RevisionOfId</c>); null = a world with no boss.</summary>
    public int? BossBankProblemId { get; set; }
    public int BossXp { get; set; } = 100;

    [MaxLength(60)]
    public string BadgeName { get; set; } = "";

    public List<JourneyItem> Items { get; set; } = [];
}

public class JourneyItem
{
    public int Id { get; set; }
    public int WorldId { get; set; }
    public JourneyWorld? World { get; set; }
    public int Position { get; set; }
    public int BankProblemId { get; set; }
}

/// <summary>"Skip for now": the student passes over a problem of a journey; it stays on the map and can still be solved.</summary>
public class JourneySkip
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int BankProblemId { get; set; }
}
