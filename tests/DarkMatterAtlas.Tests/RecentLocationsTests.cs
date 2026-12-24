using DarkMatterAtlas.Core;

namespace DarkMatterAtlas.Tests;

public sealed class RecentLocationsTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("AtlasRecent-");
    private string HistoryFile => Path.Combine(root.FullName, "recent.json");

    [Fact]
    public async Task KeepsTenDistinctLocationsAcrossRestarts()
    {
        var recent = new RecentLocations(HistoryFile);
        for (int i = 0; i < 10; i++)
            await recent.RememberAsync(new(Path.Combine(root.FullName, i.ToString())));

        var path = Path.Combine(root.FullName, "0");
        await recent.RememberAsync(new(path + Path.DirectorySeparatorChar, "updated"));
        var expired = await recent.RememberAsync(new(Path.Combine(root.FullName, "10")));
        Assert.Equal(Path.Combine(root.FullName, "1"), expired?.Path);

        var reopened = new RecentLocations(HistoryFile);
        await reopened.LoadAsync();
        Assert.Equal(10, reopened.Places.Count);
        Assert.Equal(Path.Combine(root.FullName, "10"), reopened.Places[0].Path);
        Assert.Equal("updated", reopened.Places[1].AccessData);
        Assert.Equal(reopened.Find(path), reopened.Places[1]);
        Assert.Equal(Path.Combine(root.FullName, "2"), reopened.Places[^1].Path);
    }

    [Fact]
    public async Task HandlesAnUnreadableListWithoutLosingNewScans()
    {
        await File.WriteAllTextAsync(HistoryFile, "{incomplete");
        var recent = new RecentLocations(HistoryFile);
        await recent.LoadAsync();
        Assert.Empty(recent.Places);
        await recent.RememberAsync(new(root.FullName));
        var reopened = new RecentLocations(HistoryFile);
        await reopened.LoadAsync();
        Assert.Equal(root.FullName, Assert.Single(reopened.Places).Path);
    }

    [Fact]
    public async Task WindowsDrivesAndUncSharesAreNormalizedWithoutConnecting()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(@"E:\", RecentLocations.ParsePath("E:"));
        Assert.Equal(@"E:\Scott", RecentLocations.ParsePath("\"E:/Scott/\""));
        Assert.Equal(@"\\host\share\work", RecentLocations.ParsePath(@"\\host\share\work\"));
        Assert.Throws<ArgumentException>(() => RecentLocations.ParsePath(@"\\host"));
        Assert.Throws<ArgumentException>(() => RecentLocations.ParsePath(@"E:folder"));
        var recent = new RecentLocations(HistoryFile);
        await recent.RememberAsync(new(@"\\host\share\work"));
        await recent.RememberAsync(new(@"\\HOST\SHARE\WORK\"));
        Assert.Single(recent.Places);
    }

    public void Dispose() => root.Delete(true);
}
