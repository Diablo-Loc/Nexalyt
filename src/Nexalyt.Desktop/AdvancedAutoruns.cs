using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record AutorunItem(string Name, string Source, string Command, string Publisher, string State, string Note, StartupItem? Supported = null);
internal static class AdvancedAutoruns
{
    internal static IReadOnlyList<AutorunItem> Read(CancellationToken token)
    {
        var rows = StartupManager.Read().Select(s => new AutorunItem(s.Name, s.Source, s.Command, s.Publisher, s.State, s.CanToggle ? "Bật/tắt trạng thái HKCU; giữ nguyên lệnh. Có khôi phục." : "Chỉ đọc nguồn này; quản lý trong Windows.", s.CanToggle ? s : null)).ToList();
        var watch = Stopwatch.StartNew();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(5)) { rows.Add(new("Giới hạn kiểm kê", "RunOnce", "", "—", "Một phần", "Đã đạt 5 giây; chưa đọc hết nguồn.")); return rows; }
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view); using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce");
                    if (key is null) { continue; }
                    var names = key.GetValueNames(); if (names.Length > 256) { rows.Add(new("Nguồn vượt giới hạn", hive + " · RunOnce · " + view, "", "—", "Một phần", "Chỉ đọc 256 giá trị đầu.")); }
                    foreach (var name in names.Take(256))
                    {
                        token.ThrowIfCancellationRequested(); var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                        if (value is null || value.Length > 4096) { continue; }
                        rows.Add(new(name, hive + " · RunOnce · " + view, value, StartupManager.Publisher(value), "Chạy một lần · chỉ đọc", "Windows có thể xóa mục sau khi chạy. Không dùng StartupApproved Run cho RunOnce."));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                { rows.Add(new("Nguồn chưa đọc được", hive + " · RunOnce · " + view, "", "—", "Thiếu quyền / một phần", "Không nâng quyền để kiểm kê.")); }
            }
        }
        return rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
