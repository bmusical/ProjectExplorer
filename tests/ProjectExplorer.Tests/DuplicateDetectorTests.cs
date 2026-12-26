using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;

namespace ProjectExplorer.Tests;

public class DuplicateDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dup-scan-" + Guid.NewGuid().ToString("N"));

    public DuplicateDetectorTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* temp cleanup */ }
    }

    [Fact]
    public void Scan_FindsTrueDuplicatesAndNearCopies()
    {
        var left = Path.Combine(_root, "left");
        var right = Path.Combine(_root, "right");
        Directory.CreateDirectory(left);
        Directory.CreateDirectory(right);

        File.WriteAllText(Path.Combine(left, "same.txt"), "identical-bytes");
        File.WriteAllText(Path.Combine(right, "same.txt"), "identical-bytes");
        File.WriteAllText(Path.Combine(left, "near.txt"), "version-one");
        File.WriteAllText(Path.Combine(right, "near.txt"), "version-two");
        File.WriteAllText(Path.Combine(left, "unique.txt"), "only-here");

        var project = new Project { Name = "Photo Mining" };
        project.Children.Add(new FolderReference { RealPath = left, ParentId = project.Id });
        project.Children.Add(new FolderReference { RealPath = right, ParentId = project.Id });

        var result = DuplicateDetector.Scan(project);

        Assert.Single(result.Duplicates);
        Assert.Equal(2, result.Duplicates[0].Copies.Count);
        Assert.Contains(result.Duplicates[0].Copies, c => c.Path.EndsWith(Path.Combine("left", "same.txt")));
        Assert.Contains(result.Duplicates[0].Copies, c => c.Path.EndsWith(Path.Combine("right", "same.txt")));

        Assert.Single(result.NearCopies);
        Assert.Equal("near.txt", result.NearCopies[0].FileName);
        Assert.Equal(2, result.NearCopies[0].Copies.Count);
        Assert.DoesNotContain(result.Duplicates.SelectMany(g => g.Copies), c => c.Path.Contains("unique.txt"));
    }

    [Fact]
    public void Scan_CollectionScope_IgnoresFoldersOutsideTheCollection()
    {
        var inside = Path.Combine(_root, "inside");
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(inside);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(inside, "a.txt"), "shared");
        File.WriteAllText(Path.Combine(outside, "a.txt"), "shared");

        var project = new Project { Name = "Photo Mining" };
        var collection = new Collection { Name = "Review", ParentId = project.Id };
        collection.Children.Add(new FolderReference { RealPath = inside, ParentId = collection.Id });
        project.Children.Add(collection);
        project.Children.Add(new FolderReference { RealPath = outside, ParentId = project.Id });

        var scoped = DuplicateDetector.Scan(project, collection.Id);
        Assert.Empty(scoped.Duplicates);

        var whole = DuplicateDetector.Scan(project);
        Assert.Single(whole.Duplicates);
    }
}
