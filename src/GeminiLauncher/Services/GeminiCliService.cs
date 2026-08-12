using System.Diagnostics;
using System.Text;
using GeminiLauncher.Models;

namespace GeminiLauncher.Services;

public sealed class GeminiCliService
{
    private const string TargetEnvironmentVariable = "GEMINI_LAUNCHER_TARGET";
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(8);

    public async Task<GeminiReadiness> CheckAsync(CancellationToken cancellationToken = default)
    {
        var executablePath = FindOnPath();
        if (executablePath is null)
        {
            return new GeminiReadiness(
                false,
                null,
                "Gemini CLI was not found",
                "No gemini.exe, gemini.cmd, or gemini.bat was found on the current user's PATH. Install Gemini CLI, then restart this launcher.");
        }

        try
        {
            var version = await RunCheckAsync(executablePath, "--version", cancellationToken);
            if (version.ExitCode != 0)
            {
                return Failed(executablePath, "Gemini CLI could not start", "--version", version);
            }

            var help = await RunCheckAsync(executablePath, "--help", cancellationToken);
            if (help.ExitCode != 0)
            {
                return Failed(executablePath, "Gemini CLI help check failed", "--help", help);
            }

            var helpText = $"{help.StandardOutput}\n{help.StandardError}";
            if (!helpText.Contains("--skip-trust", StringComparison.Ordinal))
            {
                return new GeminiReadiness(
                    false,
                    executablePath,
                    "Gemini CLI does not support --skip-trust",
                    $"Detected: {executablePath}\nVersion: {Clean(version.StandardOutput, version.StandardError)}\nThe --help output did not advertise --skip-trust. Update Gemini CLI and try again.");
            }

            return new GeminiReadiness(
                true,
                executablePath,
                $"Gemini CLI ready · {Clean(version.StandardOutput, version.StandardError)}",
                $"Detected: {executablePath}\nVersion check: passed\n--skip-trust support: confirmed");
        }
        catch (TimeoutException exception)
        {
            return new GeminiReadiness(false, executablePath, "Gemini CLI check timed out", exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new GeminiReadiness(
                false,
                executablePath,
                "Gemini CLI could not be checked",
                $"Detected: {executablePath}\n{exception.GetType().Name}: {exception.Message}");
        }
    }

    public static string? FindOnPath(string? pathValue = null, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        pathValue ??= Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process);
        if (string.IsNullOrWhiteSpace(pathValue))
        {
            return null;
        }

        var extensions = GetCandidateExtensions();
        foreach (var rawDirectory in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = rawDirectory.Trim().Trim('"');
            if (directory.Length == 0)
            {
                continue;
            }

            foreach (var extension in extensions)
            {
                try
                {
                    var candidate = Path.GetFullPath(Path.Combine(directory, $"gemini{extension}"));
                    if (fileExists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // Ignore malformed PATH entries and continue searching.
                }
            }
        }

        return null;
    }

    public static IReadOnlyList<string> GetCandidateExtensions(string? pathExt = null)
    {
        pathExt ??= Environment.GetEnvironmentVariable("PATHEXT");
        var supported = new HashSet<string>([".exe", ".cmd", ".bat"], StringComparer.OrdinalIgnoreCase);
        var ordered = (pathExt ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(extension => extension.StartsWith('.') ? extension : $".{extension}")
            .Where(supported.Contains)
            .Select(extension => extension.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var extension in new[] { ".exe", ".cmd", ".bat" })
        {
            if (!ordered.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                ordered.Add(extension);
            }
        }

        return ordered;
    }

    internal static ProcessStartInfo CreateCheckStartInfo(string executablePath, string argument)
    {
        var extension = Path.GetExtension(executablePath);
        var isScript = extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
                       extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);

        var startInfo = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        if (isScript)
        {
            startInfo.FileName = GetCommandProcessor();
            startInfo.Arguments = BuildScriptCheckArguments(argument);
            startInfo.Environment[TargetEnvironmentVariable] = executablePath;
        }
        else
        {
            startInfo.FileName = executablePath;
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    public static string BuildScriptCheckArguments(string argument)
    {
        if (argument is not ("--version" or "--help"))
        {
            throw new ArgumentException("Only Gemini preflight arguments are permitted.", nameof(argument));
        }

        return $"/d /s /c \"\"%{TargetEnvironmentVariable}%\" {argument}\"";
    }

    internal static string GetCommandProcessor() =>
        Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");

    private static async Task<ProcessResult> RunCheckAsync(
        string executablePath,
        string argument,
        CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = CreateCheckStartInfo(executablePath, argument) };
        if (!process.Start())
        {
            throw new InvalidOperationException($"Could not start {Path.GetFileName(executablePath)} {argument}.");
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(CheckTimeout);

        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                process.Kill(true);
            }
            catch (InvalidOperationException)
            {
                // The process exited between timeout and cleanup.
            }

            throw new TimeoutException($"{Path.GetFileName(executablePath)} {argument} did not finish within {CheckTimeout.TotalSeconds:0} seconds.");
        }

        return new ProcessResult(process.ExitCode, await outputTask, await errorTask);
    }

    private static GeminiReadiness Failed(string path, string status, string argument, ProcessResult result) =>
        new(
            false,
            path,
            status,
            $"Detected: {path}\nCommand: {Path.GetFileName(path)} {argument}\nExit code: {result.ExitCode}\n{Clean(result.StandardOutput, result.StandardError)}");

    private static string Clean(params string[] values)
    {
        var text = string.Join("\n", values.Where(value => !string.IsNullOrWhiteSpace(value))).Trim();
        return text.Length == 0 ? "No output was returned." : text;
    }

    private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
}
