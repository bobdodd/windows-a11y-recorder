using Recorder.Coordinator;

namespace Recorder.Tests;

public sealed class RecordingSpaceTests
{
    private const long Gigabyte = 1024L * 1024 * 1024;

    private static readonly RecordingFolder Recordings = new(@"C:\Users\Tester\Documents\Recordings", "the recordings folder");
    private static readonly RecordingFolder Database = new(@"C:\Users\Tester\AppData\Local\Recorder\Database", "the recorder's database");

    [Fact]
    public void NoWarningIsGivenWhenEveryVolumeHasEnoughFreeSpace()
    {
        var volumes = RecordingSpace.Read([Recordings, Database], _ => new VolumeSpace(@"C:\", 316 * Gigabyte));

        Assert.Null(RecordingSpace.Warning(volumes));
    }

    [Fact]
    public void FoldersOnOneVolumeAreWarnedAboutTogetherWhenItIsLow()
    {
        var volumes = RecordingSpace.Read([Recordings, Database], _ => new VolumeSpace(@"C:\", 12 * Gigabyte + Gigabyte / 2));

        var volume = Assert.Single(volumes);
        Assert.Equal(["the recordings folder", "the recorder's database"], volume.Holds);
        var warning = RecordingSpace.Warning(volumes);
        Assert.NotNull(warning);
        Assert.Contains(@"C:\ has 12.5 GB free, less than 20.0 GB. It holds the recordings folder and the recorder's database.", warning);
        Assert.Contains("Free some space, or choose a recordings folder on another drive, before recording.", warning);
    }

    [Fact]
    public void OnlyTheLowVolumeIsNamedWhenTheFoldersAreOnDifferentVolumes()
    {
        var volumes = RecordingSpace.Read([Recordings with { Path = @"D:\Recordings" }, Database],
            path => path.StartsWith('D') ? new VolumeSpace(@"D:\", 3 * Gigabyte) : new VolumeSpace(@"C:\", 200 * Gigabyte));

        Assert.Equal(2, volumes.Count);
        var warning = RecordingSpace.Warning(volumes);
        Assert.NotNull(warning);
        Assert.Contains(@"D:\ has 3.0 GB free", warning);
        Assert.DoesNotContain(@"C:\ has", warning);
    }

    [Fact]
    public void AVolumeMountedInAFolderIsReadAsItsOwnVolume()
    {
        // The drive letter of a path does not say which volume it is on.
        var volumes = RecordingSpace.Read([Recordings with { Path = @"C:\Mounted\Recordings" }, Database],
            path => path.StartsWith(@"C:\Mounted", StringComparison.Ordinal) ?
                new VolumeSpace(@"C:\Mounted\", Gigabyte) : new VolumeSpace(@"C:\", 200 * Gigabyte));

        var warning = RecordingSpace.Warning(volumes);
        Assert.NotNull(warning);
        Assert.Contains(@"C:\Mounted\ has 1.0 GB free, less than 20.0 GB. It holds the recordings folder.", warning);
    }

    [Fact]
    public void FreeSpaceThatCannotBeReadIsWarnedAboutAndNotTakenAsEnough()
    {
        var volumes = RecordingSpace.Read([Recordings with { Path = @"\\server\share\Recordings" }, Database],
            path => path.StartsWith(@"\\", StringComparison.Ordinal) ? throw new IOException("The network path was not found.") :
                new VolumeSpace(@"C:\", 200 * Gigabyte));

        var warning = RecordingSpace.Warning(volumes);
        Assert.NotNull(warning);
        Assert.Contains(@"The free space for the recordings folder (\\server\share\Recordings) could not be read, so it is not known whether a recording fits.", warning);
    }

    [Fact]
    public void JustUnderTheLowAmountWarnsAndTheLowAmountItselfDoesNot()
    {
        Assert.NotNull(RecordingSpace.Warning([new RecordingVolume(@"C:\", RecordingSpace.LowBytes - 1, ["the recordings folder"])]));
        Assert.Null(RecordingSpace.Warning([new RecordingVolume(@"C:\", RecordingSpace.LowBytes, ["the recordings folder"])]));
    }

    [Fact]
    public void AFolderNotMadeYetIsReadFromItsNearestExistingParent()
    {
        var parent = Path.Combine(Path.GetTempPath(), "recording-space-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        try
        {
            var space = RecordingSpace.ReadVolume(Path.Combine(parent, "not", "made", "yet"));

            Assert.NotNull(space);
            Assert.True(space.Value.FreeBytes > 0);
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }
}
