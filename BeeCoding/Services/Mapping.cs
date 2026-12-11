using BeeCoding.Models;

namespace BeeCoding.Services;

public static class Mapping
{
    public static ProblemLevel ParseLevel(string? s) =>
        Enum.TryParse<ProblemLevel>((s ?? "").Trim(), ignoreCase: true, out var l) ? l : ProblemLevel.Medium;

    public static string NormalizeTags(string? tags) =>
        string.Join(',', (tags ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .Select(t => t.Length > 24 ? t[..24] : t)   // 12 tags of at most 24 fit the 300-character column
            .Distinct()
            .Take(12));

    public static SubmissionDto ToDto(Submission s, int viewerUserId, bool canSeeCode, string authorName, bool isStaff = false, int? previousSubmissionId = null, int? nextSubmissionId = null)
    {
        bool mine = s.UserId == viewerUserId;
        return new SubmissionDto(
            s.Id, s.ProblemId, s.UserId, authorName,
            s.Status.ToString(), s.Verdict.ToString(),
            s.RuntimeMs, s.MemoryKb, s.Score,
            s.HiddenByStudent, mine,
            (mine || canSeeCode) && s.CodePurgedAt is null ? s.Code : null,
            (mine || canSeeCode) ? s.CompilerOutput : "",
            s.CreatedAt, s.JudgedAt, s.Language ?? "",
            // Staff-only, and *not* granted just by "mine" — a hidden test's expected
            // output must never reach the student whose submission it is either.
            isStaff ? s.FailedTest : null,
            s.XpAwarded, previousSubmissionId, nextSubmissionId, s.CodePurgedAt != null);
    }

    public static TestCaseDto ToDto(TestCase t) =>
        new(t.Id, t.Stdin, t.ExpectedStdout, t.IsSample, t.Points, t.Position);

    public static ProblemDto ToOwnerDto(Problem p) => new(
        p.Id, p.Slug, p.BoardId, p.Title, p.StatementMarkdown, p.AllowedLanguages,
        p.TimeLimitMs, p.MemoryLimitKb, p.Position, p.Tags, p.Level.ToString(), p.GeneratedByAi,
        p.TestCases.OrderBy(t => t.Position).ThenBy(t => t.Id).Select(ToDto).ToList(), p.BannedHeaders, p.BannedSymbols, p.InputFileName,
        p.Hidden, p.GroupId);

    /// <summary>What a board student gets as JSON. The statement and the samples' expected output are NOT in it: they reach the student only as the
    /// protected image (StatementController), so the Network tab or a script cannot read them as text. Sample inputs stay, to fill the Run box.</summary>
    public static StudentProblemDto ToStudentDto(Problem p, Board? board = null, bool closed = false) => new(
        p.Id, p.Slug, p.BoardId, p.Title, "", p.AllowedLanguages,
        p.TimeLimitMs, p.MemoryLimitKb, p.Position, p.Tags, p.Level.ToString(), p.GeneratedByAi,
        p.TestCases.Where(t => t.IsSample).OrderBy(t => t.Position).ThenBy(t => t.Id).Select(t => new TestCaseDto(t.Id, t.Stdin, "", true, t.Points, t.Position)).ToList(), p.BannedHeaders, p.BannedSymbols, p.InputFileName,
        p.GroupId,
        p.Group?.ExamMode ?? board?.ExamMode ?? false, closed,
        p.Group?.BlockPaste ?? board?.BlockPaste ?? false, p.Group?.NoAiHints ?? board?.NoAiHints ?? false,
        !closed && p.Group is { Archived: false, ClosesAt: { } c } ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null, DateTime.UtcNow);

    public static TestCaseDto ToDto(BankTestCase t) =>
        new(t.Id, t.Stdin, t.ExpectedStdout, t.IsSample, t.Points, t.Position);

    public static BankSummaryDto ToSummary(BankProblem b, int viewerUserId, string? revisionSlug = null) => new(
        b.Id, b.Slug, b.Title, b.AllowedLanguages, b.Level.ToString(), b.Tags, b.IsPublic,
        b.OwnerId == viewerUserId, b.Owner?.DisplayName ?? "teacher",
        b.TestCases.Count, b.TestCases.Count(t => t.IsSample), b.UpdatedAt, b.GeneratedByAi, b.PendingReview,
        b.OwnerId == viewerUserId ? b.ReviewNote : null,
        b.OwnerId == viewerUserId ? b.RevisionOfId : null, revisionSlug);

    /// <summary>Hidden test cases are only exposed to the bank problem's owner.</summary>
    public static BankProblemDto ToDto(BankProblem b, int viewerUserId)
    {
        bool mine = b.OwnerId == viewerUserId;
        var tests = b.TestCases
            .Where(t => mine || t.IsSample)
            .OrderBy(t => t.Position).ThenBy(t => t.Id)
            .Select(ToDto).ToList();
        return new(
            b.Id, b.Slug, b.Title, b.StatementMarkdown, b.AllowedLanguages,
            b.TimeLimitMs, b.MemoryLimitKb, b.Level.ToString(), b.Tags, b.IsPublic, b.GeneratedByAi,
            b.PendingReview, mine, b.Owner?.DisplayName ?? "teacher", b.UpdatedAt, tests, b.BannedHeaders, b.BannedSymbols, b.InputFileName,
            mine ? b.ReviewNote : null);
    }

    public static ProblemSummaryDto ToSummary(Problem p, bool examMode = false) =>
        new(p.Id, p.Slug, p.Title, p.Position, p.TimeLimitMs, p.MemoryLimitKb, p.AllowedLanguages, p.Tags, p.Level.ToString(),
            p.GroupId, p.Group?.Title, examMode);

    public static BankSubmissionDto ToDto(BankSubmission s, bool withCode = true, bool isStaff = false, int? previousSubmissionId = null, int? nextSubmissionId = null) => new(
        s.Id, s.BankProblemId, s.Status.ToString(), s.Verdict.ToString(),
        s.RuntimeMs, s.MemoryKb, s.Score, s.CompilerOutput,
        s.CreatedAt, s.JudgedAt, withCode && s.CodePurgedAt is null ? s.Code : null, s.Language ?? "", s.XpAwarded,
        // Staff-only, and *not* granted just by "mine" — a hidden test's expected output
        // must never reach the student whose submission it is either (see Submission.FailedTest).
        isStaff ? s.FailedTest : null,
        previousSubmissionId, nextSubmissionId, s.CodePurgedAt != null);

    // Practice statements are always served as a watermarked image, so the statement text
    // and expected outputs are never sent as JSON (see StatementController.PracticeProblem).
    // Sample *inputs* are still returned so the Run box can be pre-filled — they're already
    // fully visible in the rendered statement image anyway.
    public static PracticeProblemDto ToPracticeDto(BankProblem b, bool solved) => new(
        b.Id, b.Slug, b.Title, "", b.AllowedLanguages,
        b.TimeLimitMs, b.MemoryLimitKb, b.Level.ToString(), b.Tags,
        b.TestCases.Where(t => t.IsSample)
            .OrderBy(t => t.Position).ThenBy(t => t.Id)
            .Select(t => new TestCaseDto(t.Id, t.Stdin, "", true, t.Points, t.Position))
            .ToList(),
        solved, b.BannedHeaders, b.BannedSymbols, b.InputFileName, b.IsPublic,
        b.Owner is { DeletedAt: null } o ? o.DisplayName : null);
}
