using System.IO;

namespace Nexalyt.Desktop;

// Only legend visibility is persisted. Measurements and recordings never reach this file.
internal static class LiveChartPreferences
{
    private const byte DefaultMask = 0b1111;

    internal static void Attach(LivePerformanceTrend trend)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) { return; }

        var directory = Path.Combine(local, "Nexalyt.Preferences");
        var mask = Read(directory);
        trend.ShowCpu = (mask & 1) != 0;
        trend.ShowRam = (mask & 2) != 0;
        trend.ShowGpu = (mask & 4) != 0;
        trend.ShowDisk = (mask & 8) != 0;
        trend.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(trend.ShowCpu) or nameof(trend.ShowRam) or nameof(trend.ShowGpu) or nameof(trend.ShowDisk))
            {
                var selection = (byte)((trend.ShowCpu ? 1 : 0) | (trend.ShowRam ? 2 : 0) | (trend.ShowGpu ? 4 : 0) | (trend.ShowDisk ? 8 : 0));
                Write(directory, selection);
            }
        };
    }

    internal static byte Read(string directory)
    {
        try
        {
            var path = Path.Combine(directory, "live-chart-v1.dat");
            RejectRedirectedPath(path);
            using var stream = File.OpenRead(path);
            var mask = stream.ReadByte();
            if (mask is >= 0 and <= DefaultMask && stream.ReadByte() == -1) { return (byte)mask; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return DefaultMask;
    }

    internal static void Write(string directory, byte mask)
    {
        string? pending = null;
        try
        {
            RejectRedirectedPath(directory);
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "live-chart-v1.dat");
            RejectRedirectedPath(path);
            var temporaryPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                pending = temporaryPath;
                stream.WriteByte(mask);
            }
            File.Move(temporaryPath, path, overwrite: true);
            pending = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        finally
        {
            if (pending is not null)
            {
                try
                {
                    RejectRedirectedPath(pending);
                    File.Delete(pending);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal static void RejectRedirectedPath(string path)
    {
        for (string? entry = path; entry is not null; entry = Path.GetDirectoryName(entry))
        {
            try
            {
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("PreferencesPathRedirected");
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
