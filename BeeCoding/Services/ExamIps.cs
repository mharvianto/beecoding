using System.Net;
using BeeCoding.Data;
using BeeCoding.Models;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Services;

/// <summary>
/// The addresses students work on exam problems from, and what is worth showing the teacher. Only a hint: a VPN, a phone hotspot or one
/// shared lab address makes it wrong either way, so nothing here ever refuses a student.
/// </summary>
public static class ExamIps
{
    /// <summary>"10.0.0.0/24, 203.0.113.7" (commas, spaces or new lines) → the cleaned text, or an error naming the bad entry.</summary>
    public static (string Clean, string? Error) Normalize(string? text)
    {
        var parts = (text ?? "").Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var ok = new List<string>();
        foreach (var raw in parts)
        {
            if (!TryParseRange(raw, out _)) return ("", $"“{(raw.Length > 40 ? raw[..40] : raw)}” is not an address or a range like 10.0.0.0/24.");
            ok.Add(raw);
        }
        var clean = string.Join(", ", ok.Distinct());
        return clean.Length > 300 ? ("", "Too many allowed networks (300 characters at most).") : (clean, null);
    }

    static bool TryParseRange(string s, out IPNetwork net)
    {
        net = default;
        if (!s.Contains('/'))
        {
            if (!IPAddress.TryParse(s, out var one)) return false;
            s += one.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "/32" : "/128";
        }
        return IPNetwork.TryParse(s, out net);
    }

    /// <summary>Is the address inside one of the listed networks? An empty list says nothing, so it is "inside".</summary>
    public static bool Allowed(string? ranges, string ip)
    {
        var parts = (ranges ?? "").Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return true;
        if (!IPAddress.TryParse(ip, out var addr)) return false;
        return parts.Any(p => TryParseRange(p, out var net) && net.Contains(addr));
    }

    public static string? Of(HttpContext http)
    {
        var a = http.Connection.RemoteIpAddress;
        if (a is null) return null;
        return (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString();
    }

    public static string Ranges(Board board, Problem p) => p.Group?.AllowedIps ?? board.AllowedIps;

    /// <summary>Notes that a student worked on this problem from this address, when it is an exam problem. Never fails the request.</summary>
    public static async Task RecordAsync(AppDbContext db, Board board, Problem p, int userId, string? ip, ILogger? log = null)
    {
        if (ip is null || !(GroupAccess.ExamMode(board, p) || Ranges(board, p).Length > 0)) return;
        int groupId = p.GroupId ?? 0;
        var now = DateTime.UtcNow;
        try
        {
            // At most one write a minute per row; the common case is one UPDATE that touches nothing.
            var n = await db.ExamIps.Where(x => x.BoardId == board.Id && x.GroupId == groupId && x.UserId == userId && x.Ip == ip && x.LastAt > now.AddMinutes(-1)).CountAsync();
            if (n > 0) return;
            var touched = await db.ExamIps.Where(x => x.BoardId == board.Id && x.GroupId == groupId && x.UserId == userId && x.Ip == ip)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastAt, now));
            if (touched > 0) return;
            var row = new ExamIp { BoardId = board.Id, GroupId = groupId, UserId = userId, Ip = ip, FirstAt = now, LastAt = now };
            db.ExamIps.Add(row);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { db.Entry(row).State = EntityState.Detached; }   // two requests at once: the other one wrote it
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log?.LogWarning(ex, "exam address not recorded"); }
    }

    /// <summary>Students worth a look, for staff. Only scopes with an exam problem in the selection are reported.</summary>
    public static async Task<List<IpFlagDto>> FlagsAsync(AppDbContext db, Board board, IEnumerable<int> scopeGroupIds, IReadOnlyCollection<int> studentIds)
    {
        var scopes = scopeGroupIds.Distinct().ToList();
        var rows = await db.ExamIps.AsNoTracking()
            .Where(x => x.BoardId == board.Id && scopes.Contains(x.GroupId) && studentIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.GroupId, x.Ip }).ToListAsync();
        var result = new List<IpFlagDto>();
        foreach (var scope in rows.GroupBy(r => r.GroupId))
        {
            var group = board.Groups.FirstOrDefault(g => g.Id == scope.Key);
            var ranges = scope.Key == 0 ? board.AllowedIps : group?.AllowedIps ?? "";
            foreach (var who in scope.GroupBy(r => r.UserId))
            {
                var ips = who.Select(r => r.Ip).Distinct().OrderBy(i => i).ToList();
                bool outside = ranges.Length > 0 && ips.Any(i => !Allowed(ranges, i));
                int shared = ranges.Length > 0 ? 0
                    : scope.Where(r => r.UserId != who.Key && ips.Contains(r.Ip)).Select(r => r.UserId).Distinct().Count();
                if (outside || shared > 0 || ips.Count > 1)
                    result.Add(new IpFlagDto(who.Key, scope.Key, scope.Key == 0 ? null : group?.Title, ips, outside, shared));
            }
        }
        return result;
    }
}
