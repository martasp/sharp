using System;
using System.IO;
using System.Linq;
using Shouldly;
using Xunit;

namespace Sharp.Tests;

public class WatchFileSetTests
{
    [Fact]
    public void Discover_Includes_project_and_transitive_source_inputs_but_not_output_or_unrelated_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "sharp-watch-set-" + Guid.NewGuid().ToString("N"));
        var lib = Path.Combine(root, "Lib");
        Directory.CreateDirectory(Path.Combine(root, "Views"));
        Directory.CreateDirectory(Path.Combine(root, "obj"));
        Directory.CreateDirectory(Path.Combine(root, "bin"));
        Directory.CreateDirectory(lib);

        try
        {
            File.WriteAllText(Path.Combine(root, "WatchFixture.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net11.0</TargetFramework>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="Lib/Lib.csproj" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(root, "Program.cs"), "class Program { static void Main() { } }");
            File.WriteAllText(Path.Combine(root, "appsettings.json"), "{}");
            File.WriteAllText(Path.Combine(root, "Views", "Index.cshtml"), "Hello");
            File.WriteAllText(Path.Combine(root, "obj", "generated.cs"), "class Generated { }");
            File.WriteAllText(Path.Combine(root, "bin", "stale.cs"), "class Stale { }");
            File.WriteAllText(Path.Combine(root, "notes.txt"), "not a build input");
            File.WriteAllText(Path.Combine(lib, "Lib.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                  </PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(lib, "Lib.cs"), "public class Lib { }");

            var watchSet = WatchFileSet.Discover(root);

            watchSet.ProjectDirectories.ShouldContain(Path.GetFullPath(root));
            watchSet.ProjectDirectories.ShouldContain(Path.GetFullPath(lib));
            watchSet.Files.ShouldContain(Path.Combine(root, "WatchFixture.csproj"));
            watchSet.Files.ShouldContain(Path.Combine(root, "Program.cs"));
            watchSet.Files.ShouldContain(Path.Combine(root, "appsettings.json"));
            watchSet.Files.ShouldContain(Path.Combine(root, "Views", "Index.cshtml"));
            watchSet.Files.ShouldContain(Path.Combine(lib, "Lib.csproj"));
            watchSet.Files.ShouldContain(Path.Combine(lib, "Lib.cs"));
            watchSet.Files.ShouldNotContain(path => path.Contains(Path.Combine(root, "obj"), StringComparison.Ordinal));
            watchSet.Files.ShouldNotContain(path => path.Contains(Path.Combine(root, "bin"), StringComparison.Ordinal));
            watchSet.Files.ShouldNotContain(Path.Combine(root, "notes.txt"));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }

    [Theory]
    [InlineData("Program.cs", true)]
    [InlineData("Directory.Build.props", true)]
    [InlineData("appsettings.Development.json", true)]
    [InlineData("Views/Index.cshtml", true)]
    [InlineData("notes.txt", false)]
    public void IsWatchedFile_uses_build_input_extensions(string relativePath, bool expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "sharp-watch-extension-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, relativePath);
        WatchFileSet.IsWatchedFile(path).ShouldBe(expected);
    }

    [Fact]
    public void IsWatchedFile_rejects_files_under_generated_directories()
    {
        var root = Path.Combine(Path.GetTempPath(), "sharp-watch-generated-" + Guid.NewGuid().ToString("N"));
        WatchFileSet.IsWatchedFile(Path.Combine(root, "obj", "Debug", "generated.cs")).ShouldBeFalse();
        WatchFileSet.IsWatchedFile(Path.Combine(root, "bin", "Debug", "generated.cs")).ShouldBeFalse();
        WatchFileSet.IsWatchedFile(Path.Combine(root, "myc", "Debug", "generated.cs")).ShouldBeFalse();
    }
}
