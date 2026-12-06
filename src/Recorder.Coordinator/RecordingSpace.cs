using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Recorder.Coordinator;

/// <summary>A folder a recording writes to, and what it holds, as said in a warning.</summary>
public sealed record RecordingFolder(string Path, string Holds);

/// <summary>
/// The free space on one volume that a recording writes to, or null when it
/// could not be read, with what the recording keeps there.
/// </summary>
public sealed record RecordingVolume(string Volume, long? FreeBytes, IReadOnlyList<string> Holds);

/// <summary>Where a folder's volume starts and how much of it the user may still write.</summary>
public readonly record struct VolumeSpace(string Volume, long FreeBytes);

/// <summary>
/// The free-space check made before a recording starts (owner, 2026-12-05:
/// "Add a free space check before recording starts and warn when it is
/// low"). A recording writes its video, frames, screenshots, sound and
/// database rows as it goes, and has no length limit, so the space it needs
/// cannot be known in advance; the check warns below a fixed amount and
/// leaves the choice to record to the user.
/// </summary>
public static class RecordingSpace
{
    /// <summary>
    /// 20 GB, in gigabytes as Windows shows them. A ten-minute Android
    /// recording with the phone's video, frames and sound used 6.65 GB
    /// (2026-12-05), so this is about half an hour of such a recording.
    /// </summary>
    public const long LowBytes = 20L * 1024 * 1024 * 1024;

    /// <summary>
    /// Reads each folder's volume once. Folders on the same volume share its
    /// space, so they are listed together; a folder whose volume cannot be
    /// read is listed on its own.
    /// </summary>
    public static IReadOnlyList<RecordingVolume> Read(
        IEnumerable<RecordingFolder> folders,
        Func<string, VolumeSpace?>? reader = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        reader ??= ReadVolume;
        var volumes = new List<RecordingVolume>();
        foreach (var folder in folders)
        {
            var space = Safe(reader, folder.Path);
            var key = space?.Volume ?? folder.Path;
            var index = volumes.FindIndex(volume =>
                (volume.FreeBytes is null) == (space is null) &&
                string.Equals(volume.Volume, key, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                volumes.Add(new RecordingVolume(key, space?.FreeBytes, [folder.Holds]));
            }
            else if (!volumes[index].Holds.Contains(folder.Holds))
            {
                volumes[index] = volumes[index] with { Holds = [.. volumes[index].Holds, folder.Holds] };
            }
        }

        return volumes;
    }

    /// <summary>The warning to show before recording, or null when every volume has at least <see cref="LowBytes"/> free.</summary>
    public static string? Warning(IReadOnlyList<RecordingVolume> volumes, long lowBytes = LowBytes)
    {
        ArgumentNullException.ThrowIfNull(volumes);
        var lines = new List<string>();
        foreach (var volume in volumes)
        {
            var holds = Join(volume.Holds);
            if (volume.FreeBytes is not { } free)
            {
                lines.Add($"The free space for {holds} ({volume.Volume}) could not be read, so it is not known whether a recording fits.");
            }
            else if (free < lowBytes)
            {
                lines.Add($"{volume.Volume} has {Gigabytes(free)} free, less than {Gigabytes(lowBytes)}. It holds {holds}.");
            }
        }

        if (lines.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.AppendLine(line);
        }

        text.AppendLine();
        text.Append("A recording writes as it goes and has no length limit. When a drive fills, its frames, screenshots " +
            "and sound stop being saved, and a live investigation of a phone stops. Free some space, or choose a " +
            "recordings folder on another drive, before recording.");
        return text.ToString();
    }

    /// <summary>Gigabytes as Windows shows them, of 1,073,741,824 bytes, to one place.</summary>
    public static string Gigabytes(long bytes) =>
        (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    private static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        1 => items[0],
        2 => $"{items[0]} and {items[1]}",
        _ => string.Join(", ", items.Take(items.Count - 1)) + ", and " + items[^1]
    };

    private static VolumeSpace? Safe(Func<string, VolumeSpace?> reader, string path)
    {
        try
        {
            return reader(path);
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or
            UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    /// The volume of the folder, or of its nearest existing parent when it
    /// is not made yet, and the space this user may still write there. The
    /// volume is found from the folder itself, so a drive mounted in a
    /// folder and a network share are read as what they are.
    /// </summary>
    public static VolumeSpace? ReadVolume(string path)
    {
        var existing = Path.GetFullPath(path);
        while (!Directory.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (parent is null)
            {
                return null;
            }

            existing = parent;
        }

        if (!OperatingSystem.IsWindows())
        {
            var drive = new DriveInfo(existing);
            return new VolumeSpace(drive.RootDirectory.FullName, drive.AvailableFreeSpace);
        }

        var name = new char[1024];
        if (!GetVolumePathNameW(existing, name, name.Length) ||
            !GetDiskFreeSpaceExW(existing, out var available, out _, out _))
        {
            return null;
        }

        return new VolumeSpace(new string(name, 0, Array.IndexOf(name, '\0') is var end and >= 0 ? end : name.Length), (long)Math.Min(available, long.MaxValue));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathNameW(string fileName, [Out] char[] volumePathName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directoryName, out ulong freeBytesAvailable,
        out ulong totalNumberOfBytes, out ulong totalNumberOfFreeBytes);
}
