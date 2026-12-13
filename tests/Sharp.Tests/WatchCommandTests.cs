using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace Sharp.Tests;

public class WatchCommandTests
{
    private static readonly string RepoRoot =
        Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "..", ".."));

    private static string CliDll =>
        Path.Combine(RepoRoot, "src", "Sharp.Cli", "bin", "Debug", "net11.0", "Sharp.Cli.dll");

    [Fact]
    public async Task Watch_List_Matches_dotnet_watch_for_a_simple_project()
    {
        var project = Path.Combine(RepoRoot, "tests", "TestExampleProjects", "HelloParityFixture");
        var ours = await RunAsync("dotnet", $"\"{CliDll}\" watch --list --project \"{project}\"");
        var dotnet = await RunAsync("dotnet", $"watch --list --project \"{project}\"");

        ours.ExitCode.ShouldBe(0);
        dotnet.ExitCode.ShouldBe(0);
        Normalize(ours.Output).ShouldBe(Normalize(dotnet.Output));
    }

    [Fact]
    public async Task Watch_Help_documents_supported_restart_mode()
    {
        var result = await RunAsync("dotnet", $"\"{CliDll}\" watch --help");

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("sharp watch [options]");
        result.Output.ShouldContain("--project");
        result.Output.ShouldContain("--list");
        result.Output.ShouldContain("does not preserve app state");
    }

    [Fact]
    public async Task Watch_rebuilds_and_restarts_after_a_source_change()
    {
        if (!File.Exists(CliDll))
            throw new InvalidOperationException("Sharp.Cli is not built - run `dotnet build Sharp.sln` first.");

        var root = Path.Combine(Path.GetTempPath(), "sharp-watch-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "WatchDemo.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <ImplicitUsings>disable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(root, "Program.cs"), """
            using System;
            class Program { static void Main() { Console.WriteLine("watch-run-one"); } }
            """);

        var startInfo = new ProcessStartInfo("dotnet", $"\"{CliDll}\" watch --project \"{root}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoRoot,
        };

        using var process = Process.Start(startInfo)!;
        var output = new StringBuilder();
        var gate = new object();
        var stdout = PumpAsync(process.StandardOutput, output, gate);
        var stderr = PumpAsync(process.StandardError, output, gate);

        try
        {
            await WaitForTextAsync(output, gate, "watch-run-one", TimeSpan.FromSeconds(60));
            File.WriteAllText(Path.Combine(root, "Program.cs"), """
                using System;
                class Program { static void Main() { Console.WriteLine("watch-run-two"); } }
                """);
            await WaitForTextAsync(output, gate, "watch-run-two", TimeSpan.FromSeconds(60));
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }

            await Task.WhenAny(Task.WhenAll(stdout, stderr), Task.Delay(TimeSpan.FromSeconds(5)));
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }

    private static async Task PumpAsync(StreamReader reader, StringBuilder output, object gate)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (gate)
                output.AppendLine(line);
        }
    }

    private static async Task WaitForTextAsync(
        StringBuilder output, object gate, string text, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            lock (gate)
            {
                if (output.ToString().Contains(text, StringComparison.Ordinal))
                    return;
            }
            await Task.Delay(100);
        }

        lock (gate)
            throw new Xunit.Sdk.XunitException(
                $"Timed out waiting for '{text}'. Output:{Environment.NewLine}{output}");
    }

    private static async Task<(string Output, int ExitCode)> RunAsync(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = RepoRoot,
        };

        using var process = Process.Start(startInfo)!;
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (await outputTask + await errorTask, process.ExitCode);
    }

    private static string Normalize(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
