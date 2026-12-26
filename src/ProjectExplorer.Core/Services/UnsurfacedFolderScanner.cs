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

        // Normalize turns C:\ into C:. On Windows, C: means the process current
        // folder on that drive, not the drive root, so listing must use C:\.
        var directoryRoot = DirectoryPath(normalizedRoot);
        if (!Directory.Exists(directoryRoot))
            throw new DirectoryNotFoundException($"Scan root was not found: {directoryRoot}");

        options ??= new UnsurfacedFolderScanOptions();
        if (options.MediaScanDepth < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "MediaScanDepth cannot be negative.");

        var referenced = FolderPathCoverage.CollectReferencedPaths(projects);
        var walked = Walk(directoryRoot, referenced, options, cancellationToken);
        return Prune(walked, options, isRoot: true)
            ?? new UnsurfacedFolderNode
            {
                Name = walked.Name,
                Path = walked.Path,
                Coverage = walked.Coverage,
                Media = walked.Media,
                IsAccessible = walked.IsAccessible,
                HasChildren = false,
                Children = []
            };
    }

    /// <summary>
    /// Drives shown under This PC, using the same volume labels File Explorer uses.
    /// </summary>
    public static IReadOnlyList<ComputerDriveEntry> ListDrives(IEnumerable<Project> projects)
    {
        var referenced = FolderPathCoverage.CollectReferencedPaths(projects);
        var drives = new List<ComputerDriveEntry>();

        foreach (var drive in DriveInfo.GetDrives().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            var path = drive.RootDirectory.FullName;
            var accessible = drive.IsReady;
            drives.Add(new ComputerDriveEntry
            {
                Name = DriveDisplayName(drive),
                Path = path,
                Coverage = FolderPathCoverage.Classify(path, referenced),
                IsAccessible = accessible,
                HasChildren = accessible && HasVisibleSubfolders(path)
            });
        }

        return drives;
    }

    /// <summary>
    /// Immediate child folders of <paramref name="folderPath"/>, classified against
    /// the nest. Does not walk grandchildren; the finder tree loads those on expand.
    /// </summary>
    public static IReadOnlyList<UnsurfacedFolderNode> ListImmediateFolders(
        string folderPath,
        IEnumerable<Project> projects,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            throw new ArgumentException("A folder path is required.", nameof(folderPath));

        var normalized = FolderPathCoverage.Normalize(folderPath)
            ?? throw new ArgumentException("The folder path could not be resolved.", nameof(folderPath));

        var directoryPath = DirectoryPath(normalized);
        if (!Directory.Exists(directoryPath))
            throw new DirectoryNotFoundException($"Folder was not found: {directoryPath}");

        var referenced = FolderPathCoverage.CollectReferencedPaths(projects);
        var children = new List<UnsurfacedFolderNode>();

        foreach (var dir in EnumerateVisibleDirectories(directoryPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            children.Add(DescribeFolder(dir, referenced));
        }

        return children;
    }

    /// <summary>
    /// Counts files in <paramref name="folderPath"/>, including nested folders.
    /// Used by the finder tree so a parent such as DCIM can show how many pictures it holds.
    /// </summary>
    public static FolderContentSummary SummarizeFolder(
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            throw new ArgumentException("A folder path is required.", nameof(folderPath));

        var normalized = FolderPathCoverage.Normalize(folderPath)
            ?? throw new ArgumentException("The folder path could not be resolved.", nameof(folderPath));
        var directoryPath = DirectoryPath(normalized);

        var immediateFolders = 0;
        var immediateFiles = 0;
        var recursiveFiles = 0;
        var recursiveImages = 0;

        try
        {
            foreach (var dir in EnumerateVisibleDirectories(directoryPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                immediateFolders++;
            }

            foreach (var file in Directory.GetFiles(directoryPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                immediateFiles++;
                recursiveFiles++;
                if (ImageFileHelper.IsImageFile(file))
                    recursiveImages++;
            }

            foreach (var dir in EnumerateVisibleDirectories(directoryPath))
            {
                CountNestedFiles(dir, cancellationToken, ref recursiveFiles, ref recursiveImages);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
        {
            return new FolderContentSummary { IsAccessible = false };
        }

        return new FolderContentSummary
        {
            ImmediateFolderCount = immediateFolders,
            ImmediateFileCount = immediateFiles,
            RecursiveFileCount = recursiveFiles,
            RecursiveImageCount = recursiveImages,
            IsAccessible = true
        };
    }

    private static void CountNestedFiles(
        string path,
        CancellationToken cancellationToken,
        ref int recursiveFiles,
        ref int recursiveImages)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            foreach (var file in Directory.GetFiles(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                recursiveFiles++;
                if (ImageFileHelper.IsImageFile(file))
                    recursiveImages++;
            }

            foreach (var dir in EnumerateVisibleDirectories(path))
                CountNestedFiles(dir, cancellationToken, ref recursiveFiles, ref recursiveImages);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Skip unreadable descendants; the parent summary still includes what could be read.
        }
    }

    internal static string DriveDisplayName(DriveInfo drive)
    {
        var letter = drive.Name.TrimEnd('\\', '/');
        string label;
        try
        {
            label = drive.IsReady ? drive.VolumeLabel : string.Empty;
        }
        catch (IOException)
        {
            label = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            label = drive.DriveType switch
            {
                DriveType.Removable => "Removable Disk",
                DriveType.CDRom => "CD Drive",
                DriveType.Network => "Network Drive",
                DriveType.Ram => "RAM Disk",
                _ => "Local Disk"
            };
        }

        return $"{label} ({letter})";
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
            HasChildren = children.Count > 0,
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
            HasChildren = keptChildren.Count > 0,
            Children = keptChildren
        };
    }

    private static UnsurfacedFolderNode DescribeFolder(string path, IReadOnlyCollection<string> referenced)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name))
            name = path;

        var accessible = true;
        var hasChildren = false;
        try
        {
            hasChildren = HasVisibleSubfolders(path);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            accessible = false;
        }

        return new UnsurfacedFolderNode
        {
            Name = name,
            Path = path,
            Coverage = FolderPathCoverage.Classify(path, referenced),
            IsAccessible = accessible,
            HasChildren = hasChildren,
            Children = []
        };
    }

    private static bool HasVisibleSubfolders(string path)
    {
        try
        {
            return EnumerateVisibleDirectories(path).Any();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static IEnumerable<string> EnumerateVisibleDirectories(string path)
    {
        return Directory.GetDirectories(path)
            .Where(dir => !IsExplorerHiddenNavFolder(dir))
            .OrderBy(dir => dir, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsExplorerHiddenNavFolder(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            var attributes = File.GetAttributes(path);
            return attributes.HasFlag(FileAttributes.Hidden) && attributes.HasFlag(FileAttributes.System);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Drive roots stay as <c>C:\</c>; other paths use the normalized form.
    /// </summary>
    private static string DirectoryPath(string normalized)
    {
        if (normalized.Length == 2 && normalized[1] == ':')
            return normalized + Path.DirectorySeparatorChar;
        return normalized;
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
