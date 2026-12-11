using System.Diagnostics;
using BeeCoding.Services.Lsp;
using Xunit;

namespace BeeCoding.Tests;

public class LspSandboxLifetimeTests
{
    // clangd is started from a thread-pool thread, and the pool retires idle threads. Skipped where bubblewrap cannot run.
    [Fact]
    public async Task Jailed_process_outlives_the_thread_that_started_it_and_stops_when_stdin_closes()
    {
        if (!File.Exists("/usr/bin/bwrap")) return;
        var dir = Directory.CreateTempSubdirectory("bee-jail").FullName;
        // `cat` stands in for clangd: both run until stdin ends.
        var (file, args) = ClangdSession.Jail(dir, "/usr/bin/cat", new());
        var psi = new ProcessStartInfo(file) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        try
        {
            // The ping is answered while the starting thread is still alive, so a silence means bwrap cannot run here.
            string? echo = null;
            var starter = new Thread(() =>
            {
                p.Start();
                p.StandardInput.WriteLine("ping");
                p.StandardInput.Flush();
                echo = p.StandardOutput.ReadLine();
            });
            starter.Start();
            starter.Join();
            if (echo != "ping") return; // no user namespaces here
            await Task.Delay(500);
            Assert.False(p.HasExited, "killed when its starting thread ended");

            p.StandardInput.Close();
            await p.WaitForExitAsync(new CancellationTokenSource(10_000).Token);
        }
        finally
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            Directory.Delete(dir, true);
        }
    }
}
