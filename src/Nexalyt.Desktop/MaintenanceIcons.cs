using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Nexalyt.Desktop;

public partial class MaintenanceView
{
    // Only visible cards ask for decoration. Two readers, at most twelve pending requests,
    // ninety-six frozen thumbnails (including failures); no timer or background inventory scan.
    private readonly Dictionary<ApplicationIconSource, Task<BitmapSource?>> _appIconCache = new();
    private static readonly SemaphoreSlim AppIconReaders = new(2);
    private int _appIconGeneration;
    private int _appIconPending;
    private void RetireAppIcons()
    {
        _appIconGeneration++;
        foreach (var key in _appIconCache.Where(pair => !pair.Value.IsCompleted || pair.Value.IsCanceled).Select(pair => pair.Key).ToArray()) { _appIconCache.Remove(key); }
    }
    private async void AppIconLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Image image || !IsLoaded || !AppsWorkspace.IsVisible) { return; }
        var item = image.DataContext; var source = ApplicationIcons.Source(item);
        if (source is null) { return; }
        var generation = _appIconGeneration;
        if (!_appIconCache.TryGetValue(source, out var read))
        {
            if (_appIconPending >= 12) { return; }
            while (_appIconCache.Count >= 96)
            {
                var completed = _appIconCache.FirstOrDefault(pair => pair.Value.IsCompleted);
                if (completed.Key is null) { return; } _appIconCache.Remove(completed.Key);
            }
            read = ReadAppIconAsync(source, generation); _appIconCache.Add(source, read);
        }
        var icon = await AwaitOptionalAppIconAsync(read);
        if (icon is null || generation != _appIconGeneration || !image.IsLoaded || !ReferenceEquals(item, image.DataContext)) { return; }
        image.Source = icon;
        if (image.Parent is Grid tile)
        {
            foreach (var fallback in tile.Children.OfType<System.Windows.Shapes.Path>()) { fallback.Visibility = Visibility.Collapsed; }
            if (tile.Parent is Border border) { border.Background = System.Windows.Media.Brushes.Transparent; }
        }
    }
    // A cached read can already be faulted when a virtualized row attaches.
    // Handle optional decode failures at the final await before the async-void WPF event.
    internal static async Task<BitmapSource?> AwaitOptionalAppIconAsync(Task<BitmapSource?> read)
    {
        try { return await read; }
        catch (Exception error) when (error is System.IO.InvalidDataException or OperationCanceledException) { return null; }
    }

    internal async Task<BitmapSource?> ReadAppIconAsync(ApplicationIconSource source, int generation,
        Func<ApplicationIconSource, CancellationToken, BitmapSource?>? reader = null)
    {
        _appIconPending++;
        try
        {
            await AppIconReaders.WaitAsync();
            try { return generation != _appIconGeneration ? null : await Task.Run(() => ApplicationIcons.Optional(() => (reader ?? ApplicationIcons.Read)(source, CancellationToken.None))); }
            finally { AppIconReaders.Release(); }
        }
        catch (OperationCanceledException) { return null; }
        finally { _appIconPending--; }
    }
}
