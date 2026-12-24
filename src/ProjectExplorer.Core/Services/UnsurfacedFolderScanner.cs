using ProjectExplorer.Core.Models;

namespace ProjectExplorer.Core.Services;

/// <summary>
/// Walks a disk folder and classifies each subdirectory against the folder
/// references already stored in the nest. Does not write to disk or to the nest.
/// </summary>
public static class UnsurfacedFolderScanner
{
    public static UnsurfacedFolderNode Scan(
        string scanRoot,
        IEnumerable<Project> projects,
        UnsurfacedFolderScanOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(scanRoot))
            throw new ArgumentException("A scan root is required.", nameof(scanRoot));

        var normalizedRoot = FolderPathCoverage.Normalize(scanRoot)
            ?? throw new ArgumentException("The scan root path could not be resolved.", nameof(scanRoot));

        if (!Directory.Exists(normalizedRoot))
            throw new DirectoryNotFoundException($"Scan root was not found: {normalizedRoot}");

        options ??= new UnsurfacedFolderScanOptions();
        if (options.MediaScanDepth < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "MediaScanDepth cannot be negative.");

        var referenced = FolderPathCoverage.CollectReferencedPaths(projects);
        var walked = Walk(normalizedRoot, referenced, options, cancellationToken);
        return Prune(walked, options, isRoot: true)
            ?? new UnsurfacedFolderNode
            {
                Name = walked.Name,
                Path = walked.Path,
                Coverage = walked.Coverage,
                Media = walked.Media,
                IsAccessible = walked.IsAccessible,
                Children = []
            };
    }

    /// <summary>
    /// Unsurfaced folders in the scanned tree, depth-first, excluding the scan root
    /// unless the root itself is unsurfaced.
    /// </summary>
    public static IReadOnlyList<UnsurfacedFolderNode> ListUnsurfaced(UnsurfacedFolderNode root)
    {
        var list = new List<UnsurfacedFolderNode>();
        CollectUnsurfaced(root, list);
        return list;
    }

    private static UnsurfacedFolderNode Walk(
        string path,
        IReadOnlyCollection<string> referenced,
        UnsurfacedFolderScanOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name))
            name = path;

        var coverage = FolderPathCoverage.Classify(path, referenced);
        var children = new List<UnsurfacedFolderNode>();
        var accessible = true;
        FolderMediaKind media;

        try
        {
            media = DetectMedia(path, options.MediaScanDepth, cancellationToken);

            foreach (var dir in Directory.GetDirectories(path).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                children.Add(Walk(dir, referenced, options, cancellationToken));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            accessible = false;
            media = FolderMediaKind.None;
            children.Clear();
        }

        return new UnsurfacedFolderNode
        {
            Name = name,
            Path = path,
            Coverage = coverage,
            Media = media,
            IsAccessible = accessible,
            Children = children
        };
    }

    private static FolderMediaKind DetectMedia(string path, int remainingDepth, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var media = FolderMediaKind.None;
        try
        {
            foreach (var file in Directory.GetFiles(path))
            {
                if (ImageFileHelper.IsImageFile(file))
                    media |= FolderMediaKind.Images;
                if (VideoFileHelper.IsVideoFile(file))
                    media |= FolderMediaKind.Videos;

                if (media == (FolderMediaKind.Images | FolderMediaKind.Videos))
                    break;
            }

            if (remainingDepth > 0 && media != (FolderMediaKind.Images | FolderMediaKind.Videos))
            {
                foreach (var dir in Directory.GetDirectories(path))
                {
                    media |= DetectMedia(dir, remainingDepth - 1, cancellationToken);
                    if (media == (FolderMediaKind.Images | FolderMediaKind.Videos))
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Leave whatever media was already found; the folder walk marks inaccessibility.
        }

        return media;
    }

    private static UnsurfacedFolderNode? Prune(UnsurfacedFolderNode node, UnsurfacedFolderScanOptions options, bool isRoot)
    {
        var keptChildren = new List<UnsurfacedFolderNode>();
        foreach (var child in node.Children)
        {
            var pruned = Prune(child, options, isRoot: false);
            if (pruned is not null)
                keptChildren.Add(pruned);
        }

        var selfVisible = isRoot || IsSelfVisible(node, options);
        if (!selfVisible && keptChildren.Count == 0)
            return null;

        return new UnsurfacedFolderNode
        {
            Name = node.Name,
            Path = node.Path,
            Coverage = node.Coverage,
            Media = node.Media,
            IsAccessible = node.IsAccessible,
            Children = keptChildren
        };
    }

    private static bool IsSelfVisible(UnsurfacedFolderNode node, UnsurfacedFolderScanOptions options)
    {
        if (!options.IncludeCoveredFolders && node.Coverage != FolderCoverageKind.Unsurfaced)
            return false;

        return MatchesMediaFilter(node.Media, options.MediaFilter);
    }

    private static bool MatchesMediaFilter(FolderMediaKind media, UnsurfacedMediaFilter filter) =>
        filter switch
        {
            UnsurfacedMediaFilter.AllFolders => true,
            UnsurfacedMediaFilter.Images => media.HasFlag(FolderMediaKind.Images),
            UnsurfacedMediaFilter.Videos => media.HasFlag(FolderMediaKind.Videos),
            UnsurfacedMediaFilter.ImagesOrVideos => media.HasFlag(FolderMediaKind.Images) || media.HasFlag(FolderMediaKind.Videos),
            _ => true
        };

    private static void CollectUnsurfaced(UnsurfacedFolderNode node, List<UnsurfacedFolderNode> list)
    {
        if (node.Coverage == FolderCoverageKind.Unsurfaced)
            list.Add(node);

        foreach (var child in node.Children)
            CollectUnsurfaced(child, list);
    }
}
