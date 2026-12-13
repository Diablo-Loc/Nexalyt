using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nexalyt.Desktop;

internal static class StartupUpdate
{
    internal static string? Notice { get; private set; }
    private static string Local(string vi, string en) => AppPreferences.Current.Language == "en" ? en : vi;

    internal static bool TrustedRedirect(Uri target) =>
        target.IsAbsoluteUri && target.Scheme == Uri.UriSchemeHttps && target.IsDefaultPort &&
        target.UserInfo.Length == 0 && target.Fragment.Length == 0 &&
        target.IdnHost == "release-assets.githubusercontent.com" &&
        target.AbsolutePath.StartsWith("/github-production-release-asset/", StringComparison.Ordinal);

    private static async Task<HttpResponseMessage> OpenAsync(HttpClient client, Uri asset, CancellationToken token)
    {
        var response = await client.GetAsync(asset, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect)
        {
            var target = response.Headers.Location;
            response.Dispose();
            if (target is null || !TrustedRedirect(target)) { throw new InvalidDataException(); }
            response = await client.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        }
        if (response.StatusCode == HttpStatusCode.OK) { return response; }
        response.Dispose();
        throw new InvalidDataException();
    }

    internal static async Task CopyVerifiedAsync(Stream source, Stream destination, long length, string sha,
        IProgress<int> progress, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        var previous = -1;
        for (;;)
        {
            var count = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (count == 0) { break; }
            total += count;
            if (total > length) { throw new InvalidDataException(); }
            hash.AppendData(buffer, 0, count);
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            var percent = (int)(100 * total / length);
            if (previous != percent) { progress.Report(percent); previous = percent; }
        }
        if (total != length || Convert.ToHexString(hash.GetHashAndReset()) != sha) { throw new InvalidDataException(); }
    }

    internal static async Task<UpdateTicket> FetchAsync(HttpClient client, string version, string path,
        Action<string> onCreated, IProgress<int> progress, CancellationToken token)
    {
        if (ReleaseDistribution.ParseVersion(version) is not { Rc: null } stable || stable.Core.ToString() != version ||
            !ReleaseDistribution.IsNewer(version, ReleaseDistribution.CurrentVersion)) { throw new InvalidDataException(); }
        var root = new Uri(ReleaseDistribution.Contact.Releases!.AbsoluteUri + "/download/v" + version + "/");
        using var metadata = await OpenAsync(client, new Uri(root, "Nexalyt.update"), token).ConfigureAwait(false);
        await metadata.Content.LoadIntoBufferAsync(1024, token).ConfigureAwait(false);
        var ticket = UpdateTicket.Verify(Encoding.ASCII.GetString(await metadata.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false)));
        if (ticket.VersionText != version) { throw new InvalidDataException(); }
        using var response = await OpenAsync(client, new Uri(root, "Nexalyt-" + version + "-win-x64-setup.exe"), token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long size && size != ticket.Length) { throw new InvalidDataException(); }
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        onCreated(path);
        await CopyVerifiedAsync(input, file, ticket.Length, ticket.Digest, progress, token).ConfigureAwait(false);
        file.Flush(true);
        return ticket;
    }

    internal static bool WaitForHandoff(WaitHandle ready, CancellationToken token) =>
        WaitHandle.WaitAny([token.WaitHandle, ready], TimeSpan.FromSeconds(10)) == 1;

    internal static bool CanAttempt(string version, string receipt, DateTimeOffset? last, DateTimeOffset now) =>
        receipt != version + "|10" && receipt != version + "|12" && ReleaseDistribution.ShouldCheckAutomatically(
            new ProductPreferences { LastUpdateAttemptUtc = last }, now);

    internal static async Task<bool> TryStartAsync()
    {
        if (!AppPreferences.Current.CheckUpdatesAutomatically || !ReleaseDistribution.Contact.HasRepository) { return false; }
        string? stage = null;
        Window? window = null;
        using var cancel = new CancellationTokenSource();
        try
        {
            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Updates");
            var result = Path.Combine(cache, "result.txt");
            LiveChartPreferences.RejectRedirectedPath(result);
            var receipt = new FileInfo(result) is { Exists: true, Length: < 64 } ? File.ReadAllText(result) : "";
            if (receipt.Split('|') is [var attempted, var code] && ReleaseDistribution.ParseVersion(attempted) is { Rc: null } &&
                ReleaseDistribution.IsNewer(attempted, ReleaseDistribution.CurrentVersion))
            {
                Notice = code switch
                {
                    "10" => Local("Đã khôi phục bản trước", "Previous version restored"),
                    "11" => Local("Đã hoãn cập nhật", "Update deferred"),
                    "12" => Local("Cần kiểm tra lại bản cài trước khi cập nhật", "Check the installation before updating"),
                    _ => null
                };
            }
            using var lookup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var release = await ReleaseDistribution.CheckAsync(ReleaseDistribution.Contact, lookup.Token).WaitAsync(lookup.Token);
            if (release is not { SignedAssetListed: true } || !ReleaseDistribution.IsNewer(release.Version, ReleaseDistribution.CurrentVersion))
            { return false; }
            var attempt = Path.Combine(cache, "attempt-" + release.Version + ".txt");
            LiveChartPreferences.RejectRedirectedPath(attempt);
            var last = File.Exists(attempt) ? new DateTimeOffset(File.GetLastWriteTimeUtc(attempt)) : (DateTimeOffset?)null;
            if (!CanAttempt(release.Version, receipt, last, DateTimeOffset.UtcNow)) { return false; }
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            if (new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)) { return false; }
            var exe = Environment.ProcessPath!;
            WindowsRepair.AssertInstalled(exe);
            var fileVersion = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? throw new InvalidDataException();
            var directory = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exe))!, "updates", fileVersion);
            var host = Path.Combine(directory, "Nexalyt.Update.exe");
            LiveChartPreferences.RejectRedirectedPath(host);
            WindowsRepair.ProtectedPath(Path.GetDirectoryName(directory)!, true);
            WindowsRepair.ProtectedPath(directory, true);
            WindowsRepair.ProtectedPath(host, false);
            WindowsRepair.ProtectedPath(Path.Combine(directory, "restore.exe"), false);
            // Cool down attempts, including a declined UAC or a failed launch, before handing off.
            var id = Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(cache);
            var pending = Path.Combine(cache, id + ".pending");
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { output.WriteByte(1); }
            File.Move(pending, attempt, true);
            var path = Path.Combine(cache, id + ".bin");
            var english = AppPreferences.Current.Language == "en";
            var title = new TextBlock { FontSize = 18, Foreground = Brushes.White, Text = (english ? "Updating Nexalyt " : "Cập nhật Nexalyt ") + release.Version };
            var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 18), IsIndeterminate = true, Foreground = Brushes.Turquoise };
            var skip = new Button { Content = english ? "Skip for now" : "Để sau", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 5, 14, 5) };
            var panel = new StackPanel { Margin = new Thickness(24) };
            panel.Children.Add(title); panel.Children.Add(bar); panel.Children.Add(skip);
            window = new Window { Title = "Nexalyt", Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = panel, Background = new SolidColorBrush(Color.FromRgb(14, 29, 47)) };
            window.Closed += (_, _) => cancel.Cancel();
            skip.Click += (_, _) => window.Close();
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Show();
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            using var client = new HttpClient(handler);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Nexalyt/" + ReleaseDistribution.CurrentVersion);
            cancel.CancelAfter(TimeSpan.FromMinutes(5));
            var progress = new Progress<int>(value => { bar.IsIndeterminate = false; bar.Value = value; });
            var ticket = await FetchAsync(client, release.Version, path, created => stage = created, progress, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(host) { UseShellExecute = false, WorkingDirectory = directory };
            start.ArgumentList.Add("handoff");
            start.ArgumentList.Add(id);
            start.ArgumentList.Add(ticket.Encoded);
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var ready = new EventWaitHandle(false, EventResetMode.AutoReset, "Nexalyt.Ready." + id);
            using var go = new EventWaitHandle(false, EventResetMode.AutoReset, "Nexalyt.Go." + id);
            using var child = Process.Start(start) ?? throw new IOException();
            if (!await Task.Run(() => WaitForHandoff(ready, cancel.Token), cancel.Token)) { return false; }
            cancel.Token.ThrowIfCancellationRequested();
            go.Set();
            stage = null;
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (window is not null && error is not OperationCanceledException)
            { Notice = Local("Không thể xác minh cập nhật", "Could not verify update"); }
            Debug.WriteLine("Update deferred: " + error.GetType().Name);
            return false;
        }
        finally
        {
            if (window is not null)
            {
                if (window.IsVisible) { window.Close(); }
                Application.Current.MainWindow = null;
                Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
            }
            if (stage is not null)
            {
                try { LiveChartPreferences.RejectRedirectedPath(stage); File.Delete(stage); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
            }
        }
    }
}
