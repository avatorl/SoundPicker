// Tells which version of the program this is, and opens its GitHub page.

using System.Diagnostics;
using System.Reflection;

namespace SoundPicker;

// Both facts come from the project file (.csproj), so they are never written down twice.
public static class AppInfo
{
    static readonly Assembly Program = Assembly.GetExecutingAssembly();

    // The version number, such as 1.2.0.
    public static string Version => Program.GetName().Version?.ToString(3) ?? "unknown";

    // The address of the GitHub page, or null if there is none.
    public static string? RepositoryUrl { get; } = FindRepositoryUrl();

    // Reads the address that .NET stored in the program. Anything but a GitHub page is ignored.
    static string? FindRepositoryUrl()
    {
        var url = Program.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value;
        return url?.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) == true ? url : null;
    }

    // Asks Windows to open the page in the user's browser. Problems are passed on to the caller,
    // which tells the user.
    public static void OpenRepository()
    {
        if (RepositoryUrl != null)
            Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true })?.Dispose();
    }
}
