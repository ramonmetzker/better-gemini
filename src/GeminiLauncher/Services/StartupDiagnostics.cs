using System.Text;

namespace GeminiLauncher.Services;

public static class StartupDiagnostics
{
    private static readonly string AppDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GeminiLauncher");

    public static string LogPath => Path.Combine(AppDirectory, "startup.log");

    public static void TryWrite(string context, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(AppDirectory);
            var entry = new StringBuilder()
                .AppendLine($"[{DateTimeOffset.Now:O}] {context}")
                .AppendLine(exception.ToString())
                .AppendLine()
                .ToString();
            File.AppendAllText(LogPath, entry);
        }
        catch
        {
            // Logging must never prevent startup or error handling.
        }
    }
}
