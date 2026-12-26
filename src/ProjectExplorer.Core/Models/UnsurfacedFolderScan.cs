namespace ProjectExplorer.Core.Models;

/// <summary>
/// How a disk folder relates to the folder references already stored in the nest.
/// </summary>
public enum FolderCoverageKind
{
    /// <summary>No folder reference points at this path or at an ancestor of it.</summary>
    Unsurfaced,

    /// <summary>A folder reference points at this exact path.</summary>
    AlreadyReferenced,

    /// <summary>A folder reference points at an ancestor, so this folder is already reachable.</summary>
    CoveredByAncestor
}

/// <summary>
/// Media found in a folder (and, depending on scan depth, in descendant folders).
/// </summary>
[Flags]
public enum FolderMediaKind
{
    None = 0,
    Images = 1,
    Videos = 2
}

/// <summary>
/// Which folders a scan keeps after media matching.
/// </summary>
public enum UnsurfacedMediaFilter
{
    AllFolders,
    Images,
    Videos,
    ImagesOrVideos
}

/// <summary>
/// Options for <see cref="Services.UnsurfacedFolderScanner"/>.
/// </summary>
public sealed class UnsurfacedFolderScanOptions
{
    /// <summary>
    /// When false (the default), folders already referenced or covered by an ancestor
    /// stay in the tree only when they are needed to reach an unsurfaced descendant.
    /// </summary>
    public bool IncludeCoveredFolders { get; init; }

    public UnsurfacedMediaFilter MediaFilter { get; init; } = UnsurfacedMediaFilter.AllFolders;

    /// <summary>
    /// How far below a folder to look for matching media. 0 = this folder only;
    /// 1 (the default) = this folder plus its immediate children.
    /// </summary>
    public int MediaScanDepth { get; init; } = 1;
}

/// <summary>
/// One node in the disk tree returned by an unsurfaced-folder scan.
/// </summary>
public sealed class UnsurfacedFolderNode
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public FolderCoverageKind Coverage { get; init; }
    public FolderMediaKind Media { get; init; }
    public bool IsAccessible { get; init; } = true;
    public bool HasChildren { get; init; }
    public IReadOnlyList<UnsurfacedFolderNode> Children { get; init; } = [];
}

/// <summary>
/// One drive under This PC, named the way File Explorer names it.
/// </summary>
public sealed class ComputerDriveEntry
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public FolderCoverageKind Coverage { get; init; }
    public bool IsAccessible { get; init; } = true;
    public bool HasChildren { get; init; }
}

/// <summary>
/// File and folder counts for one disk folder, including files in subfolders.
/// </summary>
public sealed class FolderContentSummary
{
    public int ImmediateFolderCount { get; init; }
    public int ImmediateFileCount { get; init; }
    public int RecursiveFileCount { get; init; }
    public int RecursiveImageCount { get; init; }
    public bool IsAccessible { get; init; } = true;

    public string ToShortLabel()
    {
        if (!IsAccessible)
            return "unavailable";
        if (RecursiveImageCount > 0)
            return $"{RecursiveFileCount} files, {RecursiveImageCount} images";
        if (RecursiveFileCount > 0)
            return $"{RecursiveFileCount} files";
        if (ImmediateFolderCount > 0)
            return $"{ImmediateFolderCount} folders";
        return "empty";
    }
}
