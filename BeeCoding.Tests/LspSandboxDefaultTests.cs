using BeeCoding.Services.Lsp;
using Xunit;

namespace BeeCoding.Tests;

public class LspSandboxDefaultTests
{
    // Unjailed clangd lets a student's #include quote any file the app can read: it must take a written Lsp:Sandbox=false to get that.
    [Fact] public void Clangd_is_jailed_unless_someone_says_otherwise() => Assert.True(new LspOptions().Sandbox);
}
