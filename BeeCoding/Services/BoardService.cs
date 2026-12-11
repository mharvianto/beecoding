using BeeCoding.Data;
using BeeCoding.Models;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Services;

public class BoardService(AppDbContext db, VisibilityService vis)
{
    private readonly AppDbContext _db = db;
    private readonly VisibilityService _vis = vis;
    private static readonly char[] CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();

    private string RandomCode(int len) =>
        string.Concat(Enumerable.Range(0, len).Select(_ => CodeAlphabet[Random.Shared.Next(CodeAlphabet.Length)]));

    // IgnoreQueryFilters(): JoinCode/Slug are unique across every Board row, soft-deleted
    // or not, so a freshly-generated value must be checked against all of them too.
    public async Task<string> GenerateJoinCodeAsync()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = RandomCode(6);
            if (!await _db.Boards.IgnoreQueryFilters().AnyAsync(b => b.JoinCode == code)) return code;
        }
        throw new InvalidOperationException("could not allocate a unique join code");
    }

    /// <summary>Unguessable public id for URLs (~61 bits).</summary>
    public async Task<string> GenerateSlugAsync()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var slug = RandomCode(12);
            if (!await _db.Boards.IgnoreQueryFilters().AnyAsync(b => b.Slug == slug)) return slug;
        }
        throw new InvalidOperationException("could not allocate a unique slug");
    }

    public Task<BoardMembership?> GetMembershipAsync(int boardId, int userId) =>
        _db.BoardMemberships.FirstOrDefaultAsync(m => m.BoardId == boardId && m.UserId == userId);

    /// <summary>Resolve a public slug to the internal board id, or null if unknown.</summary>
    public async Task<int?> ResolveBoardIdAsync(string slug) =>
        await _db.Boards.Where(b => b.Slug == slug).Select(b => (int?)b.Id).FirstOrDefaultAsync();

    /// <param name="group">Only load cells and hints for this selection (<see cref="GroupAccess.InSelection"/>); the problem list is always complete.</param>
    public async Task<ProgressBoardDto?> BuildProgressAsync(int boardId, int viewerUserId, bool viewerIsAdmin = false, string? group = null)
    {
        var board = await _db.Boards
            .Include(b => b.Members).ThenInclude(m => m.User)
            .Include(b => b.Problems)
            .Include(b => b.Groups)
            .FirstOrDefaultAsync(b => b.Id == boardId);
        if (board is null) return null;

        var viewer = board.Members.FirstOrDefault(m => m.UserId == viewerUserId);
        if (viewer is null && !viewerIsAdmin) return null;
        bool viewerIsStaff = viewerIsAdmin || (viewer is not null && _vis.IsStaff(viewer.Role));

        // Hidden problems (Problem.Hidden, or a hidden/not-yet-open group) are excluded from
        // Live progress entirely — same "not currently active" treatment as the student-facing
        // list/wall.
        var now = DateTime.UtcNow;
        var problems = board.Problems.Where(p => GroupAccess.StudentVisible(p, now)).OrderBy(p => p.Position).ThenBy(p => p.Id).ToList();
        var examByProblem = problems.ToDictionary(p => p.Id, p => GroupAccess.ExamMode(board, p));
        // A peer's row is only worth listing if at least one visible problem is not in exam mode.
        bool peersVisible = problems.Count == 0 || examByProblem.Values.Any(e => !e);
        var selected = problems.Where(p => GroupAccess.InSelection(p, group)).ToList();
        var problemIds = selected.Select(p => p.Id).ToList();

        var subs = await _db.Submissions
            .Where(s => problemIds.Contains(s.ProblemId))
            // Only the columns the grid reads — loading Code/CompilerOutput of every attempt is wasteful.
            .Select(s => new Submission
            {
                Id = s.Id, UserId = s.UserId, ProblemId = s.ProblemId, CreatedAt = s.CreatedAt,
                Verdict = s.Verdict, Score = s.Score, HiddenByStudent = s.HiddenByStudent,
            })
            .ToListAsync();

        var latestByKey = subs
            .GroupBy(s => (s.UserId, s.ProblemId))
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Latest = g.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).First(),
                    Attempts = g.Count(),
                    BestScore = g.Max(s => s.Score),
                });

        var studentMembers = board.Members
            .Where(m => m.Role == MembershipRole.Student)
            .OrderBy(m => m.User!.DisplayName)
            .ToList();

        var visibleStudents = studentMembers
            .Where(m => _vis.CanSeePeerRow(viewerUserId, viewerIsStaff, !peersVisible, m))
            .ToList();

        var studentDtos = visibleStudents
            .Select(m => new MemberDto(
                m.UserId, m.User!.DisplayName, m.Role.ToString(),
                viewerIsStaff && m.HiddenByTeacher, viewerIsStaff && m.User!.Role == UserRole.Teacher))
            .ToList();

        var cells = new List<ProgressCellDto>();
        foreach (var m in visibleStudents)
        {
            foreach (var p in selected)
            {
                if (!latestByKey.TryGetValue((m.UserId, p.Id), out var agg)) continue;
                // Exam-mode problem: a student gets nothing at all about peers' attempts on it.
                if (!viewerIsStaff && m.UserId != viewerUserId && examByProblem[p.Id]) continue;

                bool canSeeFull = _vis.CanSeePeerSubmission(viewerUserId, viewerIsStaff, examByProblem[p.Id], m, agg.Latest);
                if (canSeeFull)
                {
                    cells.Add(new ProgressCellDto(
                        m.UserId, p.Id,
                        agg.Latest.Verdict.ToString(),
                        agg.BestScore,
                        agg.Attempts,
                        Redacted: false,
                        Latest: agg.Latest.Verdict == Verdict.Accepted,
                        LastAt: agg.Latest.CreatedAt,
                        LatestSubmissionId: agg.Latest.Id));
                }
                else
                {
                    cells.Add(new ProgressCellDto(
                        m.UserId, p.Id, "Hidden", 0, agg.Attempts,
                        Redacted: true, Latest: false, LastAt: agg.Latest.CreatedAt));
                }
            }
        }

        // Staff only: how deep each student is into the AI tutor's hints on a problem right now. A row the tutor
        // would already reset (quiet for AiHintProgressService.ResetAfter) is not "stuck now", so it is left out.
        List<HintSignalDto>? hints = null;
        if (viewerIsStaff)
        {
            var keys = problemIds.Select(id => $"board:{id}").ToList();
            var studentIds = studentMembers.Select(m => m.UserId).ToList();
            var since = now - Services.Ai.AiHintProgressService.ResetAfter;
            var rows = await _db.AiHintProgresses
                .Where(h => studentIds.Contains(h.UserId) && keys.Contains(h.ProblemKey) && h.UpdatedAt >= since)
                .Select(h => new { h.UserId, h.ProblemKey, h.Count, h.UpdatedAt })
                .ToListAsync();
            hints = rows.Select(h => new HintSignalDto(h.UserId, int.Parse(h.ProblemKey["board:".Length..]),
                Math.Clamp(h.Count, 1, Services.Ai.AiHintProgressService.MaxLevel), h.UpdatedAt)).ToList();
        }

        var ipFlags = viewerIsStaff
            ? await ExamIps.FlagsAsync(_db, board, selected.Select(p => p.GroupId ?? 0), studentMembers.Select(m => m.UserId).ToList())
            : null;

        return new ProgressBoardDto(
            board.Id, board.ExamMode, viewerIsStaff,
            studentDtos,
            problems.Select(p => Mapping.ToSummary(p, examByProblem[p.Id])).ToList(),
            cells, hints, ipFlags);
    }
}
