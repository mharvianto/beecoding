using BeeCoding.Data;
using BeeCoding.Models;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Services;

/// <summary>
/// Single source of truth for what a problem's group means for students: whether they can see
/// it (hidden flags + open time), whether it has closed for submissions, and its effective
/// exam switches (hide peers' work, block paste, no AI hints). Callers must load <c>Problem.Group</c> (Include) — an unloaded group on a
/// grouped problem fails closed rather than silently behaving as "ungrouped".
/// </summary>
public static class GroupAccess
{
    public static bool StudentVisible(Problem p, DateTime now)
    {
        if (p.Hidden) return false;
        if (p.GroupId is null) return true;
        var g = p.Group;
        return g is not null && !g.Hidden && !(g.OpensAt > now);
    }

    /// <summary>Does the problem belong to the Wall/Grid selection? null = everything, "all" = everything outside the archive,
    /// "none" = ungrouped, otherwise a group id. The browser's copy is <c>lib/boardGroups.js</c>.</summary>
    public static bool InSelection(Problem p, string? group) => group switch
    {
        null or "" => true,
        "all" => p.Group?.Archived != true,
        "none" => p.GroupId is null,
        _ => int.TryParse(group, out var id) && p.GroupId == id,
    };

    public static bool IsClosed(Problem p, DateTime now) => p.Group is { Archived: false } g && g.ClosesAt <= now;

    /// <summary>A grouped problem uses its group's exam mode; an ungrouped one the board's.</summary>
    public static bool ExamMode(Board board, Problem p) => p.Group?.ExamMode ?? board.ExamMode;

    public static bool BlockPaste(Board board, Problem p) => p.Group?.BlockPaste ?? board.BlockPaste;
    public static bool NoAiHints(Board board, Problem p) => p.Group?.NoAiHints ?? board.NoAiHints;

    /// <summary>Same as <see cref="ExamMode"/> for a problem known only by id (a deleted
    /// problem falls back to the board's setting).</summary>
    public static async Task<bool> ExamModeAsync(AppDbContext db, Board board, int problemId)
    {
        var groupExam = await db.Problems.Where(p => p.Id == problemId)
            .Select(p => p.Group != null ? (bool?)p.Group.ExamMode : null).FirstOrDefaultAsync();
        return groupExam ?? board.ExamMode;
    }

    public static string State(ProblemGroup g, DateTime now) =>
        g.OpensAt > now ? "Upcoming" : g.Archived ? "Archived" : g.ClosesAt <= now ? "Closed" : "Open";

    public static string? Validate(UpsertProblemGroupDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title)) return "A group needs a title.";
        if (dto.OpensAt is { } o && dto.ClosesAt is { } c && c <= o) return "The close time must be after the open time.";
        return ExamIps.Normalize(dto.AllowedIps).Error;
    }

    public static void Apply(ProblemGroup g, UpsertProblemGroupDto dto)
    {
        var title = dto.Title.Trim();
        g.Title = title.Length > 120 ? title[..120] : title;
        g.Hidden = dto.Hidden;
        g.ExamMode = dto.ExamMode;
        g.BlockPaste = dto.BlockPaste ?? g.BlockPaste;
        g.NoAiHints = dto.NoAiHints ?? g.NoAiHints;
        if (dto.AllowedIps is not null) g.AllowedIps = ExamIps.Normalize(dto.AllowedIps).Clean;
        g.Archived = dto.Archived ?? g.Archived;
        var opens = dto.OpensAt?.ToUniversalTime();
        var closes = dto.ClosesAt?.ToUniversalTime();
        if (opens != g.OpensAt) g.OpenNotifiedAt = null;
        if (closes != g.ClosesAt) g.CloseNotifiedAt = null;
        g.OpensAt = opens;
        g.ClosesAt = closes;
    }
}
