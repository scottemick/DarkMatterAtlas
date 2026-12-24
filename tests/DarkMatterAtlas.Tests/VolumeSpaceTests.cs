using DarkMatterAtlas.Core;

namespace DarkMatterAtlas.Tests;

public sealed class VolumeSpaceTests
{
    [Fact]
    public void SelectedVolumesUseCapacityWeightedTotals()
    {
        var all = VolumeSpace.Combine([new(40, 80), new(20, 220)]);
        Assert.Equal(60, all.Available);
        Assert.Equal(240, all.Used);
        Assert.Equal(300, all.Capacity);
        Assert.Equal(0.2, all.FractionFree);
        Assert.Equal(new VolumeSpace(0, 0), VolumeSpace.Combine([]));
    }

    [Fact]
    public void NestedDirectoryReportsItsVolume()
    {
        var path = Path.GetTempPath();
        var result = VolumeSpace.Read(new StorageItem(path, null, true));
        Assert.NotNull(result);
        Assert.True(result.Capacity > 0);
        Assert.InRange(result.Available, 0L, result.Capacity);
        if (OperatingSystem.IsWindows())
            Assert.Equal(new DriveInfo(Path.GetPathRoot(path)!).TotalSize, result.Capacity);
    }

    [Fact]
    public void UnavailableLocationsDoNotShowTheHostsDrive()
    {
        Assert.Null(VolumeSpace.Read(new StorageItem(Path.GetTempPath(), null, true, documentId: "provider")));
        Assert.Null(VolumeSpace.Read(new StorageItem("relative", null, true)));
        Assert.Null(VolumeSpace.Read(new StorageItem(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), null, true)));
    }

    [Theory]
    [InlineData(0, 100, 0)]
    [InlineData(25, 100, 0.25)]
    [InlineData(200, 100, 1)]
    public void GaugeStaysInRange(long available, long capacity, double fraction) =>
        Assert.Equal(fraction, new VolumeSpace(available, capacity).FractionFree);
}
