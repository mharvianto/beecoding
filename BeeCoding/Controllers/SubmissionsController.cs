using BeeCoding.Data;
using BeeCoding.Models;
using BeeCoding.Services;
using BeeCoding.Services.Judge;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Controllers;

[ApiController]
[Authorize]
public class SubmissionsController(AppDbContext db, BoardService boards, VisibilityService vis,
    IJudgeQueue queue, RateLimiter rate, SubmitCooldown submitCooldown, IBoardNotifier notifier,
    AdminAccess admin, OrgAccess orgAccess) : ApiControllerBase
{
    private readonly AppDbContext _db = db;
    private readonly BoardService _boards = boards;
    private readonly VisibilityService _vis = vis;
    private readonly IJudgeQueue _queue = queue;
    private readonly RateLimiter _rate = rate;
    private readonly SubmitCooldown _submitCooldown = submitCooldown;
    private readonly IBoardNotifier _notifier = notifier;
    private readonly AdminAccess _admin = admin;
    private readonly OrgAccess _orgAccess = orgAccess;

    [HttpPost("api/problems/{problemId:int}/submit")]
    [RequestSizeLimit(BodyLimits.CodeBodyBytes)]
    public async Task<ActionResult<object>> Submit(int problemId, SubmitDto dto)
    {
        var problem = await _db.Problems.Include(p => p.TestCases).Include(p => p.Group).FirstOrDefaultAsync(p => p.Id == problemId);
        if (problem is null) return NotFound();

        var membership = await _boards.GetMembershipAsync(problem.BoardId, UserId);
        if (membership is null) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist
        bool staffSubmitter = _vis.IsStaff(membership.Role) || IsAdminUser(_admin);
        var now = DateTime.UtcNow;
        if (!staffSubmitter && !GroupAccess.StudentVisible(problem, now)) return NotFound();
        if (!staffSubmitter)
            await ExamIps.RecordAsync(_db, await _db.Boards.AsNoTracking().FirstAsync(b => b.Id == problem.BoardId), problem, UserId, ExamIps.Of(HttpContext));
        if (!staffSubmitter && GroupAccess.IsClosed(problem, now))
            return BadRequest("This session is closed — submissions are no longer accepted.");
        if (string.IsNullOrWhiteSpace(dto.Code)) return BadRequest("Code is empty.");
        if (dto.Code.Length > 200_000) return BadRequest("Code is too large.");
        // A rejected language must not use up the rate / cool-down slot.
        var lang = dto.Language is "c" or "cpp" ? dto.Language : Languages.Default(problem.AllowedLanguages);
        if (!Languages.Allows(problem.AllowedLanguages, lang))
            return BadRequest($"This problem only accepts {Languages.Label(problem.AllowedLanguages)}.");
        // Checked before the rate / cool-down slots are used, and before a row is written: a refused submit costs the student nothing.
        if (JudgeQueueStats.IsFull(_queue)) return StatusCode(503, "The judge is busy right now — try again in a moment.");
        if (!_rate.TryAcquire(UserId)) return StatusCode(429, "Slow down a moment and try again.");
        if (!_submitCooldown.TryAcquire(UserId))
            return StatusCode(429, $"Please wait {Math.Ceiling(_submitCooldown.SecondsRemaining(UserId))}s before submitting again.");

        DateOnly? localDay = DateOnly.TryParseExact(dto.LocalDay, "yyyy-MM-dd", out var ld) ? ld : null;
        var sub = new Submission
        {
            ProblemId = problemId,
            UserId = UserId,
            Code = dto.Code,
            Language = lang,
            Status = SubmissionStatus.Queued,
            LocalDay = localDay,
        };
        _db.Submissions.Add(sub);

        // Upsert the wall post for (problem, student) so it exists as soon as they try.
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.ProblemId == problemId && p.UserId == UserId);
        if (post is null)
            _db.Posts.Add(new Post { BoardId = problem.BoardId, ProblemId = problemId, UserId = UserId });
        else
            post.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var tests = problem.TestCases.OrderBy(t => t.Position).ThenBy(t => t.Id)
            .Select(t => new TestSpec(t.Stdin, t.ExpectedStdout, t.Points, t.IsSample)).ToList();
        var queuedAhead = await JudgeQueueStats.PendingAsync(_queue);   // before ours goes in
        await _queue.EnqueueGradeAsync(new GradeJob(
            "board", sub.Id, lang, sub.Code,
            problem.TimeLimitMs, problem.MemoryLimitKb, problem.BannedHeaders, problem.BannedSymbols, tests,
            problem.InputFileName));
        return Accepted(new { submissionId = sub.Id, queuedAhead });
    }

    [HttpGet("api/problems/{problemId:int}/submissions")]
    public async Task<ActionResult<IEnumerable<SubmissionDto>>> ListForProblem(int problemId)
    {
        var problem = await _db.Problems.Include(p => p.Group).FirstOrDefaultAsync(p => p.Id == problemId);
        if (problem is null) return NotFound();

        var board = await _db.Boards.Include(b => b.Members).ThenInclude(m => m.User)
            .FirstOrDefaultAsync(b => b.Id == problem.BoardId);
        if (board is null) return NotFound();
        var viewer = board.Members.FirstOrDefault(m => m.UserId == UserId);
        bool isAdmin = IsAdminUser(_admin);
        if (viewer is null && !isAdmin) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist
        bool staff = viewer is not null ? _vis.IsStaff(viewer.Role) : isAdmin;
        // Same rule as the statement and submit paths: ids are sequential, so a hidden or not-yet-open problem must not be probed.
        if (!staff && !GroupAccess.StudentVisible(problem, DateTime.UtcNow)) return NotFound();
        bool exam = await GroupAccess.ExamModeAsync(_db, board, problemId);

        // shortcut: newest 1000 only — each row carries the code (up to 200 KB), and a busy board would load all of it per page
        // view; raise or page it if staff ever need the full history of one problem here.
        var subs = await _db.Submissions.AsNoTracking()
            .Where(s => s.ProblemId == problemId)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .Take(1000)
            .ToListAsync();

        var membersById = board.Members.ToDictionary(m => m.UserId);
        var result = new List<SubmissionDto>();
        foreach (var s in subs)
        {
            if (s.UserId == UserId)
            {
                result.Add(Mapping.ToDto(s, UserId, canSeeCode: true, viewer?.User?.DisplayName ?? "You", isStaff: staff));
                continue;
            }
            if (!membersById.TryGetValue(s.UserId, out var author)) continue;
            if (!staff && _vis.IsStaff(author.Role)) continue;   // a student never reads a teacher's code (reference solutions), as the grid and wall never list staff
            if (!_vis.CanSeePeerRow(UserId, staff, exam, author)) continue;
            bool full = _vis.CanSeePeerSubmission(UserId, staff, exam, author, s);
            result.Add(Mapping.ToDto(s, UserId, full, author.User!.DisplayName, isStaff: staff));
        }
        return result;
    }

    [HttpGet("api/submissions/{id:int}")]
    public async Task<ActionResult<SubmissionDto>> Get(int id)
    {
        var s = await _db.Submissions.Include(x => x.Problem).ThenInclude(p => p!.Group).Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();

        // This author's own previous/next attempt at the same problem, if any — lets the
        // viewer diff "what changed since last time" and step through the full attempt
        // history (see Previous/NextSubmissionId on SubmissionDto). Exposing the ids alone
        // isn't sensitive: fetching either still re-runs this same authorization check
        // against that submission's own visibility.
        var previousId = await _db.Submissions
            .Where(x => x.UserId == s.UserId && x.ProblemId == s.ProblemId && x.Id < s.Id)
            .OrderByDescending(x => x.Id)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();
        var nextId = await _db.Submissions
            .Where(x => x.UserId == s.UserId && x.ProblemId == s.ProblemId && x.Id > s.Id)
            .OrderBy(x => x.Id)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();

        // The problem (or its board) may since have been soft-deleted — nothing left to
        // check staff-ness against then, but the author can still see their own basics.
        Board? board = null;
        bool staff = false;
        bool orgManages = false;
        if (s.Problem is not null)
        {
            board = await _db.Boards.Include(b => b.Members).ThenInclude(m => m.User)
                .FirstOrDefaultAsync(b => b.Id == s.Problem.BoardId);
            var selfMembership = board?.Members.FirstOrDefault(m => m.UserId == UserId);
            bool isAdminForBoard = IsAdminUser(_admin);
            orgManages = board is not null && await _orgAccess.CanManageBoardAsync(UserId, ActorEmail, board.Id);
            // An org admin sees this board's submissions the way staff do (full code, not
            // just the peer-redacted view) — same reasoning as the platform super admin.
            staff = (selfMembership is not null && _vis.IsStaff(selfMembership.Role)) || isAdminForBoard || orgManages;
        }

        if (s.UserId == UserId)
            return Mapping.ToDto(s, UserId, canSeeCode: true, s.User!.DisplayName, isStaff: staff, previousSubmissionId: previousId, nextSubmissionId: nextId);

        if (board is null) return NotFound();
        var viewer = board.Members.FirstOrDefault(m => m.UserId == UserId);
        if (viewer is null && !IsAdminUser(_admin) && !orgManages) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist

        var author = board.Members.FirstOrDefault(m => m.UserId == s.UserId);
        if (!staff && s.Problem is not null && !GroupAccess.StudentVisible(s.Problem, DateTime.UtcNow)) return NotFound();
        bool exam = await GroupAccess.ExamModeAsync(_db, board, s.ProblemId);
        if (author is null || !_vis.CanSeePeerRow(UserId, staff, exam, author)) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist
        if (!staff && _vis.IsStaff(author.Role)) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist
        bool full = _vis.CanSeePeerSubmission(UserId, staff, exam, author, s);
        return Mapping.ToDto(s, UserId, full, author.User!.DisplayName, isStaff: staff, previousSubmissionId: previousId, nextSubmissionId: nextId);
    }

    /// <summary>Feature 4: a student hides/unhides their own submission from other students.</summary>
    [HttpPatch("api/submissions/{id:int}")]
    public async Task<ActionResult<SubmissionDto>> Update(int id, UpdateSubmissionDto dto)
    {
        var s = await _db.Submissions.Include(x => x.User).Include(x => x.Problem)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();
        if (s.UserId != UserId) return NotFound();   // not Forbid: ids are sequential, a 403 would tell which ones exist

        s.HiddenByStudent = dto.HiddenByStudent;
        await _db.SaveChangesAsync();
        if (s.Problem is not null)   // the problem may since have been soft-deleted
            await _notifier.ProgressChangedAsync(s.Problem.BoardId, s.ProblemId, s.UserId);
        return Mapping.ToDto(s, UserId, canSeeCode: true, s.User!.DisplayName);
    }
}
