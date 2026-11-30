using System.Net.Http.Json;
using System.Text.Json;
using BeeCoding.Data;
using BeeCoding.Models;
using BeeCoding.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeeCoding.Tests;

[Collection("app")]
public class AdminTodayTests
{
    [Fact]
    public async Task Today_is_the_callers_day_compared_with_the_same_hours_a_week_ago()
    {
        using var app = new TestApp();
        var http = app.CreateClient();
        // a time zone in which it is about noon now, so "today" never starts a moment ago, whenever the test runs
        var offset = 720 - (int)DateTime.UtcNow.TimeOfDay.TotalMinutes;
        http.DefaultRequestHeaders.Add("X-UTC-Offset", offset.ToString());
        (await http.PostAsJsonAsync("/api/auth/register", new { email = "boss@t.test", password = "password1!", displayName = "Boss", role = "Student" })).EnsureSuccessStatusCode();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var me = db.Users.Single(u => u.Email == "boss@t.test");
            me.IsAdmin = true;
            var problem = db.Problems.First();
            var now = DateTime.UtcNow;
            void Add(TimeSpan ago, Verdict verdict) => db.Submissions.Add(new Submission
                { ProblemId = problem.Id, UserId = me.Id, CreatedAt = now - ago, Status = SubmissionStatus.Done, Verdict = verdict });
            Add(TimeSpan.FromHours(1), Verdict.Accepted);
            Add(TimeSpan.FromHours(2), Verdict.WrongAnswer);
            Add(TimeSpan.FromHours(20), Verdict.Accepted);                                       // yesterday
            Add(TimeSpan.FromDays(7) + TimeSpan.FromHours(1), Verdict.Accepted);                 // a week ago, before this hour
            Add(TimeSpan.FromDays(7) - TimeSpan.FromHours(1), Verdict.Accepted);                 // a week ago, later than now
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<AdminAccess>().SetDbAdmin("boss@t.test", true);

        var r = await http.GetFromJsonAsync<JsonElement>("/api/admin-ui/dashboard/today");
        (int, int, int) Window(string name) => (r.GetProperty(name).GetProperty("activeUsers").GetInt32(),
            r.GetProperty(name).GetProperty("submissions").GetInt32(), r.GetProperty(name).GetProperty("accepted").GetInt32());
        Assert.Equal((1, 2, 1), Window("today"));
        Assert.Equal((1, 1, 1), Window("weekAgo"));
        var board = Assert.Single(r.GetProperty("boards").EnumerateArray().ToList());
        Assert.Equal("demo-board", board.GetProperty("slug").GetString());
        Assert.Equal(2, board.GetProperty("submissions").GetInt32());
        Assert.EndsWith("Z", board.GetProperty("lastAt").GetString());
    }
}
