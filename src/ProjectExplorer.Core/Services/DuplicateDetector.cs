using System.Security.Cryptography;
using ProjectExplorer.Core.Models;

namespace ProjectExplorer.Core.Services;

/// <summary>
/// Finds true duplicates (same SHA-256) and near-copies (same name and size,
/// different hash) among files under a project's folder references.
/// </summary>
public static class DuplicateDetector
{
    public static DuplicateScanResult Scan(
        Project project,
        Guid? collectionId = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var folders = CollectFolderReferences(project, collectionId);
        var files = new List<FileCandidate>();

        foreach (var folder in folders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(folder.RealPath) || !Directory.Exists(folder.RealPath))
                continue;

            progress?.Report($"Listing {folder.RealPath}");
            CollectFiles(folder.RealPath, folder.RealPath, files, cancellationToken);
        }

        var bySize = files.GroupBy(f => f.Size).Where(g => g.Count() > 1).ToList();
        var hashed = new List<DuplicateFileCopy>();
        var hashedCount = 0;

        foreach (var sizeGroup in bySize)
        {
            foreach (var candidate in sizeGroup)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report($"Hashing {candidate.Path}");
                var hash = TryHash(candidate.Path, cancellationToken);
                if (hash is null)
                    continue;

                hashedCount++;
                hashed.Add(new DuplicateFileCopy
                {
                    Path = candidate.Path,
                    FolderReferencePath = candidate.FolderReferencePath,
                    DriveRoot = candidate.DriveRoot,
                    Size = candidate.Size,
                    Sha256 = hash
                });
            }
        }

        var duplicates = hashed
            .GroupBy(f => f.Sha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => new DuplicateGroup
            {
                Sha256 = g.Key,
                Size = g.First().Size,
                Copies = g.OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase).ToList()
            })
            .OrderByDescending(g => g.Copies.Count)
            .ThenBy(g => g.Copies[0].Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var duplicatePaths = duplicates
            .SelectMany(g => g.Copies)
            .Select(c => c.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nearCopies = hashed
            .Where(f => !duplicatePaths.Contains(f.Path))
            .GroupBy(f => (Name: Path.GetFileName(f.Path), f.Size), new NameSizeComparer())
            .Where(g => g.Select(c => c.Sha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(g => new NearCopyGroup
            {
                FileName = g.Key.Name,
                Size = g.Key.Size,
                Copies = g.OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase).ToList()
            })
            .OrderBy(g => g.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DuplicateScanResult
        {
            Duplicates = duplicates,
            NearCopies = nearCopies,
            FilesScanned = files.Count,
            FilesHashed = hashedCount,
            FoldersScanned = folders.Count
        };
    }

    public static List<FolderReference> CollectFolderReferences(Project project, Guid? collectionId)
    {
        var roots = collectionId is Guid id
            ? project.FindCollection(id)?.Children ?? []
            : project.Children;

        var folders = new List<FolderReference>();
        CollectFolderReferences(roots, folders);
        return folders;
    }

    private static void CollectFolderReferences(IEnumerable<ProjectChild> children, List<FolderReference> folders)
    {
        foreach (var child in children)
        {
            if (child is FolderReference folder)
                folders.Add(folder);
            else if (child is Collection collection)
                CollectFolderReferences(collection.Children, folders);
        }
    }

    private static void CollectFiles(
        string folderPath,
        string folderReferencePath,
        List<FileCandidate> files,
        CancellationToken cancellationToken)
    {
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(folderPath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var attributes = File.GetAttributes(entry);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    continue;

                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    var name = Path.GetFileName(entry);
                    if (name is "$Recycle.Bin" or "System Volume Information")
                        continue;
                    CollectFiles(entry, folderReferencePath, files, cancellationToken);
                    continue;
                }

                var info = new FileInfo(entry);
                files.Add(new FileCandidate(
                    info.FullName,
                    folderReferencePath,
                    Path.GetPathRoot(info.FullName) ?? "",
                    info.Length));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
            }
        }
    }

    private static string? TryHash(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sha = SHA256.Create();
            var buffer = new byte[81920];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sha.TransformBlock(buffer, 0, read, null, 0);
            }

            sha.TransformFinalBlock([], 0, 0);
            return Convert.ToHexString(sha.Hash!);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private sealed record FileCandidate(string Path, string FolderReferencePath, string DriveRoot, long Size);

    private sealed class NameSizeComparer : IEqualityComparer<(string Name, long Size)>
    {
        public bool Equals((string Name, long Size) x, (string Name, long Size) y) =>
            x.Size == y.Size && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Name, long Size) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name), obj.Size);
    }
}
