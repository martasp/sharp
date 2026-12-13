namespace Sharp;

// The files `sharp watch` treats as build inputs. This intentionally mirrors the SDK's default
// project globs and Sharp's own source-reading rules rather than watching every file under the
// project directory: editor scratch files, READMEs, and build output must not restart the app.
public sealed record WatchSet(
    IReadOnlyList<string> Files,
    IReadOnlyList<string> ProjectDirectories,
    IReadOnlyList<string> AncestorDirectories);

public static class WatchFileSet
{
    private static readonly HashSet<string> IgnoredDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "myc", "sharpbin", "publish", "TestResults", ".git", ".vs", ".idea", "node_modules",
    };

    private static readonly HashSet<string> WatchedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".props", ".targets", ".razor", ".cshtml", ".resx", ".json", ".xml",
        ".config", ".manifest", ".sln", ".slnx", ".editorconfig", ".globalconfig", ".rsp",
    };

    private static readonly HashSet<string> AncestorBuildFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props",
        "global.json", "NuGet.config", "Directory.Build.rsp",
    };

    public static WatchSet Discover(string projectPath, BuildOptions? options = null)
    {
        var projectDirectories = new List<string>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Visit(string directory)
        {
            directory = Path.GetFullPath(directory);
            if (!seenProjects.Add(directory)) return;

            projectDirectories.Add(directory);
            CollectDirectoryFiles(directory, files);

            Project? project = null;
            try
            {
                project = ProjectLoader.Load(directory, options);
            }
            catch
            {
                // A project that cannot be loaded is still worth watching: the next edit may fix it.
                return;
            }

            foreach (var additionalFile in project.AdditionalFiles)
            {
                var fullPath = Path.GetFullPath(additionalFile);
                if (!IsInIgnoredDirectory(fullPath))
                    files.Add(fullPath);
            }
            foreach (var razorInput in project.RazorInputs)
            {
                var fullPath = Path.GetFullPath(razorInput.FullPath);
                if (!IsInIgnoredDirectory(fullPath))
                    files.Add(fullPath);
            }

            foreach (var reference in project.ProjectReferences)
            {
                if (string.IsNullOrWhiteSpace(reference.Include)) continue;
                var referencedProject = ProjectReferenceFinder.FindReferencedCsproj(
                    reference.Include, project.ProjectRootPath);
                if (referencedProject is not null)
                    Visit(Path.GetDirectoryName(referencedProject)!);
            }
        }

        Visit(projectPath);
        foreach (var projectDirectory in projectDirectories)
            AddAncestorBuildFiles(projectDirectory, files);

        var ancestorDirectories = projectDirectories
            .SelectMany(AncestorDirectories)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new WatchSet(
            files.OrderBy(path => path, StringComparer.Ordinal).ToArray(),
            projectDirectories,
            ancestorDirectories);
    }

    public static bool IsWatchedFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (IsInIgnoredDirectory(path)) return false;

        var fileName = Path.GetFileName(path);
        if (AncestorBuildFileNames.Contains(fileName)) return true;

        return WatchedExtensions.Contains(Path.GetExtension(path));
    }

    public static bool IsAncestorBuildFile(string path) =>
        AncestorBuildFileNames.Contains(Path.GetFileName(path));

    private static void CollectDirectoryFiles(string directory, HashSet<string> files)
    {
        var pending = new Stack<string>();
        pending.Push(directory);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(current))
                {
                    if (IsWatchedFile(file))
                        files.Add(Path.GetFullPath(file));
                }

                foreach (var child in Directory.EnumerateDirectories(current))
                {
                    if (!IsIgnoredDirectory(child))
                        pending.Push(child);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort: an unreadable directory contributes no watch inputs.
            }
            catch (IOException)
            {
                // A directory removed while we inspect it contributes no watch inputs.
            }
        }
    }

    private static void AddAncestorBuildFiles(string projectDirectory, HashSet<string> files)
    {
        for (var directory = Path.GetFullPath(projectDirectory);
             directory is not null;
             directory = Path.GetDirectoryName(directory))
        {
            foreach (var name in AncestorBuildFileNames)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                    files.Add(Path.GetFullPath(candidate));
            }
        }
    }

    private static IReadOnlyList<string> AncestorDirectories(string projectDirectory)
    {
        var directories = new List<string>();
        for (var directory = Path.GetDirectoryName(Path.GetFullPath(projectDirectory));
             directory is not null;
             directory = Path.GetDirectoryName(directory))
        {
            directories.Add(directory);
        }
        return directories;
    }

    private static bool IsIgnoredDirectory(string directory)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        if (IgnoredDirectoryNames.Contains(name)) return true;

        var outputRoot = Environment.GetEnvironmentVariable("SHARP_OUTPUT_ROOT");
        return !string.IsNullOrWhiteSpace(outputRoot)
               && string.Equals(name, Path.GetFileName(Path.TrimEndingDirectorySeparator(outputRoot)),
                   StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInIgnoredDirectory(string path)
    {
        var normalized = Path.GetFullPath(path);
        foreach (var segment in normalized.Split(
                     new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (IgnoredDirectoryNames.Contains(segment)) return true;

            var outputRoot = Environment.GetEnvironmentVariable("SHARP_OUTPUT_ROOT");
            if (!string.IsNullOrWhiteSpace(outputRoot)
                && string.Equals(segment, Path.GetFileName(Path.TrimEndingDirectorySeparator(outputRoot)),
                    StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
