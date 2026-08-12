namespace GeminiLauncher.Services;

public static class RecentWorkspaceService
{
    public const int MaximumCount = 5;

    public static IReadOnlyList<string> Add(IEnumerable<string> existing, string workspace)
    {
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspace));
        return existing
            .Where(path => !string.Equals(
                Path.TrimEndingDirectorySeparator(path),
                normalized,
                StringComparison.OrdinalIgnoreCase))
            .Prepend(normalized)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumCount)
            .ToArray();
    }

    public static IReadOnlyList<string> Remove(IEnumerable<string> existing, string workspace) =>
        existing
            .Where(path => !string.Equals(
                Path.TrimEndingDirectorySeparator(path),
                Path.TrimEndingDirectorySeparator(workspace),
                StringComparison.OrdinalIgnoreCase))
            .Take(MaximumCount)
            .ToArray();
}
