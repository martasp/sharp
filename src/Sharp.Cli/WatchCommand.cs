using Sharp;
using System.Diagnostics;
using System.Threading.Channels;

internal sealed record WatchOptions(
    string? Path,
    string[] AppArgs,
    string? LaunchProfile,
    bool NoLaunchProfile,
    string? Configuration,
    bool List,
    bool Quiet,
    bool Verbose,
    bool Trace,
    bool NoRestore,
    bool NoHotReload,
    bool NonInteractive,
    bool Interactive,
    bool DisableBuildServers,
    bool ShowHelp,
    bool ShowVersion)
{
    public BuildOptions BuildOptions => new(Configuration);
}

internal static class WatchCommandLine
{
    public const string HelpText = """
        Description:
          Watches project files, rebuilds, and restarts the application when a file changes.
          This is Sharp's restart-on-change watch mode; it does not preserve app state.

        Usage:
          sharp watch [options] [[--] <additional arguments>...]

        Options:
          -q, --quiet                             Suppress Sharp watch status messages.
          --verbose                               Show watched projects and files.
          --trace                                 Show file-change events.
          --list                                  List watched files without starting the watcher.
          --no-hot-reload                         Accepted for dotnet watch compatibility.
          --non-interactive                       Accepted for dotnet watch compatibility.
          -p, --project <PROJECT_PATH>            Project file or directory to run.
          -lp, --launch-profile <LAUNCH_PROFILE>  Launch profile from launchSettings.json.
          --no-launch-profile                     Do not use launchSettings.json.
          -c, --configuration <CONFIGURATION>     Build configuration; defaults to Debug.
          --no-restore                            Accepted for dotnet watch compatibility.
          --interactive                           Accepted for dotnet watch compatibility.
          -v, --verbosity <LEVEL>                 Accepted for dotnet watch compatibility.
          --disable-build-servers                 Accepted for dotnet watch compatibility.
          -?, -h, --help                          Show help and usage information.
          --version                               Show version information.

        Additional Arguments:
          Arguments after `--` are passed to the application.

        Not supported by sharp watch yet:
          --file, -f/--framework, --device, --sc/--self-contained, --no-self-contained,
          -r/--runtime, -a/--arch, --os, --artifacts-path.
        """;

    public static bool TryParse(string[] args, out WatchOptions options, out string? error)
    {
        string? path = null;
        string? launchProfile = null;
        string? configuration = null;
        var appArgs = new List<string>();
        var noLaunchProfile = false;
        var list = false;
        var quiet = false;
        var verbose = false;
        var trace = false;
        var noRestore = false;
        var noHotReload = false;
        var nonInteractive = false;
        var interactive = false;
        var disableBuildServers = false;
        var showHelp = false;
        var showVersion = false;
        var commandSeen = false;
        var afterSeparator = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (afterSeparator)
            {
                appArgs.Add(arg);
                continue;
            }

            if (arg == "--")
            {
                afterSeparator = true;
                continue;
            }

            if (arg is "-q" or "--quiet") { quiet = true; continue; }
            if (arg == "--verbose") { verbose = true; continue; }
            if (arg == "--trace") { trace = true; continue; }
            if (arg == "--list") { list = true; continue; }
            if (arg == "--no-hot-reload") { noHotReload = true; continue; }
            if (arg == "--non-interactive") { nonInteractive = true; continue; }
            if (arg == "--interactive") { interactive = true; continue; }
            if (arg == "--no-launch-profile") { noLaunchProfile = true; continue; }
            if (arg == "--no-restore") { noRestore = true; continue; }
            if (arg == "--disable-build-servers") { disableBuildServers = true; continue; }
            if (arg is "-?" or "-h" or "--help") { showHelp = true; continue; }
            if (arg == "--version") { showVersion = true; continue; }

            if (TryValue(args, ref i, arg, "-p", "--project", out var projectValue))
            {
                if (string.IsNullOrEmpty(projectValue)) return MissingValue(arg, out options, out error);
                path = projectValue;
                continue;
            }

            if (TryValue(args, ref i, arg, "-lp", "--launch-profile", out var profileValue))
            {
                if (string.IsNullOrEmpty(profileValue)) return MissingValue(arg, out options, out error);
                launchProfile = profileValue;
                continue;
            }

            if (TryValue(args, ref i, arg, "-c", "--configuration", out var configurationValue))
            {
                if (string.IsNullOrEmpty(configurationValue)) return MissingValue(arg, out options, out error);
                configuration = configurationValue;
                continue;
            }

            if (TryValue(args, ref i, arg, "-v", "--verbosity", out var verbosityValue)
                || TryValue(args, ref i, arg, "-verbosity", "--verbosity", out verbosityValue))
            {
                if (string.IsNullOrEmpty(verbosityValue)) return MissingValue(arg, out options, out error);
                verbose = true;
                continue;
            }

            if (TryValue(args, ref i, arg, "-f", "--framework", out _)
                || TryValue(args, ref i, arg, "--file", "--file", out _)
                || TryValue(args, ref i, arg, "--device", "--device", out _)
                || TryValue(args, ref i, arg, "-r", "--runtime", out _)
                || TryValue(args, ref i, arg, "-a", "--arch", out _)
                || TryValue(args, ref i, arg, "--os", "--os", out _)
                || TryValue(args, ref i, arg, "--artifacts-path", "--artifacts-path", out _))
                return Unsupported(arg, out options, out error);

            if (arg is "-sc" or "--sc" or "--self-contained" or "--no-self-contained")
                return Unsupported(arg, out options, out error);

            if (!arg.StartsWith("-", StringComparison.Ordinal))
            {
                if (!commandSeen && arg is "run" or "test")
                {
                    commandSeen = true;
                    if (arg == "test")
                        return Error("The 'test' command is not supported by sharp watch yet.", out options, out error);
                    continue;
                }

                if (path is null)
                {
                    path = arg;
                    commandSeen = true;
                }
                else
                {
                    appArgs.Add(arg);
                }
                continue;
            }

            return Error($"Unknown option: {arg}", out options, out error);
        }

        options = new WatchOptions(
            path, appArgs.ToArray(), launchProfile, noLaunchProfile, configuration,
            list, quiet, verbose, trace, noRestore, noHotReload, nonInteractive, interactive,
            disableBuildServers, showHelp, showVersion);
        error = null;
        return true;
    }

    private static bool TryValue(
        string[] args, ref int index, string arg, string shortName, string longName, out string value)
    {
        value = "";
        if (arg == shortName || arg == longName)
        {
            if (index + 1 < args.Length) value = args[++index];
            return true;
        }
        if (arg.StartsWith(longName + "=", StringComparison.Ordinal))
        {
            value = arg[(longName.Length + 1)..];
            return true;
        }
        if (arg.StartsWith(shortName + ":", StringComparison.Ordinal))
        {
            value = arg[(shortName.Length + 1)..];
            return true;
        }
        return false;
    }

    private static bool MissingValue(string arg, out WatchOptions options, out string? error) =>
        Error($"Option '{arg}' requires a value.", out options, out error);

    private static bool Unsupported(string arg, out WatchOptions options, out string? error) =>
        Error($"The option '{arg}' is not supported by sharp watch yet.", out options, out error);

    private static bool Error(string message, out WatchOptions options, out string? error)
    {
        options = new WatchOptions(
            null, Array.Empty<string>(), null, false, null,
            false, false, false, false, false, false, false, false, false, false, false);
        error = message + Environment.NewLine + "Run 'sharp watch --help' for more information.";
        return false;
    }
}

internal static class WatchRunner
{
    public static async Task<int> Run(string target, WatchOptions options)
    {
        WatchSet watchSet;
        try
        {
            watchSet = WatchFileSet.Discover(target, options.BuildOptions);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"sharp watch: {ex.Message}");
            return 1;
        }

        if (options.List)
        {
            foreach (var file in watchSet.Files) Console.WriteLine(file);
            return 0;
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;

        using var subscription = WatchSubscription.Create(watchSet, options);
        Process? app = null;
        var iteration = 0;
        var pendingBuild = true;

        if (!options.Quiet)
        {
            Console.WriteLine(
                $"sharp watch: restart-on-change; watching {watchSet.ProjectDirectories.Count} project(s), {watchSet.Files.Count} file(s).");
            if (options.Verbose)
            {
                foreach (var directory in watchSet.ProjectDirectories)
                    Console.WriteLine($"sharp watch: watching {directory}");
                foreach (var file in watchSet.Files)
                    Console.WriteLine($"sharp watch: file {file}");
            }
        }

        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                if (pendingBuild)
                {
                    pendingBuild = false;
                    Stop(app);
                    app = null;

                    var build = SharpCompiler.Build(target, options.BuildOptions);
                    RefreshWatchSet(subscription, target, options);
                    if (!build.Success || build.Project is not { } project)
                    {
                        Console.WriteLine(build.Errors);
                        Console.WriteLine("Build failed. Waiting for file changes...");
                    }
                    else
                    {
                        if (!options.Quiet)
                            Console.WriteLine($"Build succeeded in {build.Duration.TotalSeconds:0.0}s. Starting {project.ProjectName}...");

                        iteration++;
                        try
                        {
                            app = ApplicationLauncher.Start(
                                project, options.AppArgs, options.LaunchProfile, options.NoLaunchProfile,
                                startInfo =>
                                {
                                    startInfo.Environment["DOTNET_WATCH"] = "1";
                                    startInfo.Environment["DOTNET_WATCH_ITERATION"] = iteration.ToString();
                                });
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"sharp watch: failed to start application: {ex.Message}");
                        }

                        if (app is null)
                            Console.WriteLine("Application did not start. Waiting for file changes...");
                    }
                }

                var changeTask = WaitForChangeAsync(subscription.Changes, cancellation.Token);
                if (app is { } running)
                {
                    var exitTask = running.WaitForExitAsync();
                    var completed = await Task.WhenAny(changeTask, exitTask).ConfigureAwait(false);
                    if (completed == exitTask)
                    {
                        Stop(app);
                        app = null;
                        if (!options.Quiet) Console.WriteLine("Application exited. Waiting for file changes...");
                        await changeTask.ConfigureAwait(false);
                        await DebounceAsync(subscription.Changes, cancellation.Token).ConfigureAwait(false);
                    }
                    else
                    {
                        await changeTask.ConfigureAwait(false);
                        await DebounceAsync(subscription.Changes, cancellation.Token).ConfigureAwait(false);
                        Stop(app);
                        app = null;
                    }
                }
                else
                {
                    await changeTask.ConfigureAwait(false);
                    await DebounceAsync(subscription.Changes, cancellation.Token).ConfigureAwait(false);
                }

                pendingBuild = true;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Ctrl+C is the normal way to leave watch mode.
        }
        finally
        {
            Stop(app);
            Console.CancelKeyPress -= cancelHandler;
        }

        return 0;
    }

    private static void RefreshWatchSet(WatchSubscription subscription, string target, WatchOptions options)
    {
        try
        {
            subscription.Refresh(WatchFileSet.Discover(target, options.BuildOptions));
        }
        catch
        {
            // Keep the existing watchers if the project cannot be inspected after a failed build.
        }
    }

    private static async Task WaitForChangeAsync(ChannelReader<bool> changes, CancellationToken cancellationToken)
    {
        while (await changes.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (changes.TryRead(out _)) return;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async Task DebounceAsync(ChannelReader<bool> changes, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
        while (changes.TryRead(out _)) { }
    }

    private static void Stop(Process? process)
    {
        if (process is null) return;
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        finally
        {
            process.Dispose();
        }
    }
}

internal sealed class WatchSubscription : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly Channel<bool> _changes;
    private readonly WatchOptions _options;
    private IReadOnlyList<string> _projectDirectories = Array.Empty<string>();
    private IReadOnlyList<string> _ancestorDirectories = Array.Empty<string>();

    private WatchSubscription(Channel<bool> changes, WatchOptions options)
    {
        _changes = changes;
        _options = options;
    }

    public ChannelReader<bool> Changes => _changes.Reader;

    public static WatchSubscription Create(WatchSet watchSet, WatchOptions options)
    {
        var changes = Channel.CreateUnbounded<bool>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });
        var subscription = new WatchSubscription(changes, options);
        subscription.Refresh(watchSet);
        return subscription;
    }

    public void Refresh(WatchSet watchSet)
    {
        if (_projectDirectories.SequenceEqual(watchSet.ProjectDirectories, StringComparer.OrdinalIgnoreCase)
            && _ancestorDirectories.SequenceEqual(watchSet.AncestorDirectories, StringComparer.OrdinalIgnoreCase))
            return;

        DisposeWatchers();
        _projectDirectories = watchSet.ProjectDirectories;
        _ancestorDirectories = watchSet.AncestorDirectories;

        void Signal(string path, bool ancestor)
        {
            if (ancestor ? !WatchFileSet.IsAncestorBuildFile(path) : !WatchFileSet.IsWatchedFile(path))
                return;
            if (_options.Trace) Console.WriteLine($"sharp watch: change {path}");
            _changes.Writer.TryWrite(true);
        }

        foreach (var directory in watchSet.ProjectDirectories)
        {
            var watcher = CreateWatcher(directory, includeSubdirectories: true, Signal, ancestor: false);
            if (watcher is not null) _watchers.Add(watcher);
        }

        foreach (var directory in watchSet.AncestorDirectories)
        {
            var watcher = CreateWatcher(directory, includeSubdirectories: false, Signal, ancestor: true);
            if (watcher is not null) _watchers.Add(watcher);
        }
    }

    private FileSystemWatcher? CreateWatcher(
        string directory,
        bool includeSubdirectories,
        Action<string, bool> signal,
        bool ancestor)
    {
        try
        {
            var watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = includeSubdirectories,
                Filter = "*",
                NotifyFilter = NotifyFilters.FileName
                               | NotifyFilters.DirectoryName
                               | NotifyFilters.LastWrite
                               | NotifyFilters.Size
                               | NotifyFilters.CreationTime,
            };

            watcher.Changed += (_, e) => signal(e.FullPath, ancestor);
            watcher.Created += (_, e) => signal(e.FullPath, ancestor);
            watcher.Deleted += (_, e) => signal(e.FullPath, ancestor);
            watcher.Renamed += (_, e) =>
            {
                signal(e.OldFullPath, ancestor);
                signal(e.FullPath, ancestor);
            };
            watcher.Error += (_, e) =>
            {
                Console.Error.WriteLine($"sharp watch: file watcher error in {directory}: {e.GetException().Message}");
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"sharp watch: cannot watch {directory}: {ex.Message}");
            return null;
        }
    }

    private void DisposeWatchers()
    {
        foreach (var watcher in _watchers)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }
        _watchers.Clear();
    }

    public void Dispose()
    {
        DisposeWatchers();
        _changes.Writer.TryComplete();
    }
}
