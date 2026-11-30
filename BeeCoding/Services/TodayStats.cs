using BeeCoding.Data;
using BeeCoding.Models;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Services;

/// <summary>A dashboard's "today": from local midnight until now beside the same hours seven days ago (a whole day against
/// a half-finished one would always look like a drop), plus today's busiest boards. The caller passes queries that are
/// ALREADY limited to what it may see: everything for the platform admin, one organization's boards for an org admin.</summary>
public static class TodayStats
{
    public static async Task<AdminTodayDto> BuildAsync(DateTime localNow, IQueryable<Submission> board, IQueryable<BankSubmission>? practice)
    {
        var now = DateTime.UtcNow;
        var start = now - localNow.TimeOfDay;

        async Task<AdminDayWindowDto> Window(DateTime from, DateTime to)
        {
            var all = (await board.Where(s => s.CreatedAt >= from && s.CreatedAt <= to).Select(s => new { s.UserId, s.Verdict }).ToListAsync());
            if (practice is not null)
                all.AddRange(await practice.Where(s => s.CreatedAt >= from && s.CreatedAt <= to).Select(s => new { s.UserId, s.Verdict }).ToListAsync());
            return new(all.Select(x => x.UserId).Distinct().Count(), all.Count, all.Count(x => x.Verdict == Verdict.Accepted));
        }

        var rows = await board.Where(s => s.CreatedAt >= start)
            .Select(s => new { s.Problem!.Board!.Slug, s.Problem.Board.Title, s.UserId, s.Verdict, s.CreatedAt }).ToListAsync();
        var boards = rows.GroupBy(x => new { x.Slug, x.Title })
            .Select(g => new AdminActiveBoardDto(g.Key.Slug, g.Key.Title, g.Select(x => x.UserId).Distinct().Count(), g.Count(),
                g.Count(x => x.Verdict == Verdict.Accepted), DateTime.SpecifyKind(g.Max(x => x.CreatedAt), DateTimeKind.Utc)))
            .OrderByDescending(b => b.Submissions).ThenByDescending(b => b.LastAt).Take(5).ToList();

        return new AdminTodayDto(await Window(start, now), await Window(start.AddDays(-7), now.AddDays(-7)), boards);
    }
}
