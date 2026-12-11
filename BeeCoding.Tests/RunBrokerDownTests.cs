using System.Net;
using System.Net.Http.Json;
using BeeCoding.Models;
using BeeCoding.Services.Judge;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xunit;

namespace BeeCoding.Tests;

[Collection("app")]
public class RunBrokerDownTests
{
    private sealed class SlowBroker : IJudgeQueue
    {
        public ValueTask EnqueueGradeAsync(GradeJob job, CancellationToken ct = default) => ValueTask.CompletedTask;
        public Task<RunResultDto> EnqueueRunAsync(string language, string code, string stdin, int timeLimitMs, int memoryLimitKb,
            string? inputFileName = null, CancellationToken ct = default) =>
            Task.FromException<RunResultDto>(new RedisTimeoutException("Timeout performing XADD", CommandStatus.Unknown));
    }

    [Fact]
    public async Task A_run_while_the_broker_does_not_answer_says_the_judge_is_busy_not_500()
    {
        using var app = new TestApp();
        using var broken = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IJudgeQueue, SlowBroker>()));
        var http = broken.CreateClient();
        (await http.PostAsJsonAsync("/api/auth/login", new { email = "teacher@demo.test", password = "password" })).EnsureSuccessStatusCode();

        var reply = await http.PostAsJsonAsync("/api/run", new { language = "c", code = "int main(){}", stdin = "" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, reply.StatusCode);
    }
}
