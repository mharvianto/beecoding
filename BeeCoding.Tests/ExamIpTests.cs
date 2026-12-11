using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BeeCoding.Data;
using BeeCoding.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeeCoding.Tests;

public class ExamIpRangeTests
{
    [Theory]
    [InlineData("10.1.0.0/16", "10.1.200.3", true)]
    [InlineData("10.1.0.0/16", "10.2.0.1", false)]
    [InlineData("203.0.113.7", "203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    [InlineData("10.0.0.0/8, 192.168.1.0/24", "192.168.1.9", true)]
    [InlineData("", "8.8.8.8", true)]   // no networks named: nothing to be outside of
    [InlineData("2001:db8::/32", "2001:db8::1", true)]
    public void Allowed_follows_the_listed_networks(string ranges, string ip, bool expected) => Assert.Equal(expected, ExamIps.Allowed(ranges, ip));

    [Fact]
    public void A_bad_entry_is_named_and_good_ones_are_tidied()
    {
        Assert.NotNull(ExamIps.Normalize("10.0.0.0/24, banana").Error);
        Assert.NotNull(ExamIps.Normalize("10.0.0.0/99").Error);
        Assert.Equal("10.0.0.0/24, 1.2.3.4", ExamIps.Normalize(" 10.0.0.0/24 ;\n1.2.3.4,10.0.0.0/24").Clean);
        Assert.Equal("", ExamIps.Normalize(null).Clean);
    }
}

[Collection("app")]
public class ExamIpTests
{
    [Fact]
    public async Task A_student_working_from_outside_the_allowed_network_is_flagged_to_staff_only_and_nothing_is_refused()
    {
        using var app = new TestApp();
        var student = app.CreateClient();
        (await student.PostAsJsonAsync("/api/auth/register", new { email = "ip@t.test", password = "password1!", displayName = "Ip Student", role = "Student" })).EnsureSuccessStatusCode();
        (await student.PostAsJsonAsync("/api/boards/join", new { code = "DEMO01" })).EnsureSuccessStatusCode();
        var teacher = app.CreateClient();
        (await teacher.PostAsJsonAsync("/api/auth/login", new { email = "teacher@demo.test", password = "password" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PatchAsJsonAsync("/api/boards/demo-board", new { allowedIps = "banana" })).StatusCode);
        (await teacher.PatchAsJsonAsync("/api/boards/demo-board", new { allowedIps = "10.1.0.0/16" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PatchAsJsonAsync("/api/boards/demo-board", new { allowedIps = "" })).StatusCode);
        Assert.Equal("", (await student.GetFromJsonAsync<JsonElement>("/api/boards/demo-board")).GetProperty("allowedIps").GetString());

        int studentId; string slug;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            studentId = (await db.Users.FirstAsync(u => u.Email == "ip@t.test")).Id;
            slug = (await db.Problems.FirstAsync()).Slug;
        }
        async Task Open(string from)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"/api/boards/demo-board/problems/{slug}");
            req.Headers.Add("X-Forwarded-For", from);
            Assert.Equal(HttpStatusCode.OK, (await student.SendAsync(req)).StatusCode);   // flagged, never refused
        }
        await Open("203.0.113.9");
        await Open("10.1.2.3");

        var seen = await teacher.GetFromJsonAsync<JsonElement>("/api/boards/demo-board/progress");
        var flag = seen.GetProperty("ipFlags").EnumerateArray().Single(f => f.GetProperty("userId").GetInt32() == studentId);
        Assert.True(flag.GetProperty("outside").GetBoolean());
        Assert.Equal(2, flag.GetProperty("ips").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, (await student.GetFromJsonAsync<JsonElement>("/api/boards/demo-board/progress")).GetProperty("ipFlags").ValueKind);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var x in db.ExamIps) x.LastAt = DateTime.UtcNow.AddDays(-200);
            await db.SaveChangesAsync();
            var janitor = new ExamIpJanitor(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ExamIpJanitor>.Instance);
            Assert.Equal(2, await janitor.SweepAsync(default));
        }
    }
}
