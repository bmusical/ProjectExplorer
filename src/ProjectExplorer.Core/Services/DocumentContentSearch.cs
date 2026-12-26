using ProjectExplorer.Core.Models;

namespace ProjectExplorer.Core.Services;

/// <summary>
/// Walks folder references and finds PDF and Office files whose text contains a keyword.
/// </summary>
public static class DocumentContentSearch
{
    public static List<DocumentSearchHit> Search(
        Project project,
        string query,
        Guid? collectionId = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var hits = new List<DocumentSearchHit>();
        if (string.IsNullOrWhiteSpace(query))
            return hits;

        foreach (var folder in DuplicateDetector.CollectFolderReferences(project, collectionId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(folder.RealPath) || !Directory.Exists(folder.RealPath))
                continue;

            progress?.Report($"Searching {folder.RealPath}");
            SearchFolder(folder.RealPath, folder.RealPath, query.Trim(), hits, progress, cancellationToken);
        }

        return hits;
    }

    private static void SearchFolder(
        string folderPath,
        string folderReferencePath,
        string query,
        List<DocumentSearchHit> hits,
        IProgress<string>? progress,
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
                    SearchFolder(entry, folderReferencePath, query, hits, progress, cancellationToken);
                    continue;
                }

                if (!DocumentTextExtractor.IsSupported(entry))
                    continue;

                progress?.Report($"Reading {entry}");
                var text = DocumentTextExtractor.TryExtract(entry);
                if (string.IsNullOrEmpty(text))
                    continue;

                var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;

                hits.Add(new DocumentSearchHit
                {
                    Path = entry,
                    FolderReferencePath = folderReferencePath,
                    Snippet = Snippet(text, index, query.Length)
                });
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
            }
        }
    }

    private static string Snippet(string text, int index, int length)
    {
        var start = Math.Max(0, index - 40);
        var end = Math.Min(text.Length, index + length + 40);
        var snippet = text[start..end].Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (start > 0) snippet = "..." + snippet;
        if (end < text.Length) snippet += "...";
        return snippet;
    }
}
