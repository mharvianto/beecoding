using BeeCoding.Data;
using BeeCoding.Services.Realtime;
using Microsoft.EntityFrameworkCore;

namespace BeeCoding.Services;

/// <summary>Deletes exam addresses (ExamIp) not seen for <c>Exam:IpRetentionDays</c> (default 90, 0 = keep). An address is personal data: it lives only as long as a teacher may still look into an exam.</summary>
public sealed class ExamIpJanitor(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<ExamIpJanitor> log, JobLock? locks = null) : BackgroundService
{
    private static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(12);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    private readonly int _days = Math.Max(0, cfg.GetValue("Exam:IpRetentionDays", 90));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_days == 0) return;
        try { await Task.Delay(FirstRunDelay, stoppingToken); }
        catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { if (locks.ShouldRun("exam-ips", Interval)) await SweepAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "exam address sweep failed"); }
            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    public async Task<int> SweepAsync(CancellationToken ct)
    {
        if (_days == 0) return 0;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cutoff = DateTime.UtcNow.AddDays(-_days);
        return await db.ExamIps.Where(x => x.LastAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
