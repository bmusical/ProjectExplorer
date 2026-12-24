using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;

namespace ProjectExplorer.Tests;

public class FolderPathCoverageTests
{
    [Fact]
    public void CollectReferencedPaths_FindsNestedFolderReferencesAcrossProjects()
    {
        var nested = new Collection { Name = "Shoots" };
        nested.Children.Add(new FolderReference { RealPath = @"C:\Media\Weddings" });

        var projectA = new Project { Name = "A" };
        projectA.Children.Add(nested);
        projectA.Children.Add(new FileReference { FilePath = @"C:\Media\notes.txt" });

        var projectB = new Project { Name = "B" };
        projectB.Children.Add(new FolderReference { RealPath = @"D:\Video\Raw" });

        var paths = FolderPathCoverage.CollectReferencedPaths([projectA, projectB]);

        Assert.Equal(2, paths.Count);
        Assert.Contains(paths, p => p.EndsWith(@"Media\Weddings", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith("Media/Weddings", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(paths, p => p.EndsWith(@"Video\Raw", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith("Video/Raw", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CollectReferencedPaths_SkipsBlankAndDuplicatePaths()
    {
        var project = new Project { Name = "A" };
        project.Children.Add(new FolderReference { RealPath = @"C:\Media\Weddings" });
        project.Children.Add(new FolderReference { RealPath = @"C:\Media\Weddings\" });
        project.Children.Add(new FolderReference { RealPath = "   " });

        var paths = FolderPathCoverage.CollectReferencedPaths([project]);

        Assert.Single(paths);
    }

    [Fact]
    public void Classify_ExactMatch_IsAlreadyReferenced()
    {
        var referenced = FolderPathCoverage.CollectReferencedPaths(
        [
            ProjectWithFolder(@"C:\Media\Weddings")
        ]);

        Assert.Equal(
            FolderCoverageKind.AlreadyReferenced,
            FolderPathCoverage.Classify(@"C:\Media\Weddings\", referenced));
    }

    [Fact]
    public void Classify_ChildOfReferencedFolder_IsCoveredByAncestor()
    {
        var referenced = FolderPathCoverage.CollectReferencedPaths(
        [
            ProjectWithFolder(@"C:\Media")
        ]);

        Assert.Equal(
            FolderCoverageKind.CoveredByAncestor,
            FolderPathCoverage.Classify(@"C:\Media\Weddings", referenced));
    }

    [Fact]
    public void Classify_SiblingWithSharedPrefix_IsUnsurfaced()
    {
        var referenced = FolderPathCoverage.CollectReferencedPaths(
        [
            ProjectWithFolder(@"C:\Media")
        ]);

        Assert.Equal(
            FolderCoverageKind.Unsurfaced,
            FolderPathCoverage.Classify(@"C:\MediaBackup", referenced));
    }

    [Fact]
    public void Classify_IsCaseInsensitive()
    {
        var referenced = FolderPathCoverage.CollectReferencedPaths(
        [
            ProjectWithFolder(@"C:\Media\Weddings")
        ]);

        Assert.Equal(
            FolderCoverageKind.AlreadyReferenced,
            FolderPathCoverage.Classify(@"c:\media\weddings", referenced));
    }

    [Fact]
    public void ProjectContainsPath_FindsNestedReferenceInThatProjectOnly()
    {
        var collection = new Collection { Name = "Shoots" };
        collection.Children.Add(new FolderReference { RealPath = @"C:\Media\Weddings" });
        var project = new Project { Name = "A" };
        project.Children.Add(collection);

        var other = new Project { Name = "B" };

        Assert.True(FolderPathCoverage.ProjectContainsPath(project, @"c:\media\weddings\"));
        Assert.False(FolderPathCoverage.ProjectContainsPath(other, @"C:\Media\Weddings"));
        Assert.False(FolderPathCoverage.ProjectContainsPath(project, @"C:\Media\Other"));
    }

    [Fact]
    public void IsDescendantOf_RequiresASeparatorAfterTheAncestor()
    {
        Assert.True(FolderPathCoverage.IsDescendantOf(@"C:\Media\Weddings", @"C:\Media"));
        Assert.False(FolderPathCoverage.IsDescendantOf(@"C:\MediaBackup", @"C:\Media"));
        Assert.False(FolderPathCoverage.IsDescendantOf(@"C:\Media", @"C:\Media"));
    }

    private static Project ProjectWithFolder(string path)
    {
        var project = new Project { Name = "P" };
        project.Children.Add(new FolderReference { RealPath = path });
        return project;
    }
}
