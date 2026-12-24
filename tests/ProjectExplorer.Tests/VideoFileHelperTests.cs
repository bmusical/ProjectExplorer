using ProjectExplorer.Core.Services;

namespace ProjectExplorer.Tests;

public class VideoFileHelperTests
{
    [Theory]
    [InlineData(".mp4", true)]
    [InlineData(".MOV", true)]
    [InlineData("mkv", true)]
    [InlineData(".jpg", false)]
    [InlineData(".txt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsVideoExtension_ClassifiesCorrectly(string? ext, bool expected)
    {
        Assert.Equal(expected, VideoFileHelper.IsVideoExtension(ext));
    }

    [Theory]
    [InlineData(@"C:\clips\take.mp4", true)]
    [InlineData(@"C:\clips\take.webm", true)]
    [InlineData(@"C:\photos\shot.jpg", false)]
    [InlineData(@"C:\files\no_extension", false)]
    [InlineData(null, false)]
    public void IsVideoFile_ClassifiesCorrectly(string? path, bool expected)
    {
        Assert.Equal(expected, VideoFileHelper.IsVideoFile(path));
    }
}
