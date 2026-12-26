using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;

namespace ProjectExplorer.Tests;

public class UnsurfacedFolderScannerTests : IDisposable
{
    private readonly string _root;

    public UnsurfacedFolderScannerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"ProjectExplorer_Unsurfaced_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Temp cleanup is best-effort.
        }
    }

    [Fact]
    public void Scan_HidesReferencedFolderAndItsChildren()
    {
        var referenced = CreateDir("Referenced");
        CreateDir(@"Referenced\Child");
        var loose = CreateDir("Loose");

        var tree = UnsurfacedFolderScanner.Scan(_root, [ProjectWithFolder(referenced)]);
        var unsurfaced = UnsurfacedFolderScanner.ListUnsurfaced(tree);

        Assert.Contains(unsurfaced, n => PathsEqual(n.Path, loose));
        Assert.DoesNotContain(unsurfaced, n => PathsEqual(n.Path, referenced));
        Assert.DoesNotContain(tree.Children, n => PathsEqual(n.Path, referenced));
        Assert.Contains(tree.Children, n => PathsEqual(n.Path, loose));
    }

    [Fact]
    public void Scan_WhenRootIsAlreadyReferenced_HidesCoveredDescendantsUnlessAsked()
    {
        var library = CreateDir("Library");
        var loose = CreateDir(@"Library\Loose");

        var tree = UnsurfacedFolderScanner.Scan(_root, [ProjectWithFolder(_root)]);

        Assert.Equal(FolderCoverageKind.AlreadyReferenced, tree.Coverage);
        Assert.Empty(UnsurfacedFolderScanner.ListUnsurfaced(tree));
        Assert.Empty(tree.Children);

        var withCovered = UnsurfacedFolderScanner.Scan(
            _root,
            [ProjectWithFolder(_root)],
            new UnsurfacedFolderScanOptions { IncludeCoveredFolders = true });

        Assert.Contains(withCovered.Children, n => PathsEqual(n.Path, library));
        var libraryNode = withCovered.Children.Single(n => PathsEqual(n.Path, library));
        Assert.Equal(FolderCoverageKind.CoveredByAncestor, libraryNode.Coverage);
        Assert.Contains(libraryNode.Children, n => PathsEqual(n.Path, loose));
    }

    [Fact]
    public void Scan_KeepsUnreferencedParentSoUnsurfacedChildIsReachable()
    {
        var library = CreateDir("Library");
        var referencedChild = CreateDir(@"Library\Already");
        var loose = CreateDir(@"Library\Loose");

        var tree = UnsurfacedFolderScanner.Scan(_root, [ProjectWithFolder(referencedChild)]);
        var libraryNode = Assert.Single(tree.Children, n => PathsEqual(n.Path, library));

        Assert.Equal(FolderCoverageKind.Unsurfaced, libraryNode.Coverage);
        Assert.Contains(libraryNode.Children, n => PathsEqual(n.Path, loose));
        Assert.DoesNotContain(libraryNode.Children, n => PathsEqual(n.Path, referencedChild));
    }

    [Fact]
    public void Scan_IncludeCoveredFolders_ShowsReferencedAndCoveredNodes()
    {
        var referenced = CreateDir("Referenced");
        var child = CreateDir(@"Referenced\Child");

        var tree = UnsurfacedFolderScanner.Scan(
            _root,
            [ProjectWithFolder(referenced)],
            new UnsurfacedFolderScanOptions { IncludeCoveredFolders = true });

        var referencedNode = Assert.Single(tree.Children, n => PathsEqual(n.Path, referenced));
        Assert.Equal(FolderCoverageKind.AlreadyReferenced, referencedNode.Coverage);
        var childNode = Assert.Single(referencedNode.Children, n => PathsEqual(n.Path, child));
        Assert.Equal(FolderCoverageKind.CoveredByAncestor, childNode.Coverage);
    }

    [Fact]
    public void Scan_ImageFilter_KeepsFolderWithImageAndItsAncestor()
    {
        var photos = CreateDir("Photos");
        File.WriteAllText(Path.Combine(photos, "shot.jpg"), "x");
        var docs = CreateDir("Docs");
        File.WriteAllText(Path.Combine(docs, "notes.txt"), "x");

        var tree = UnsurfacedFolderScanner.Scan(
            _root,
            [],
            new UnsurfacedFolderScanOptions { MediaFilter = UnsurfacedMediaFilter.Images });

        Assert.Contains(tree.Children, n => PathsEqual(n.Path, photos));
        Assert.DoesNotContain(tree.Children, n => PathsEqual(n.Path, docs));
        var photosNode = tree.Children.Single(n => PathsEqual(n.Path, photos));
        Assert.True(photosNode.Media.HasFlag(FolderMediaKind.Images));
    }

    [Fact]
    public void Scan_VideoFilter_MatchesVideoInImmediateChildWhenDepthIsOne()
    {
        var shoot = CreateDir("Shoot");
        var raw = CreateDir(@"Shoot\Raw");
        File.WriteAllText(Path.Combine(raw, "clip.mp4"), "x");
        var empty = CreateDir("Empty");

        var tree = UnsurfacedFolderScanner.Scan(
            _root,
            [],
            new UnsurfacedFolderScanOptions
            {
                MediaFilter = UnsurfacedMediaFilter.Videos,
                MediaScanDepth = 1
            });

        var shootNode = Assert.Single(tree.Children, n => PathsEqual(n.Path, shoot));
        Assert.True(shootNode.Media.HasFlag(FolderMediaKind.Videos));
        Assert.Contains(shootNode.Children, n => PathsEqual(n.Path, raw));
        Assert.DoesNotContain(tree.Children, n => PathsEqual(n.Path, empty));
    }

    [Fact]
    public void Scan_VideoFilter_DepthZero_DoesNotMatchChildVideo()
    {
        var shoot = CreateDir("Shoot");
        var raw = CreateDir(@"Shoot\Raw");
        File.WriteAllText(Path.Combine(raw, "clip.mp4"), "x");

        var tree = UnsurfacedFolderScanner.Scan(
            _root,
            [],
            new UnsurfacedFolderScanOptions
            {
                MediaFilter = UnsurfacedMediaFilter.Videos,
                MediaScanDepth = 0
            });

        // Raw itself contains the video, so Raw is kept and Shoot is kept as its ancestor.
        var shootNode = Assert.Single(tree.Children);
        Assert.True(PathsEqual(shootNode.Path, shoot));
        Assert.False(shootNode.Media.HasFlag(FolderMediaKind.Videos));
        Assert.Contains(shootNode.Children, n => PathsEqual(n.Path, raw));
    }

    [Fact]
    public void Scan_ImagesOrVideos_KeepsEitherKind()
    {
        var photos = CreateDir("Photos");
        File.WriteAllText(Path.Combine(photos, "shot.png"), "x");
        var clips = CreateDir("Clips");
        File.WriteAllText(Path.Combine(clips, "clip.mov"), "x");
        var docs = CreateDir("Docs");
        File.WriteAllText(Path.Combine(docs, "notes.txt"), "x");

        var tree = UnsurfacedFolderScanner.Scan(
            _root,
            [],
            new UnsurfacedFolderScanOptions { MediaFilter = UnsurfacedMediaFilter.ImagesOrVideos });

        Assert.Contains(tree.Children, n => PathsEqual(n.Path, photos));
        Assert.Contains(tree.Children, n => PathsEqual(n.Path, clips));
        Assert.DoesNotContain(tree.Children, n => PathsEqual(n.Path, docs));
    }

    [Fact]
    public void Scan_MissingRoot_Throws()
    {
        var missing = Path.Combine(_root, "does-not-exist");
        Assert.Throws<DirectoryNotFoundException>(() => UnsurfacedFolderScanner.Scan(missing, []));
    }

    [Fact]
    public void Scan_BlankRoot_Throws()
    {
        Assert.Throws<ArgumentException>(() => UnsurfacedFolderScanner.Scan("  ", []));
    }

    [Fact]
    public void Scan_CancelledToken_Throws()
    {
        CreateDir("Any");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            UnsurfacedFolderScanner.Scan(_root, [], cancellationToken: cts.Token));
    }

    [Fact]
    public void Scan_FindsFolderReferencesNestedInCollections()
    {
        var referenced = CreateDir("Referenced");
        var collection = new Collection { Name = "Shoots" };
        collection.Children.Add(new FolderReference { RealPath = referenced });
        var project = new Project { Name = "P" };
        project.Children.Add(collection);

        var tree = UnsurfacedFolderScanner.Scan(_root, [project]);

        Assert.DoesNotContain(tree.Children, n => PathsEqual(n.Path, referenced));
    }

    [Fact]
    public void ListImmediateFolders_ReturnsOnlyDirectChildren()
    {
        var child = CreateDir("Child");
        CreateDir(@"Child\Grandchild");
        var sibling = CreateDir("Sibling");

        var listed = UnsurfacedFolderScanner.ListImmediateFolders(_root, []);

        Assert.Contains(listed, n => PathsEqual(n.Path, child));
        Assert.Contains(listed, n => PathsEqual(n.Path, sibling));
        Assert.DoesNotContain(listed, n => n.Name == "Grandchild");
        Assert.True(listed.Single(n => PathsEqual(n.Path, child)).HasChildren);
        Assert.False(listed.Single(n => PathsEqual(n.Path, sibling)).HasChildren);
    }

    [Fact]
    public void ListImmediateFolders_ClassifiesReferencedChild()
    {
        var referenced = CreateDir("Referenced");
        var loose = CreateDir("Loose");

        var listed = UnsurfacedFolderScanner.ListImmediateFolders(_root, [ProjectWithFolder(referenced)]);

        Assert.Equal(FolderCoverageKind.AlreadyReferenced, listed.Single(n => PathsEqual(n.Path, referenced)).Coverage);
        Assert.Equal(FolderCoverageKind.Unsurfaced, listed.Single(n => PathsEqual(n.Path, loose)).Coverage);
    }

    [Fact]
    public void ListImmediateFolders_DriveRoot_ListsDriveFoldersNotCurrentDirectory()
    {
        var driveRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        var listed = UnsurfacedFolderScanner.ListImmediateFolders(driveRoot, []);
        var driveNames = Directory.GetDirectories(driveRoot)
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentNames = Directory.GetDirectories(driveRoot.TrimEnd('\\'))
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(listed);
        Assert.All(listed, n => Assert.Contains(n.Name, driveNames));
        if (!currentNames.SetEquals(driveNames))
            Assert.Contains(listed, n => !currentNames.Contains(n.Name));
    }

    [Fact]
    public void SummarizeFolder_CountsNestedFilesAndImages()
    {
        var parent = CreateDir("DCIM");
        var camera = CreateDir(@"DCIM\Camera");
        File.WriteAllText(Path.Combine(camera, "shot.jpg"), "x");
        File.WriteAllText(Path.Combine(camera, "clip.mp4"), "x");
        File.WriteAllText(Path.Combine(parent, "note.txt"), "x");

        var summary = UnsurfacedFolderScanner.SummarizeFolder(parent);

        Assert.True(summary.IsAccessible);
        Assert.Equal(1, summary.ImmediateFolderCount);
        Assert.Equal(1, summary.ImmediateFileCount);
        Assert.Equal(3, summary.RecursiveFileCount);
        Assert.Equal(1, summary.RecursiveImageCount);
        Assert.Contains("images", summary.ToShortLabel());
    }

    [Fact]
    public void ListDrives_IncludesSystemDriveWithExplorerLabel()
    {
        var drives = UnsurfacedFolderScanner.ListDrives([]);
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        var system = Assert.Single(drives, d => PathsEqual(d.Path, systemRoot));

        Assert.Contains("(", system.Name);
        Assert.Contains(systemRoot.TrimEnd('\\'), system.Name);
        Assert.True(system.IsAccessible);
    }

    private string CreateDir(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    private static Project ProjectWithFolder(string path)
    {
        var project = new Project { Name = "P" };
        project.Children.Add(new FolderReference { RealPath = path });
        return project;
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            FolderPathCoverage.Normalize(left),
            FolderPathCoverage.Normalize(right),
            StringComparison.OrdinalIgnoreCase);
}
