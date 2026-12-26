using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class GeminiSettingsView : UserControl
{
    private CancellationTokenSource? _loading;
    public GeminiSettingsView() => InitializeComponent();
    private void OnLoaded(object sender, RoutedEventArgs args)
    { UpdateStatus(); GeminiPreferences.Changed += UpdateStatus; }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    { GeminiPreferences.Changed -= UpdateStatus; _loading?.Cancel(); KeyInput.Clear(); }
    private void UpdateStatus() => KeyStatus.Text = GeminiPreferences.HasKey
        ? "● Đã lưu key trên máy này · chưa đồng nghĩa API đã xác thực" : "○ Chưa có key · chẩn đoán Local vẫn dùng bình thường";
    private bool SaveInput()
    {
        var key = KeyInput.Password.Trim();
        if (key.Length == 0) { key = GeminiPreferences.Key; }
        if (!GamingGemini.IsApiKey(key)) { SettingsStatus.Text = UiText.Translate("Nhập API key hợp lệ để tiếp tục."); KeyInput.Focus(); return false; }
        try
        {
            GeminiPreferences.Save(key, GeminiPreferences.Model);
            KeyInput.Clear(); SettingsStatus.Text = UiText.Translate("Đã lưu key được mã hóa trên máy này. Không gửi lên Git hoặc máy chủ Nexalyt."); return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        { SettingsStatus.Text = UiText.Translate("Không lưu được cấu hình có bảo vệ. Key không được lưu dạng văn bản; kiểm tra quyền thư mục cục bộ."); return false; }
    }
    private void SaveKey(object sender, RoutedEventArgs args) => LoadModels(sender, args);
    private async void LoadModels(object sender, RoutedEventArgs args)
    {
        if (_loading is not null || !SaveInput()) { return; }
        using var lifetime = new CancellationTokenSource(); _loading = lifetime;
        LoadModelsButton.IsEnabled = SaveKeyButton.IsEnabled = false; SettingsStatus.Text = UiText.Translate("Đang xác thực key và lấy các model hỗ trợ trò chuyện từ Google…");
        try
        {
            using var client = new GamingGemini();
            var models = await client.ListModelsAsync(GeminiPreferences.Key, lifetime.Token);
            if (lifetime.IsCancellationRequested) { return; }
            GeminiPreferences.SetModels(models);
            if (!models.Any(m => m.Id == GeminiPreferences.Model)) { GeminiPreferences.Save(GeminiPreferences.Key, models[0].Id); }
            SettingsStatus.Text = UiText.Translate($"Kết nối thành công · {models.Count} model được Google liệt kê cho generateContent. Chọn model tại Gaming Lab; quyền/quota sẽ được kiểm tra khi gửi.");
        }
        catch (OperationCanceledException) { if (!lifetime.IsCancellationRequested) { SettingsStatus.Text = UiText.Translate("Kết nối quá thời gian. Bạn có thể thử lại."); } }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or IOException or System.Text.Json.JsonException or InvalidDataException or ArgumentException or InvalidOperationException or TimeoutException)
        { if (!lifetime.IsCancellationRequested) { SettingsStatus.Text = UiText.Translate(error is InvalidDataException or ArgumentException ? error.Message : "Chưa kết nối được Google. Kiểm tra mạng rồi thử lại."); } }
        finally { _loading = null; LoadModelsButton.IsEnabled = SaveKeyButton.IsEnabled = true; }
    }
    private void BackToGaming(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.ReturnFromSettings(); } }
}
