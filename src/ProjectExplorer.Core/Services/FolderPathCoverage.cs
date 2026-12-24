using ProjectExplorer.Core.Models;

namespace ProjectExplorer.Core.Services;

/// <summary>
/// Collects folder-reference paths from the in-memory nest and classifies a disk
/// path as unsurfaced, already referenced, or covered by an ancestor reference.
/// Path comparison is case-insensitive after <see cref="Path.GetFullPath"/>.
/// </summary>
public static class FolderPathCoverage
{
    /// <summary>
    /// Every <see cref="FolderReference.RealPath"/> in every project, normalized.
    /// Blank or unresolvable paths are skipped.
    /// </summary>
    public static IReadOnlyList<string> CollectReferencedPaths(IEnumerable<Project> projects)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in projects)
            CollectFromChildren(project.Children, paths);
        return paths.ToList();
    }

    /// <summary>
    /// True when this project already has a folder reference to <paramref name="path"/>.
    /// The same path may still be added to a different project.
    /// </summary>
    public static bool ProjectContainsPath(Project project, string path)
    {
        var normalized = Normalize(path);
        if (normalized is null)
            return false;

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectFromChildren(project.Children, paths);
        return paths.Contains(normalized);
    }

    /// <summary>
    /// Full path with trailing separators removed, or null when the input is blank
    /// or cannot be resolved.
    /// </summary>
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            var full = Path.GetFullPath(path.Trim());
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static FolderCoverageKind Classify(string folderPath, IReadOnlyCollection<string> referencedNormalizedPaths)
    {
        var folder = Normalize(folderPath);
        if (folder is null)
            return FolderCoverageKind.Unsurfaced;

        var coveredByAncestor = false;
        foreach (var referenced in referencedNormalizedPaths)
        {
            if (string.Equals(folder, referenced, StringComparison.OrdinalIgnoreCase))
                return FolderCoverageKind.AlreadyReferenced;

            if (IsDescendantOf(folder, referenced))
                coveredByAncestor = true;
        }

        return coveredByAncestor
            ? FolderCoverageKind.CoveredByAncestor
            : FolderCoverageKind.Unsurfaced;
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is strictly inside <paramref name="ancestor"/>.
    /// <c>C:\Media</c> does not cover <c>C:\MediaBackup</c>.
    /// </summary>
    public static bool IsDescendantOf(string candidate, string ancestor)
    {
        if (candidate.Length <= ancestor.Length)
            return false;

        if (!candidate.StartsWith(ancestor, StringComparison.OrdinalIgnoreCase))
            return false;

        var next = candidate[ancestor.Length];
        return next == Path.DirectorySeparatorChar || next == Path.AltDirectorySeparatorChar;
    }

    private static void CollectFromChildren(IEnumerable<ProjectChild> children, HashSet<string> paths)
    {
        foreach (var child in children)
        {
            if (child is FolderReference folder)
            {
                var normalized = Normalize(folder.RealPath);
                if (normalized is not null)
                    paths.Add(normalized);
            }
            else if (child is Collection collection)
            {
                CollectFromChildren(collection.Children, paths);
            }
        }
    }
}
