using Sharp;
using System.Diagnostics;
using System.Text.Json;

// Shared launch path for `run` and `watch`: resolve the apphost, apply launchSettings.json, forward
// application arguments, and start the process with the project directory as its working directory.
internal static class ApplicationLauncher
{
    public static Process? Start(
        Project project,
        string[] appArgs,
        string? launchProfile,
        bool noLaunchProfile,
        Action<ProcessStartInfo>? configure = null)
    {
        var useAppHost = project.UseAppHost && File.Exists(project.ExePathName);
        var startInfo = new ProcessStartInfo
        {
            FileName = useAppHost ? Path.GetFullPath(project.ExePathName) : "dotnet",
            WorkingDirectory = Path.GetFullPath(project.ProjectRootPath),
            UseShellExecute = false,
        };
        if (!useAppHost)
            startInfo.ArgumentList.Add(Path.GetFullPath(project.DllPathName));
        ApplyLaunchSettings(startInfo, project.ProjectRootPath, launchProfile, noLaunchProfile);
        foreach (var arg in appArgs) startInfo.ArgumentList.Add(arg);
        configure?.Invoke(startInfo);
        return Process.Start(startInfo);
    }

    public static void ApplyLaunchSettings(
        ProcessStartInfo startInfo, string projectRootPath, string? launchProfile, bool noLaunchProfile)
    {
        if (noLaunchProfile) return;

        var settingsPath = Path.Combine(projectRootPath, "Properties", "launchSettings.json");
        if (!File.Exists(settingsPath)) return;

        using var document = JsonDocument.Parse(File.ReadAllText(settingsPath));
        if (!document.RootElement.TryGetProperty("profiles", out var profiles) ||
            profiles.ValueKind != JsonValueKind.Object) return;

        JsonElement profile;
        if (!string.IsNullOrEmpty(launchProfile))
        {
            if (!profiles.TryGetProperty(launchProfile, out profile)) return;
        }
        else
        {
            profile = profiles.EnumerateObject().Select(item => item.Value).FirstOrDefault();
            if (profile.ValueKind == JsonValueKind.Undefined) return;
        }

        if (profile.ValueKind != JsonValueKind.Object) return;

        if (profile.TryGetProperty("environmentVariables", out var environmentVariables) &&
            environmentVariables.ValueKind == JsonValueKind.Object)
        {
            foreach (var variable in environmentVariables.EnumerateObject())
                startInfo.Environment[variable.Name] = variable.Value.ToString();
        }

        if (profile.TryGetProperty("applicationUrl", out var applicationUrl) &&
            applicationUrl.ValueKind == JsonValueKind.String)
        {
            startInfo.Environment["ASPNETCORE_URLS"] = applicationUrl.GetString()!;
        }
    }
}
