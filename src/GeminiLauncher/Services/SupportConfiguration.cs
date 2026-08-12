using System.Text.Json;

namespace GeminiLauncher.Services;

public static class SupportConfiguration
{
    public static Uri? Load(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, "Configuration", "appsettings.json");
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("ItSupportUrl", out var value) ||
                value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return Validate(value.GetString());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static Uri? Validate(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(uri.Host)
            ? uri
            : null;
}
