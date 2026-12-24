namespace ProjectExplorer.Core.Services;

/// <summary>
/// Small, dependency-free helpers for identifying video files by extension.
/// Kept in Core so the unsurfaced-folder scan (and later UI) share one list.
/// </summary>
public static class VideoFileHelper
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".m4v", ".webm"
    };

    /// <summary>True when the extension (with or without a leading dot) is a supported video type.</summary>
    public static bool IsVideoExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            return false;

        var ext = extension.StartsWith('.') ? extension : "." + extension;
        return VideoExtensions.Contains(ext);
    }

    /// <summary>True when the given file path has a supported video extension.</summary>
    public static bool IsVideoFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var dot = path.LastIndexOf('.');
        if (dot < 0)
            return false;

        return IsVideoExtension(path.Substring(dot));
    }
}
