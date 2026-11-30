using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BeeCoding.Data;
using BeeCoding.Models;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeeCoding.Tests;

[Collection("app")]
public class OrgTodayTests
{
    [Fact]
    public async Task An_org_admin_sees_today_of_their_own_boards_only()
    {
        using var app = new TestApp();
        var http = app.CreateClient();
        http.DefaultRequestHeaders.Add("X-UTC-Offset", (720 - (int)DateTime.UtcNow.TimeOfDay.TotalMinutes).ToString());   // about noon
        (await http.PostAsJsonAsync("/api/auth/register", new { email = "dean@t.test", password = "password1!", displayName = "Dean", role = "Student" })).EnsureSuccessStatusCode();
        int mine, theirs;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var me = db.Users.Single(u => u.Email == "dean@t.test");
            var a = new Organization { Name = "A", Slug = "org-a" };
            var b = new Organization { Name = "B", Slug = "org-b" };
            db.AddRange(a, b);
            await db.SaveChangesAsync();
            (mine, theirs) = (a.Id, b.Id);
            db.Add(new OrganizationMembership { OrganizationId = a.Id, UserId = me.Id, Role = OrgRole.Admin });

            var demo = db.Boards.Single(x => x.Slug == "demo-board");
            demo.OrganizationId = a.Id;
            var other = new Board { Title = "Other", Slug = "other-board", JoinCode = "OTHER1", OwnerId = demo.OwnerId, OrganizationId = b.Id };
            var otherProblem = new Problem { Board = other, Title = "P", Slug = "other-problem" };
            db.AddRange(other, otherProblem);
            var bank = db.BankProblems.First();
            var at = DateTime.UtcNow.AddHours(-1);
            db.Submissions.Add(new Submission { ProblemId = db.Problems.First(p => p.BoardId == demo.Id).Id, UserId = me.Id, CreatedAt = at, Status = SubmissionStatus.Done, Verdict = Verdict.Accepted });
            db.Submissions.Add(new Submission { Problem = otherProblem, UserId = me.Id, CreatedAt = at, Status = SubmissionStatus.Done, Verdict = Verdict.Accepted });
            db.BankSubmissions.Add(new BankSubmission { BankProblemId = bank.Id, UserId = me.Id, CreatedAt = at, Status = SubmissionStatus.Done, Verdict = Verdict.Accepted });
            await db.SaveChangesAsync();
        }

        var r = await http.GetFromJsonAsync<JsonElement>($"/api/org-admin/{mine}/dashboard/today");
        Assert.Equal(1, r.GetProperty("today").GetProperty("submissions").GetInt32());   // neither the other org's nor the practice one
        Assert.Equal("demo-board", Assert.Single(r.GetProperty("boards").EnumerateArray().ToList()).GetProperty("slug").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync($"/api/org-admin/{theirs}/dashboard/today")).StatusCode);
    }
}
