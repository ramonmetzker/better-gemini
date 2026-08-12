namespace GeminiLauncher.Services;

public sealed record WorkspaceValidationResult(bool IsValid, string? NormalizedPath, string Message);

public static class WorkspaceValidator
{
    public static WorkspaceValidationResult Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Invalid("Choose a workspace folder.");
        }

        string normalized;
        try
        {
            normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Invalid("The workspace path is not valid.");
        }

        if (!Directory.Exists(normalized))
        {
            return Invalid("The workspace folder does not exist.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(normalized) ?? string.Empty);
        if (string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("Drive roots cannot be used as workspaces.");
        }

        foreach (var protectedPath in GetProtectedPaths())
        {
            if (IsSameOrDescendant(normalized, protectedPath))
            {
                return Invalid($"{protectedPath} is a protected system location.");
            }
        }

        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(normalized).GetEnumerator();
            _ = entries.MoveNext();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return Invalid("The workspace folder cannot be accessed.");
        }

        return new WorkspaceValidationResult(true, normalized, "Workspace ready.");
    }

    private static IEnumerable<string> GetProtectedPaths()
    {
        var folders = new[]
        {
            Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,
        };

        return folders
            .Select(Environment.GetFolderPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(Path.TrimEndingDirectorySeparator)
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSameOrDescendant(string candidate, string parent)
    {
        if (string.Equals(candidate, parent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var relative = Path.GetRelativePath(parent, candidate);
        return !relative.Equals("..", StringComparison.Ordinal) &&
               !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
               !Path.IsPathRooted(relative);
    }

    private static WorkspaceValidationResult Invalid(string message) => new(false, null, message);
}
