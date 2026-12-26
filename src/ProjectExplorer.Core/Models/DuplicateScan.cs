namespace ProjectExplorer.Core.Models;

/// <summary>
/// One file found under a folder reference during a duplicate scan.
/// </summary>
public sealed class DuplicateFileCopy
{
    public required string Path { get; init; }
    public required string FolderReferencePath { get; init; }
    public required string DriveRoot { get; init; }
    public required long Size { get; init; }
    public required string Sha256 { get; init; }
}

/// <summary>
/// Files that share a SHA-256 hash. These are true duplicates.
/// </summary>
public sealed class DuplicateGroup
{
    public required string Sha256 { get; init; }
    public required long Size { get; init; }
    public required IReadOnlyList<DuplicateFileCopy> Copies { get; init; }
    public bool CrossesDrives => Copies.Select(c => c.DriveRoot).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
}

/// <summary>
/// Files that share a name and size but not a hash. These look alike and are not byte-identical.
/// </summary>
public sealed class NearCopyGroup
{
    public required string FileName { get; init; }
    public required long Size { get; init; }
    public required IReadOnlyList<DuplicateFileCopy> Copies { get; init; }
    public bool CrossesDrives => Copies.Select(c => c.DriveRoot).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
}

public sealed class DuplicateScanResult
{
    public required IReadOnlyList<DuplicateGroup> Duplicates { get; init; }
    public required IReadOnlyList<NearCopyGroup> NearCopies { get; init; }
    public int FilesScanned { get; init; }
    public int FilesHashed { get; init; }
    public int FoldersScanned { get; init; }
}
