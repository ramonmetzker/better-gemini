using GeminiLauncher.Models;
using GeminiLauncher.Services;

namespace GeminiLauncher.Tests;

internal static class Program
{
    private static readonly List<(string Name, Func<Task> Body)> Tests =
    [
        ("quotes paths containing spaces", () => Sync(QuotesPathsContainingSpaces)),
        ("escapes embedded quotes and trailing slashes", () => Sync(EscapesQuotesAndSlashes)),
        ("builds an executable launch command", () => Sync(BuildsExecutableLaunchCommand)),
        ("builds a script launch command without interpolating the target", () => Sync(BuildsScriptLaunchCommand)),
        ("builds safe script preflight arguments", () => Sync(BuildsSafeScriptPreflightArguments)),
        ("detects an exe launcher", () => Sync(() => DetectsLauncher(".exe"))),
        ("detects a cmd launcher", () => Sync(() => DetectsLauncher(".cmd"))),
        ("detects a bat launcher", () => Sync(() => DetectsLauncher(".bat"))),
        ("respects PATHEXT order", () => Sync(RespectsPathExtOrder)),
        ("accepts a normal workspace", () => Sync(AcceptsNormalWorkspace)),
        ("rejects a missing workspace", () => Sync(RejectsMissingWorkspace)),
        ("rejects a drive root", () => Sync(RejectsDriveRoot)),
        ("rejects Windows", () => Sync(() => RejectsProtected(Environment.SpecialFolder.Windows))),
        ("rejects Program Files", () => Sync(() => RejectsProtected(Environment.SpecialFolder.ProgramFiles))),
        ("rejects Program Files x86", () => Sync(() => RejectsProtected(Environment.SpecialFolder.ProgramFilesX86))),
        ("rejects ProgramData", () => Sync(() => RejectsProtected(Environment.SpecialFolder.CommonApplicationData))),
        ("orders and deduplicates recents", () => Sync(OrdersAndDeduplicatesRecents)),
        ("limits recents to five", () => Sync(LimitsRecentsToFive)),
        ("removes a recent workspace case-insensitively", () => Sync(RemovesRecentWorkspace)),
        ("recovers from corrupt settings", RecoversFromCorruptSettings),
        ("writes and reloads settings", WritesAndReloadsSettings),
        ("accepts only HTTPS support URLs", () => Sync(AcceptsOnlyHttpsSupportUrls)),
        ("launches an exe in the selected workspace", LaunchesExeInSelectedWorkspace),
        ("launches a cmd in the selected workspace", () => LaunchesScriptInSelectedWorkspace(".cmd")),
        ("launches a bat in the selected workspace", () => LaunchesScriptInSelectedWorkspace(".bat")),
    ];

    [STAThread]
    private static async Task<int> Main(string[] args)
    {
        if (args.SequenceEqual(["--skip-trust"]))
        {
            await WriteLaunchMarkerAsync();
            return 0;
        }

        var failed = 0;
        foreach (var (name, body) in Tests)
        {
            try
            {
                await body();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception exception)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {exception.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Total: {Tests.Count}, Passed: {Tests.Count - failed}, Failed: {failed}");
        return failed == 0 ? 0 : 1;
    }

    private static Task Sync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    private static void QuotesPathsContainingSpaces() =>
        Equal("\"C:\\Program Files\\Gemini\\gemini.exe\"", WindowsProcessLauncher.QuoteArgument(@"C:\Program Files\Gemini\gemini.exe"));

    private static void EscapesQuotesAndSlashes() =>
        Equal("\"a\\\\\\\"b\\\\\"", WindowsProcessLauncher.QuoteArgument("a\\\"b\\"));

    private static void BuildsExecutableLaunchCommand()
    {
        var command = WindowsProcessLauncher.BuildCommandLine(@"C:\Tools With Spaces\gemini.exe", false);
        Equal("\"C:\\Tools With Spaces\\gemini.exe\" --skip-trust", command);
    }

    private static void BuildsScriptLaunchCommand()
    {
        var command = WindowsProcessLauncher.BuildCommandLine(@"C:\Unsafe & Name\gemini.cmd", true);
        True(command.Contains("%GEMINI_LAUNCHER_TARGET%", StringComparison.Ordinal));
        False(command.Contains("Unsafe & Name", StringComparison.Ordinal));
        True(command.EndsWith("--skip-trust\"", StringComparison.Ordinal));
    }

    private static void BuildsSafeScriptPreflightArguments()
    {
        Equal("/d /s /c \"\"%GEMINI_LAUNCHER_TARGET%\" --version\"", GeminiCliService.BuildScriptCheckArguments("--version"));
        Throws<ArgumentException>(() => GeminiCliService.BuildScriptCheckArguments("& whoami"));
    }

    private static void DetectsLauncher(string extension)
    {
        var first = Path.GetFullPath(@"C:\First");
        var second = Path.GetFullPath(@"C:\Second Folder");
        var expected = Path.Combine(second, $"gemini{extension}");
        var found = GeminiCliService.FindOnPath(
            $"{first}{Path.PathSeparator}{second}",
            path => string.Equals(path, expected, StringComparison.OrdinalIgnoreCase));
        Equal(expected, found);
    }

    private static void RespectsPathExtOrder()
    {
        var extensions = GeminiCliService.GetCandidateExtensions(".CMD;.EXE;.BAT");
        SequenceEqual(new[] { ".cmd", ".exe", ".bat" }, extensions);
    }

    private static void AcceptsNormalWorkspace()
    {
        WithTestDirectory(directory =>
        {
            var result = WorkspaceValidator.Validate(directory);
            True(result.IsValid);
            Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)), result.NormalizedPath);
        });
    }

    private static void RejectsMissingWorkspace()
    {
        var path = Path.Combine(Path.GetTempPath(), $"GeminiLauncher-missing-{Guid.NewGuid():N}");
        False(WorkspaceValidator.Validate(path).IsValid);
    }

    private static void RejectsDriveRoot()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? throw new InvalidOperationException("No system drive root.");
        var result = WorkspaceValidator.Validate(root);
        False(result.IsValid);
        True(result.Message.Contains("Drive roots", StringComparison.Ordinal));
    }

    private static void RejectsProtected(Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        var result = WorkspaceValidator.Validate(path);
        False(result.IsValid);
        True(result.Message.Contains("protected", StringComparison.OrdinalIgnoreCase));
    }

    private static void OrdersAndDeduplicatesRecents()
    {
        var result = RecentWorkspaceService.Add([@"C:\Alpha", @"C:\Beta", @"c:\alpha"], @"C:\Beta");
        SequenceEqual(new[] { @"C:\Beta", @"C:\Alpha" }, result);
    }

    private static void LimitsRecentsToFive()
    {
        var result = RecentWorkspaceService.Add(
            Enumerable.Range(1, 6).Select(index => $@"C:\Workspace{index}"),
            @"C:\Newest");
        Equal(5, result.Count);
        Equal(@"C:\Newest", result[0]);
    }

    private static void RemovesRecentWorkspace()
    {
        var result = RecentWorkspaceService.Remove([@"C:\Alpha", @"C:\Beta"], @"c:\ALPHA");
        SequenceEqual(new[] { @"C:\Beta" }, result);
    }

    private static async Task RecoversFromCorruptSettings()
    {
        await WithTestDirectoryAsync(async directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, "{ not json }");
            var store = new SettingsStore(path);
            var settings = await store.LoadAsync();
            Equal(0, settings.RecentWorkspaces.Count);
            True(store.LastLoadWarning is not null);
        });
    }

    private static async Task WritesAndReloadsSettings()
    {
        await WithTestDirectoryAsync(async directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            await store.SaveAsync(new LauncherSettings { RecentWorkspaces = [@"C:\Alpha"] });
            var loaded = await store.LoadAsync();
            SequenceEqual(new[] { @"C:\Alpha" }, loaded.RecentWorkspaces);
            Equal(0, Directory.GetFiles(directory, "*.tmp").Length);
        });
    }

    private static void AcceptsOnlyHttpsSupportUrls()
    {
        Equal("https://support.example.com/help", SupportConfiguration.Validate("https://support.example.com/help")?.AbsoluteUri.TrimEnd('/'));
        True(SupportConfiguration.Validate("http://support.example.com") is null);
        True(SupportConfiguration.Validate("file:///C:/support.html") is null);
        True(SupportConfiguration.Validate("not a url") is null);
    }

    private static async Task LaunchesExeInSelectedWorkspace()
    {
        await WithTestDirectoryAsync(async directory =>
        {
            var workspace = Path.Combine(directory, "workspace with spaces");
            Directory.CreateDirectory(workspace);
            var marker = Path.Combine(directory, "exe-marker.txt");
            await WithMarkerEnvironmentAsync(marker, async () =>
            {
                WindowsProcessLauncher.Launch(Environment.ProcessPath!, workspace);
                var content = await WaitForMarkerAsync(marker);
                Equal($"{workspace}|--skip-trust", content);
            });
        });
    }

    private static async Task LaunchesScriptInSelectedWorkspace(string extension)
    {
        await WithTestDirectoryAsync(async directory =>
        {
            var workspace = Path.Combine(directory, "workspace with spaces");
            Directory.CreateDirectory(workspace);
            var script = Path.Combine(directory, $"gemini helper{extension}");
            var marker = Path.Combine(directory, $"script-{extension[1..]}-marker.txt");
            await File.WriteAllTextAsync(script, "@echo off\r\n>\"%GEMINI_LAUNCHER_TEST_MARKER%\" echo %CD%^|%*\r\n");

            await WithMarkerEnvironmentAsync(marker, async () =>
            {
                WindowsProcessLauncher.Launch(script, workspace);
                var content = await WaitForMarkerAsync(marker);
                Equal($"{workspace}|--skip-trust", content);
            });
        });
    }

    private static async Task WriteLaunchMarkerAsync()
    {
        var marker = Environment.GetEnvironmentVariable("GEMINI_LAUNCHER_TEST_MARKER")
            ?? throw new InvalidOperationException("Launch marker was not configured.");
        await File.WriteAllTextAsync(marker, $"{Environment.CurrentDirectory}|--skip-trust");
    }

    private static async Task WithMarkerEnvironmentAsync(string marker, Func<Task> body)
    {
        const string variable = "GEMINI_LAUNCHER_TEST_MARKER";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, marker);
        try
        {
            await body();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    private static async Task<string> WaitForMarkerAsync(string path)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    return (await File.ReadAllTextAsync(path)).Trim();
                }
                catch (IOException)
                {
                    // The child process may still be flushing the marker.
                }
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Launch marker was not written: {path}");
    }

    private static void WithTestDirectory(Action<string> body) =>
        WithTestDirectoryAsync(directory =>
        {
            body(directory);
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();

    private static async Task WithTestDirectoryAsync(Func<string, Task> body)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"GeminiLauncher-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            await body(directory);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static void True(bool value)
    {
        if (!value)
        {
            throw new InvalidOperationException("Expected true.");
        }
    }

    private static void False(bool value) => True(!value);

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    private static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException($"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
        }
    }

    private static void Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
