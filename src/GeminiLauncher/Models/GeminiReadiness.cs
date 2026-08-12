namespace GeminiLauncher.Models;

public sealed record GeminiReadiness(
    bool IsReady,
    string? ExecutablePath,
    string Status,
    string Diagnostics)
{
    public static GeminiReadiness Checking { get; } = new(false, null, "Checking Gemini CLI…", string.Empty);
}
