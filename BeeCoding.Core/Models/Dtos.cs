namespace BeeCoding.Models;

// ---- Auth ----
public record RegisterDto(string Email, string Password, string DisplayName, string Role, string? TeacherCode = null, string? TurnstileToken = null);
public record LoginDto(string Email, string Password, string? TurnstileToken = null);
public record MeDto(int Id, string Email, string DisplayName, string Role, bool IsAdmin = false, bool HasOrgAdmin = false,
    bool EmailVerified = true,    // false => the account's email hasn't been confirmed yet
    bool HasPassword = true,      // false => created via Google; no password until the user sets one
    bool MfaEnabled = false,      // has an authenticator app or email code on (drives the "turn on 2-step" offer)
    bool MfaRequired = false,     // a lock rule (teacher / org admin): nothing but Account works until a factor is on
    bool MfaOfferSnoozed = false,  // the user dismissed the "turn on two-step" banner (for now, or for good)
    int PendingOrgInvites = 0,     // organization invitations waiting for this user to accept
    bool AdminHeld = false);       // a listed admin without a factor while admins must have one: an ordinary user until then
public record ChangePasswordDto(string CurrentPassword, string NewPassword);

// ---- Second factor (MFA) ----
/// <summary>Login answer when the password was right but the account has a second factor: no session
/// yet, just a short-lived ticket plus the methods the user can finish with ("totp", "email", "recovery").</summary>
public record MfaChallengeDto(bool MfaRequired, string Ticket, string[] Methods, string? EmailHint = null);
public record MfaMethodsDto(string[] Methods, string? EmailHint);
public record MfaVerifyDto(string Ticket, string Method, string Code);
public record MfaTicketDto(string Ticket);
public record MfaPasswordDto(string Password);
public record MfaCodeDto(string Code);
/// <summary>Turning on an authenticator app: the code plus the account password (same proof as removing a factor).</summary>
public record MfaEnableDto(string Code, string? Password);
public record PasskeyDto(int Id, string Name, DateTime CreatedAt, DateTime? LastUsedAt);
public record MfaStatusDto(bool TotpEnabled, bool EmailEnabled, bool EmailAvailable, int RecoveryCodesLeft);
public record PasskeyStatusDto(bool Available, List<PasskeyDto> Passkeys);
public record TotpSetupDto(string Secret, string Uri);
public record MfaRecoveryCodesDto(List<string>? RecoveryCodes);
public record PasskeyNameDto(string Name);
public record MfaOfferSnoozeDto(bool Forever = false);

// ---- Synced display preferences ----
public record PreferencesDto(int UserId, Dictionary<string, string> Values);

// ---- Problem feedback: likes and "this problem is wrong" reports ----
public record ProblemFeedbackDto(int Likes, bool Liked, bool Reported);
public record ProblemReportCreateDto(string Category, string Message);
public record ProblemReportRowDto(int Id, string Kind, string ProblemTitle, string? ProblemSlug, string? BoardSlug, int? BankProblemId, int? ProblemId,
    string Category, string Message, string Status, string Note, DateTime CreatedAt, DateTime? ResolvedAt,
    string ReporterName, string? ReporterEmail, string? ResolvedByName);
public record ProblemReportPageDto(int Total, int Page, int PageSize, int OpenTotal, List<ProblemReportRowDto> Rows);
public record ProblemReportReviewDto(string Status, string? Note);
public record OpenReportCountsDto(Dictionary<int, int> Bank, Dictionary<int, int> Board);
public record PreferencesPatchDto(Dictionary<string, string?> Values);

// ---- Sign in with Google ----
public record GoogleTicketDto(string Ticket);
public record GooglePendingDto(string Email, string Name);
public record GoogleLinkDto(string Ticket, string Password);
public record GoogleRegisterDto(string Ticket, string? DisplayName, string? Role, string? TeacherCode);
public record GoogleStatusDto(bool Linked, string? Email);
public record SetPasswordDto(string NewPassword);

// ---- Forgot / reset password ----
/// <summary>PasswordReset / EmailVerification are available when outgoing email is configured;
/// RequireVerifiedEmail means unverified accounts are locked to the verification screen.</summary>
public record AuthConfigDto(bool PasswordReset, bool EmailVerification = false, bool RequireVerifiedEmail = false, bool Passkeys = false, bool Google = false,
    string? Build = null, string? BuiltAt = null,   // short commit hash + UTC build time, shown in the footer
    string? TurnstileSiteKey = null);                // set while the Turnstile human check is on
public record VerifyEmailDto(string Token);
public record ForgotPasswordDto(string Email, string? TurnstileToken = null);
public record ResetPasswordDto(string Token, string NewPassword);
public record AdminResetLinkDto(string Url, DateTime ExpiresAt);
public record UpdateProfileDto(string DisplayName);
/// <summary>KeepPublicProblems: the account's public practice problems stay, under "Deleted user" (everything else of theirs goes).</summary>
public record DeleteAccountDto(string Password, bool DeleteOwnedBoards = false, bool KeepPublicProblems = true);

// ---- Boards ----
public record CreateBoardDto(string Title, int? OrganizationId = null);
public record JoinBoardDto(string Code);
public record UpdateBoardDto(bool? ExamMode, bool? ProtectContent, bool? LecturingMode, string? Tags = null, bool? AllowProposals = null, bool? BlockPaste = null, bool? NoAiHints = null, string? AllowedIps = null);
public record BoardDto(int Id, string Slug, string Title, string JoinCode, bool ExamMode, bool ProtectContent, bool LecturingMode, bool IsOwner, string Role, int MemberCount, int ProblemCount, int? OrganizationId = null, string? OrganizationName = null, string Tags = "", bool AllowProposals = true, bool BlockPaste = false, bool NoAiHints = false, string AllowedIps = "");

/// <summary>CanBeTeacher (staff only): the account is a Teacher's, so the owner may lift this student membership to teacher.</summary>
public record MemberDto(int UserId, string DisplayName, string Role, bool HiddenByTeacher, bool CanBeTeacher = false);
public record UpdateMemberDto(bool HiddenByTeacher);

// ---- Problems ----
public record TestCaseDto(int Id, string Stdin, string ExpectedStdout, bool IsSample, int Points, int Position);
public record UpsertTestCaseDto(int? Id, string Stdin, string ExpectedStdout, bool IsSample, int Points, int Position);
public record UpsertProblemDto(
    string Title,
    string StatementMarkdown,
    string AllowedLanguages,             // csv of "c"/"cpp"; empty => all languages allowed
    int TimeLimitMs,
    int MemoryLimitKb,
    int Position,
    string? Tags,
    string? Level,
    List<UpsertTestCaseDto>? TestCases,   // null => leave test cases untouched
    string? BannedHeaders = null,         // comma-separated headers a submission may not #include
    string? BannedSymbols = null,         // comma-separated identifiers it may not use
    string? InputFileName = null,         // set => stdin is written to this file instead of piped
    // Only read when a BOARD problem is created: where it goes and whether students may see it, from the first moment.
    int? GroupId = null, bool? Hidden = null);

public record UpdateProblemVisibilityDto(bool Hidden);
/// <summary>A board problem whose bank source has changed since it was copied. Locked = students already submitted, so an update makes a new version.</summary>
public record BankUpdateDto(string Slug, bool Locked);
public record BankShareDto(int UserId, string DisplayName, string Email);
public record AddBankShareDto(string Email);
public record ReorderProblemsDto(List<string> Order);   // problem slugs, board's new top-to-bottom order

/// <summary>Per-problem submission aggregate for the staff Problems page — computed
/// straight from Submissions, independent of Problem.Hidden (which only affects
/// student-facing visibility, not staff-facing stats).</summary>
public record ProblemStatDto(int ProblemId, int Submissions, int Accepted, double AcceptRate, int SolvedCount);

/// <summary>Full problem view for the board owner/teacher.</summary>
public record ProblemDto(
    int Id, string Slug, int BoardId, string Title, string StatementMarkdown, string AllowedLanguages,
    int TimeLimitMs, int MemoryLimitKb, int Position,
    string Tags, string Level, bool GeneratedByAi,
    List<TestCaseDto> TestCases, string? BannedHeaders, string? BannedSymbols, string? InputFileName = null,
    bool Hidden = false, int? GroupId = null);

/// <summary>Problem view for a student: only sample tests exposed.</summary>
public record StudentProblemDto(
    int Id, string Slug, int BoardId, string Title, string StatementMarkdown, string AllowedLanguages,
    int TimeLimitMs, int MemoryLimitKb, int Position,
    string Tags, string Level, bool GeneratedByAi,
    List<TestCaseDto> SampleTests, string? BannedHeaders, string? BannedSymbols, string? InputFileName = null,
    int? GroupId = null,
    bool ExamMode = false,      // effective exam mode for this problem (its group's, or the board's if ungrouped)
    bool Closed = false,        // its group's close time has passed: readable, but submissions are refused
    bool BlockPaste = false, bool NoAiHints = false,   // effective, like ExamMode
    DateTime? ClosesAt = null, DateTime? ServerNow = null);   // the group's close time while it is still ahead, and the server clock to count down against

// ---- Problem groups (one-level folders/sessions on a board) ----
/// <summary>State is "Upcoming" (before OpensAt), "Closed" (after ClosesAt) or "Open".</summary>
public record ProblemGroupDto(
    int Id, string Title, int Position, bool Hidden, bool ExamMode,
    DateTime? OpensAt, DateTime? ClosesAt, string State, int ProblemCount, bool BlockPaste = false, bool NoAiHints = false, bool Archived = false, string AllowedIps = "");
// BlockPaste / NoAiHints / Archived null = leave as it is (off on a new group).
public record UpsertProblemGroupDto(string Title, bool Hidden, bool ExamMode, DateTime? OpensAt, DateTime? ClosesAt, bool? BlockPaste = null, bool? NoAiHints = null, bool? Archived = null, string? AllowedIps = null);
public record ReorderGroupsDto(List<int> Order);   // group ids, new top-to-bottom order
public record MoveProblemDto(int? GroupId);        // null => ungrouped

/// <summary>Admin / org-admin bulk action over many boards at once: create the same groups on
/// each and/or copy the same bank problems into each. Idempotent per board — a group whose
/// title already exists, or a bank problem already copied there, is skipped.</summary>
public record BulkAddDto(
    List<string> Slugs,
    List<UpsertProblemGroupDto>? Groups,
    List<int>? BankProblemIds,
    string? ProblemGroupTitle);   // put the copied problems in the group with this title (created if missing); null => ungrouped
public record BulkAddBoardRow(string Slug, string Title, int GroupsAdded, int GroupsSkipped, int ProblemsAdded, int ProblemsSkipped, string? Error);
public record BulkAddResult(int BoardsUpdated, int BoardsFailed, List<BulkAddBoardRow> Rows);

// ---- Problem bank ----
public record BankSummaryDto(
    int Id, string Slug, string Title, string AllowedLanguages, string Level, string Tags, bool IsPublic,
    bool Mine, string OwnerName, int TestCount, int SampleCount, DateTime UpdatedAt, bool GeneratedByAi,
    bool PendingReview, string? ReviewNote = null, int? RevisionOfId = null, string? RevisionSlug = null);

public record BankProblemDto(
    int Id, string Slug, string Title, string StatementMarkdown, string AllowedLanguages,
    int TimeLimitMs, int MemoryLimitKb, string Level, string Tags, bool IsPublic, bool GeneratedByAi,
    bool PendingReview, bool Mine, string OwnerName, DateTime UpdatedAt,
    List<TestCaseDto> TestCases, string? BannedHeaders, string? BannedSymbols, string? InputFileName = null,
    string? ReviewNote = null);   // full set only for the owner; samples only otherwise

// ---- Student/teacher problem proposals ----
public record ProposeDto(string? Note);
public record ProposalReviewDto(string? Reason);
/// <summary>A proposal as the board owner reviews it (all tests are shown — approving copies them all).</summary>
public record BoardProposalDto(
    int Id, string BankSlug, string Title, string Level, string Tags, string StatementMarkdown,
    string AllowedLanguages, string Status, string ProposerName, string? Note, string? ReviewNote,
    DateTime CreatedAt, List<TestCaseDto> TestCases,
    string? InputFileName = null, string? BannedHeaders = null, string? BannedSymbols = null);
/// <summary>A proposal as its proposer sees it.</summary>
public record MyProposalDto(
    int Id, string BoardSlug, string BoardTitle, string Status, string? Note, string? ReviewNote, DateTime CreatedAt,
    string BankSlug = "");

public record UpsertBankProblemDto(
    string Title, string StatementMarkdown, string AllowedLanguages,
    int TimeLimitMs, int MemoryLimitKb, string? Level, string Tags, bool IsPublic,
    List<UpsertTestCaseDto>? TestCases,   // null => leave test cases untouched
    string? BannedHeaders = null,
    string? BannedSymbols = null,
    string? InputFileName = null);

// ---- Admin ingest (token-authed, for scripting the problem bank) ----
public record AdminTestInput(string Stdin, string ExpectedStdout, bool? IsSample, int? Points, int? Position);
public record AdminBankProblemInput(
    string Title,
    string StatementMarkdown,
    string? AllowedLanguages,  // csv of "c"/"cpp"; empty/null => all languages
    string? Level,             // Easy | Medium | Hard  (default Medium)
    string? Tags,
    int? TimeLimitMs,
    int? MemoryLimitKb,
    bool? IsPublic,            // default true
    List<AdminTestInput>? Tests,
    string? BannedHeaders = null,
    string? BannedSymbols = null,
    string? InputFileName = null);
public record AdminIngestDto(
    string? OwnerEmail,        // an existing Teacher; default = first teacher
    bool? ReplaceExisting,     // default true: upsert by (owner, title)
    List<AdminBankProblemInput> Problems);
public record AdminBankRow(int Id, string Title, string AllowedLanguages, string Level, string Tags,
    bool IsPublic, int TestCount, int SampleCount, DateTime UpdatedAt);
public record AdminIngestResultDto(
    List<AdminBankRow> Created, List<AdminBankRow> Updated, List<string> Errors);

// ---- Admin panel (cookie-authed, Admin:Emails) ----
public record AdminUserRow(int Id, string Email, string DisplayName, string Role, bool IsAdmin,
    int Xp, DateTime CreatedAt, int OwnedBoards, int Submissions, bool EmailVerified = true, bool MfaEnabled = false, bool HasPasskey = false);
/// <summary>Sign-in security headcount across every active user (not just the current page).</summary>
public record AdminUserSecurityStats(int Users, int EmailVerified, int Mfa, int Passkey);
public record AdminUserPageDto(List<AdminUserRow> Rows, int Total, int Page, int PageSize, AdminUserSecurityStats? Stats = null);

public record AdminAiUsageBucket(int Calls, long PromptTokens, long CompletionTokens, long TotalTokens);
public record AdminAiUsageRow(int UserId, string Email, string DisplayName,
    AdminAiUsageBucket Today, AdminAiUsageBucket Month, AdminAiUsageBucket AllTime);
public record AdminAiUsagePageDto(List<AdminAiUsageRow> Rows, int Total, int Page, int PageSize);

public record AdminProblemTest(string Stdin, string ExpectedStdout, bool IsSample, int Points, int Position);
public record AdminProblemItem(
    string OwnerEmail, string Title, string StatementMarkdown, string AllowedLanguages, string Level,
    string Tags, int TimeLimitMs, int MemoryLimitKb, bool IsPublic, bool GeneratedByAi,
    string? BannedHeaders, string? BannedSymbols, List<AdminProblemTest> Tests, string? InputFileName = null,
    string? Slug = null);   // the stable key for an import; without it the owner's email + title is used
public record AdminProblemBundle(int Version, DateTime ExportedAt, List<AdminProblemItem> Problems);
public record AdminImportResult(int Created, int Updated, int Skipped, List<string> Errors);

// ---- Admin: browse all boards ----
public record AdminBoardRow(int Id, string Slug, string Title, string OwnerEmail, string OwnerName,
    int MemberCount, int ProblemCount, DateTime CreatedAt);

// ---- Admin: trash (soft-deleted rows; admin restore/purge has no time limit) ----
public record AdminTrashUserRow(int Id, string Email, string DisplayName, DateTime DeletedAt);
public record AdminTrashBoardRow(string Slug, string Title, string OwnerEmail, DateTime DeletedAt);
public record AdminTrashProblemRow(string Slug, string Title, string BoardSlug, string BoardTitle, DateTime DeletedAt);
public record AdminTrashBankRow(string Slug, string Title, string OwnerEmail, DateTime DeletedAt);
public record AdminTrashBulkDto(List<string> Ids);
public record AdminTrashBulkResult(int Count, List<string> Errors);

/// <summary>Generic paged-list envelope — shared by trash and the audit log.</summary>
public record AdminPageDto<T>(List<T> Rows, int Total, int Page, int PageSize);

// ---- Admin: audit log ----
public record AdminAuditLogRow(int Id, DateTime CreatedAt, string ActorEmail, string Action,
    string TargetType, int TargetId, string TargetLabel);

// ---- Admin: every submission, platform-wide (/admin/submissions) — board AND practice ----
public record AdminSubmissionRow(int Id, DateTime CreatedAt, string Verdict, double Score,
    int RuntimeMs, int MemoryKb, string? Language,
    int UserId, string UserEmail, string UserDisplayName,
    string ProblemTitle, string? BoardSlug, string? BoardTitle,
    string Source = "Board",   // "Board" | "Practice" — Practice has no BoardSlug/BoardTitle
    // Problem.Slug (Board) or BankProblem.Slug (Practice) — links the row to its solve page:
    // /boards/{BoardSlug}/problems/{ProblemSlug} or /practice/{ProblemSlug}.
    string? ProblemSlug = null);

/// <summary>One flagged pair from PlagiarismService — a heuristic similarity signal, not
/// proof of copying (see its class doc for the caveats).</summary>
public record PlagiarismProblemDto(int Id, string Title);
public record PlagiarismPairDto(
    int ProblemId, string ProblemTitle,
    int UserAId, string UserAName, int SubmissionAId,
    int UserBId, string UserBName, int SubmissionBId,
    double Similarity);

/// <summary>Three or more students on one problem linked by similar code (see PlagiarismService), shown as one card instead of a pile of pairs.</summary>
public record PlagiarismMemberDto(int UserId, string UserName, int SubmissionId);
public record PlagiarismGroupDto(
    int ProblemId, string ProblemTitle, List<PlagiarismMemberDto> Members,
    double MaxSimilarity, double MinSimilarity, double AvgSimilarity,
    List<PlagiarismPairDto> StrongestPairs);

/// <summary>Groups of three or more, plus the pairs that are not part of any group.</summary>
public record PlagiarismResultDto(List<PlagiarismGroupDto> Groups, List<PlagiarismPairDto> Pairs);

// ---- Admin: dashboard (overview landing tab) ----
public record AdminDashboardDto(
    int TotalUsers, int TeacherCount, int StudentCount, int AdminCount,
    int TotalBoards, int TotalProblems, int TotalBankProblems,
    int TotalSubmissions, int AcceptedSubmissions,
    int PendingAiReview, int TrashCount,
    AdminAiUsageBucket AiToday, AdminAiUsageBucket AiMonth,
    List<AdminAuditLogRow> RecentActivity);

// ---- Admin: dashboard charts ----
public record AdminTopicStatDto(string Tag, int Attempts, int Accepted, double AcceptRate);

// ---- Admin: dashboard engagement/AI-usage charts with a selectable granularity ----
// PeriodStart is "yyyy-MM-dd" for week/day, or a full ISO datetime (UTC, on the hour) for hour.
public record AdminEngagementPointDto(string PeriodStart, int ActiveUsers, int Submissions);
public record AdminAiEngagementPointDto(string PeriodStart, int Calls, long TotalTokens);

// ---- Student: personal dashboard, aggregated across every board + practice/bank ----
public record StudentDashboardDto(
    int Xp, int Level, int LevelStartXp, int NextLevelXp, int SolvedCount,
    int Rank, int RankedUsers, int BoardsJoined, int TotalAttempts, int AcceptedAttempts, int Streak,
    int LongestStreak = 0, int MaxSolvedInADay = 0);
public record MyWeeklyStatDto(string WeekStart, int Attempts, int Solved);
public record MyEngagementPointDto(string PeriodStart, int Attempts, int Solved);

// ---- Teacher: one board's own stats (Board.vue staff panel) ----
public record BoardStatsDto(
    int TotalStudents, int TotalProblems, int TotalSubmissions, int AcceptedSubmissions,
    List<AdminTopicStatDto> Topics);

// ---- Admin: role / admin-flag management ----
public record AdminChangeRoleDto(string Role);   // "Teacher" | "Student"

// ---- Admin: bulk user delete ----
public record AdminBulkDeleteUsersDto(List<int> Ids);
public record AdminBulkDeleteUsersResult(int Deleted, List<string> Errors);

// ---- Admin: bulk board archive ----
public record AdminBulkArchiveDto(List<string> Slugs);
public record AdminBulkArchiveResult(int Archived, List<string> Errors);

// ---- Admin: system status ----
public record AdminSystemStatusDto(
    string SandboxMode, bool BwrapUsable, bool SandboxRequired,
    string JudgeQueueBackend, string RealtimeBackend,
    bool RedisConfigured, bool? RedisConnected,
    long? PendingJudgeJobs, bool DatabaseOk, DateTime CheckedAt,
    string GccVersion, string GppVersion,
    bool LspEnabled, int JudgeRateLimitMs,
    // Read-only — fixed at deploy time (appsettings.json), shown for visibility only.
    int JudgeMaxConcurrent, int JudgeCompileTimeoutMs, int JudgeQueueCapacity,
    int LspMaxConcurrent, int LspIdleTimeoutSeconds, int LspMemoryLimitMb,
    // Host-local only — see SysstatService's doc comment on the multi-instance caveat.
    bool SysstatInstalled, string Hostname,
    int StudentMaxProblems = 50, int ImageMaxKb = 1024, int ImageMaxPerUser = 100, int NotificationReadRetentionDays = 7,
    bool LspShared = false, int LspSharedSessions = 0, int LspSharedMax = 40, int LspSharedProcesses = 0, int LspSharedMaxProcesses = 1,
    int BoardCodeRetentionDays = 365, int PracticeCodeRetentionDays = 180, int DeletedUserRetentionDays = 90, bool JourneyEnabled = true,
    bool LspDefaultOn = false, int LspSharedMaxSessions = 40);

// ---- Admin: sysstat (sar) CPU/memory history — one instance's own host only ----
public record SysstatPointDto(string Time, double Value);
public record LspUsagePointDto(string Time, int Students, int Processes, int RssMb = 0);
public record LspUsageDto(int Hours, int StepMinutes, int PeakStudents, string? PeakAt, List<LspUsagePointDto> Points, int PeakRssMb = 0, string? PeakRssAt = null);

public record SysstatResultDto(string Hostname, string Metric, List<SysstatPointDto> Points);
public record SysstatDayDto(string Start, double Avg, double Max, int Samples);
public record SysstatDailyDto(string Hostname, string Metric, List<SysstatDayDto> Days);

/// <summary>Board and practice submissions in one stretch of a day.</summary>
public record AdminDayWindowDto(int ActiveUsers, int Submissions, int Accepted);
public record AdminActiveBoardDto(string Slug, string Title, int Students, int Submissions, int Accepted, DateTime LastAt);
/// <summary>Today so far (the caller's local day), the same stretch one week earlier, and today's busiest boards.</summary>
public record AdminTodayDto(AdminDayWindowDto Today, AdminDayWindowDto WeekAgo, List<AdminActiveBoardDto> Boards);

/// <summary>Time from submit to verdict (queue wait + compile + run), bucketed by hour (UTC).</summary>
public record AdminJudgeLatencyBucket(DateTime HourUtc, int Count, double AvgSeconds, double P95Seconds, double MaxSeconds);
/// <summary>Unfinished = still Queued/Running after more than 2 minutes: judging takes a fraction of a second, so those
/// jobs were lost (typically when the app restarted with submissions waiting) and their students see "still checking".</summary>
public record AdminJudgeLatencyDto(int Hours, int Slots, long? PendingNow, int Total, double P95Seconds, List<AdminJudgeLatencyBucket> Buckets,
    int Unfinished = 0, double OldestUnfinishedSeconds = 0);

/// <summary>The judge/LSP knobs editable from /admin/reports — see PlatformRuntimeSettings.</summary>
/// <summary>One notification kind in the user's own settings: what the platform allows and what they chose.</summary>
public record NotifyKindDto(string Kind, string Label, bool PlatformOff, bool EmailAllowed, bool Bell, bool Email, bool Locked);
public record NotifySettingsDto(List<NotifyKindDto> Kinds, bool EmailAvailable, bool EmailVerified);
public record NotifyChoiceDto(string Kind, bool Bell, bool Email);
/// <summary>Platform-wide: a kind can be switched off for everyone, and email can be allowed per kind.</summary>
public record AdminNotifyKindDto(string Kind, string Label, bool Enabled, bool Email, bool Locked = false);
public record AdminNotifyKindsDto(List<AdminNotifyKindDto> Kinds, bool EmailConfigured);

public record AdminRuntimeConfigDto(bool LspEnabled, int JudgeRateLimitMs, int StudentMaxProblems = 50, int ImageMaxKb = 1024, int ImageMaxPerUser = 100, int NotificationReadRetentionDays = 7, bool LspShared = false,
    int BoardCodeRetentionDays = 365, int PracticeCodeRetentionDays = 180, int DeletedUserRetentionDays = 90, bool JourneyEnabled = true,
    bool? LspDefaultOn = null,
    // null = leave as it is (a client that does not know these fields must not pin the limits).
    int? LspMaxConcurrent = null, int? LspIdleTimeoutSeconds = null, int? LspMemoryLimitMb = null, int? LspSharedMaxSessions = null, int? LspSharedMaxProcesses = null);

/// <summary>Which groups must use two-step verification, plus how many accounts in each still lack it
/// (so the admin sees the impact before switching a group on).</summary>
public record AdminMfaPolicyDto(bool RequireAdmin, bool RequireOrgAdmin, bool RequireTeacher,
    int AdminsWithout = 0, int OrgAdminsWithout = 0, int TeachersWithout = 0);

// ---- Admin: AI-generated problem review queue ----
public record AdminAiReviewTest(string Stdin, string ExpectedStdout, bool IsSample, int Points = 1, int Position = 0);
public record AdminAiReviewRow(
    string Slug, string Title, string OwnerEmail, string OwnerName, string Level, string Tags,
    string AllowedLanguages, string StatementMarkdown, int TimeLimitMs, int MemoryLimitKb,
    List<AdminAiReviewTest> Tests, DateTime CreatedAt, int Id = 0,
    string? InputFileName = null, string? BannedHeaders = null, string? BannedSymbols = null, bool GeneratedByAi = false,
    string? RevisionOfSlug = null, string? RevisionOfTitle = null);
public record AdminAiReviewActionDto(string? Reason);

// ---- Admin: AI kill-switch, quotas, per-user overrides ----
public record AiGlobalSettingsDto(bool Paused, string? PausedReason, int DailyQuotaStudent, int DailyQuotaTeacher);
public record AiUserOverrideDto(int UserId, string Email, string DisplayName, int? DailyQuotaOverride, bool Banned);
public record AiSetUserOverrideDto(int? DailyQuotaOverride, bool Banned);

// ---- AI: which provider/credential to bill (platform default, or one org's own) ----
// ApiKey is never returned once saved — HasApiKey + a short preview only. BaseUrl/Model/
// GenerateModel round-trip in plain text (not secret); empty/null clears that field's
// override (falls through to the next layer — see AiProviderRuntime).
public record AiProviderConfigDto(bool HasApiKey, string? ApiKeyPreview, string? BaseUrl, string? Model, string? GenerateModel);
public record AiSetProviderConfigDto(string? ApiKey, string? BaseUrl, string? Model, string? GenerateModel);
public record AiFallbackViewDto(string Id, string? BaseUrl, string Model, string? KeyPreview);
public record AiExtrasDto(int? MaxTokens, string? ReasoningEffort, string? ReviewModel, List<AiFallbackViewDto> Fallbacks, string? JobEffort = null);
public record AiFallbackEditDto(string? Id, string? ApiKey, string? BaseUrl, string? Model);
public record AiExtrasUpdateDto(int? MaxTokens, string? ReasoningEffort, string? ReviewModel, List<AiFallbackEditDto>? Fallbacks, string? JobEffort = null);

// ---- Admin: bulk user import (CSV) ----
public record AdminUserImportRequest(string Csv, string? BoardSlug, string? DefaultRole);
public record AdminUserImportRow(
    string Email, string DisplayName, string Role, bool Created, bool AddedToBoard,
    string? GeneratedPassword, string? Error);
public record AdminUserImportResult(int Created, int Existing, int Errors, List<AdminUserImportRow> Rows);

// ---- Practice (students solve bank problems) ----
public record PracticeSummaryDto(
    int Id, string Slug, string Title, string AllowedLanguages, string Level, string Tags,
    string MyVerdict, double MyBestScore, bool Solved,
    int SubmissionCount = 0, double AcRate = 0,    // across every user, not just the caller
    int Likes = 0, bool Liked = false);

public record PracticePageDto(
    int Total, int Solved, int Page, int PageSize, List<PracticeSummaryDto> Items);

public record TopicProgressDto(string Tag, int Total, int Solved, int Attempted);
public record RecommendationDto(int Id, string Slug, string Title, string AllowedLanguages, string Level, string Tags, string Reason);
public record PracticeGuideDto(
    List<TopicProgressDto> Topics, List<RecommendationDto> Recommended,
    string Source, bool AiAvailable);   // Source: "heuristic" | "ai"

public record PracticeProblemDto(
    int Id, string Slug, string Title, string StatementMarkdown, string AllowedLanguages,
    int TimeLimitMs, int MemoryLimitKb, string Level, string Tags,
    List<TestCaseDto> SampleTests, bool Solved, string? BannedHeaders, string? BannedSymbols, string? InputFileName = null,
    bool IsPublic = true,   // false = the author's own draft: no likes/reports/AI hints
    string? AuthorName = null);   // who wrote it (display name); null when unknown or the account is gone

public record BankSubmissionDto(
    int Id, int BankProblemId, string Status, string Verdict,
    int RuntimeMs, int MemoryKb, double Score, string CompilerOutput,
    DateTime CreatedAt, DateTime? JudgedAt, string? Code, string Language, int XpAwarded = 0,
    string? FailedTest = null,   // staff-only — see Mapping.ToDto
    int? PreviousSubmissionId = null,   // this author's previous attempt at the same problem, if any
    int? NextSubmissionId = null,       // ...and the one right after this one, if any
    bool CodePurged = false);           // the retention sweep removed the code (Code is null then)

// ---- Submissions ----
// Language: "c" | "cpp" override. LocalDay: client's local calendar day ("yyyy-MM-dd"), for daily-streak bucketing.
public record SubmitDto(string Code, string? Language = null, string? LocalDay = null);
public record UpdateSubmissionDto(bool HiddenByStudent);
public record SubmissionDto(
    int Id, int ProblemId, int UserId, string AuthorName,
    string Status, string Verdict, int RuntimeMs, int MemoryKb, double Score,
    bool HiddenByStudent, bool Mine, string? Code, string CompilerOutput,
    DateTime CreatedAt, DateTime? JudgedAt, string Language,
    string? FailedTest = null,   // staff-only — see Mapping.ToDto
    int XpAwarded = 0,
    int? PreviousSubmissionId = null,   // this author's previous attempt at the same problem, if any
    int? NextSubmissionId = null,       // ...and the one right after this one, if any
    bool CodePurged = false);           // the retention sweep removed the code (Code is null then)

// ---- Live board / progress grid ----
public record ProgressCellDto(
    int UserId, int ProblemId,
    string Verdict,        // "None" if never attempted
    double Score,
    int Attempts,
    bool Redacted,         // true => viewer may only see that an attempt exists
    bool Latest,           // latest submission is Accepted
    DateTime LastAt,       // time of the latest submission
    int? LatestSubmissionId = null);   // null when Redacted — fetch GET /api/submissions/{id} for full code

/// <summary>Staff-only: how deep a student is into the AI tutor's hints on one problem right now (1..4). No text, just the level.</summary>
public record HintSignalDto(int UserId, int ProblemId, int Level, DateTime LastAt);

/// <summary>Staff-only: what is worth a look about the addresses one student used in one exam scope (a group, or 0 = ungrouped problems).
/// Outside = an address outside the scope's allowed networks; SharedWith = other students seen at one of the same addresses
/// (only counted when the scope names no networks). A hint for the teacher, not proof.</summary>
public record IpFlagDto(int UserId, int GroupId, string? GroupTitle, List<string> Ips, bool Outside, int SharedWith);

public record ProgressBoardDto(
    int BoardId,
    bool ExamMode,
    bool ViewerIsStaff,
    List<MemberDto> Students,
    List<ProblemSummaryDto> Problems,
    List<ProgressCellDto> Cells,
    List<HintSignalDto>? Hints = null,   // staff only — null for a student
    List<IpFlagDto>? IpFlags = null);    // staff only

public record ProblemSummaryDto(int Id, string Slug, string Title, int Position, int TimeLimitMs, int MemoryLimitKb, string AllowedLanguages, string Tags, string Level,
    int? GroupId = null, string? GroupTitle = null, bool ExamMode = false);

// ---- Padlet-style wall ----
public record ReactionDto(string Emoji, int Count, bool Mine, int New = 0);   // New: reactions by others since the author last saw (author only)
public record CommentDto(int Id, int UserId, string AuthorName, string Body, DateTime CreatedAt, bool CanDelete, bool IsNew = false);

public record WallPostDto(
    int PostId,
    int ProblemId,
    int UserId,
    string AuthorName,
    string Note,
    bool Mine,
    bool Redacted,            // peer post hidden -> show only that it exists
    bool HiddenByStudent,     // author's own "hide from peers" state (for the toggle)
    string Verdict,           // "None" if not yet judged / no submission
    double Score,
    int Attempts,
    int RuntimeMs,
    int MemoryKb,
    string Language,
    string? CodePreview,      // first lines of latest submission, null when not visible
    int? LatestSubmissionId,  // fetch GET /api/submissions/{id} for the full, untruncated code
    DateTime UpdatedAt,
    List<ReactionDto> Reactions,
    List<CommentDto> Comments,
    int NewActivity = 0);     // author only: reactions + comments by others since the author last saw

public record WallDto(
    int BoardId,
    bool ExamMode,
    bool ViewerIsStaff,
    List<ProblemSummaryDto> Problems,
    List<WallPostDto> Posts);

public record NoteDto(string Note);

// ---- In-app notifications (reactions / comments on my wall post) ----
public record NotificationDto(
    int Id, string Kind, string BoardSlug, string BoardTitle, int ProblemId, string ProblemTitle, int PostId,
    string ActorName, bool ActorIsStaff, string? Emoji, string? Snippet, int Count, DateTime CreatedAt, bool Read,
    string? Link = null);   // report kinds: the page to open
/// <param name="Total">How many notifications the caller has in all (the list is paged), so the bell can offer "load more".</param>
public record NotificationListDto(int Unread, List<NotificationDto> Items, int Total = 0);
public record ReactDto(string Emoji);
public record CommentBodyDto(string Body);

// ---- LTI 1.3 (Learning Tools Interoperability) — admin platform registry ----
public record AdminLtiPlatformDto(
    int Id, string Name, string Issuer, string ClientId, string DeploymentIds,
    string AuthLoginUrl, string AuthTokenUrl, string JwksUrl, bool Enabled, DateTime CreatedAt,
    int? OrganizationId, string? OrganizationName);
public record AdminUpsertLtiPlatformDto(
    string Name, string Issuer, string ClientId, string DeploymentIds,
    string AuthLoginUrl, string AuthTokenUrl, string JwksUrl, bool Enabled, int? OrganizationId = null);
/// <summary>Values an LMS admin needs to register BeeCoding as an external tool —
/// shown in the admin LTI tab so they can copy them in.</summary>
public record AdminLtiToolConfigDto(
    string LoginInitiationUrl, string LaunchUrl, string JwksUrl, string DeepLinkingUrl);

// ---- LTI: deep-linking picker (teacher, mid-launch from the LMS) ----
public record LtiDeepLinkContextDto(string PlatformName, bool AcceptsResourceLink);
public record LtiDeepLinkSelectDto(string Token, string? BoardSlug = null, string? BankProblemSlug = null);
public record LtiDeepLinkResultDto(string ReturnUrl, string Jwt);

// ---- Organizations (multi-tenant: separate universities/institutions) ----
public record OrganizationDto(int Id, string Name, string Slug, DateTime CreatedAt, string EmailDomains = "");
public record AdminUpsertOrganizationDto(string Name, string Slug, string? EmailDomains = null);   // null = leave the domains as they are
public record OrgSummaryDto(int MemberCount, int BoardCount);
public record OrgMemberRow(int UserId, string Email, string DisplayName, string OrgRole, DateTime JoinedAt);
public record OrgAddMemberDto(string Email, string OrgRole);   // "Member" | "Admin"
public record OrgSetMemberRoleDto(string OrgRole);
public record OrgBoardRow(int Id, string Slug, string Title, string OwnerEmail, int MemberCount, int ProblemCount, DateTime CreatedAt, string Tags = "");

// ---- Org Admin: bulk member add via CSV (existing accounts only — no signup here) ----
public record OrgMemberImportDto(string Csv);
public record OrgMemberImportRow(string Email, string OrgRole, bool Added, string? Message);
public record OrgMemberImportResult(int Added, int Skipped, int Errors, List<OrgMemberImportRow> Rows, int Invited = 0);

// ---- Org invitations (an org admin offers, the user accepts) ----
public record OrgInviteRow(int Id, int UserId, string Email, string DisplayName, string OrgRole, DateTime CreatedAt);
public record OrgSettingsDto(string EmailDomains);
public record MyOrgInviteDto(int Id, string OrganizationName, string OrgRole, string InvitedBy, DateTime CreatedAt);
public record OrgMembershipDto(int OrganizationId, string Name, string OrgRole);   // not MyOrgDto: ProgressController has its own record of that name

// ---- Org Admin: bulk-create boards, all owned by one existing Teacher, all in this org ----
public record OrgBulkCreateBoardsDto(string OwnerEmail, List<string> Titles);
public record OrgBulkCreateBoardsRow(string Title, bool Created, string? Slug, string? Message);
public record OrgBulkCreateBoardsResult(int Created, int Errors, List<OrgBulkCreateBoardsRow> Rows);
public record OrgAiSettingsDto(bool Paused, string? PausedReason, int DailyQuotaStudent, int DailyQuotaTeacher);
public record OrgDashboardDto(
    int TotalMembers, int TeacherCount, int StudentCount, int AdminCount,
    int TotalBoards, int TotalProblems, int TotalSubmissions, int AcceptedSubmissions,
    AdminAiUsageBucket AiToday, AdminAiUsageBucket AiMonth);

// ---- Ad-hoc run ----
public record RunDto(string Language, string Code, string Stdin,
    int? ProblemId = null, int? BankProblemId = null,   // for per-problem header restrictions
    string? InputFileName = null);                       // scratch runs only: write stdin to this file instead of piping it
public record RunResultDto(
    bool CompileOk, string CompilerOutput,
    string Stdout, string Stderr,
    int RuntimeMs, int MemoryKb,
    bool TimedOut, int ExitCode, int Signal);
