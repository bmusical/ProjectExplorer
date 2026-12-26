namespace ProjectExplorer.Core.Models;

public sealed class DocumentSearchHit
{
    public required string Path { get; init; }
    public required string FolderReferencePath { get; init; }
    public required string Snippet { get; init; }
}
