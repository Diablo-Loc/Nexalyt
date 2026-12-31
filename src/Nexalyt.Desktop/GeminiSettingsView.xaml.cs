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
    private bool? _compact;
    protected override Size MeasureOverride(Size constraint)
    {
        var compact = constraint.Width < 830;
        if (_compact == compact || Account is null) { return base.MeasureOverride(constraint); }
        _compact = compact;
        Grid.SetColumnSpan(Account, compact ? 2 : 1);
        Grid.SetColumn(Privacy, compact ? 0 : 1);
        Grid.SetColumnSpan(Privacy, compact ? 2 : 1);
        Grid.SetRow(Privacy, compact ? 1 : 0);
        Account.Margin = compact ? new(0, 0, 0, 12) : new(0, 0, 8, 0);
        Privacy.Margin = compact ? new(0) : new(8, 0, 0, 0);
        return base.MeasureOverride(constraint);
    }

    private void InputChanged(object sender, RoutedEventArgs args)
    {
        if (SettingsStatus is null) { return; }
        using var input = KeyInput.SecurePassword;
        var editing = input.Length != 0;
        KeyHint.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        SaveKeyButton.Visibility = editing || !GeminiPreferences.HasKey ? Visibility.Visible : Visibility.Collapsed;
        LoadModelsButton.Visibility = !editing && GeminiPreferences.HasKey ? Visibility.Visible : Visibility.Collapsed;
        SettingsStatus.Text = editing ? "Lưu và kết nối sẽ thay khóa trên máy." : "";
        if (!GeminiPreferences.HasKey && editing) { SettingsStatus.Text = ""; }
    }

    private void UpdateStatus()
    {
        var saved = GeminiPreferences.HasKey;
        KeyStatus.Text = !saved ? "Chưa kết nối" : GeminiPreferences.ModelsVerified ? "Đã tải mô hình" : "Đã lưu khóa";
        KeyStatus.Foreground = saved ? System.Windows.Media.Brushes.Aquamarine : System.Windows.Media.Brushes.Wheat;
        KeyHint.Text = saved ? "Nhập khóa mới nếu muốn thay" : "Dán khóa API của bạn";
        var model = GeminiPreferences.Models.FirstOrDefault(m => m.Id == GeminiPreferences.Model)?.Name ?? GeminiPreferences.Model;
        ModelName.Text = saved ? $"Mô hình hiện dùng · {model}" : "Kết nối để hỏi về phiên đo của bạn.";
        LoadModelsButton.Content = GeminiPreferences.ModelsVerified ? "Tải lại mô hình" : "Kiểm tra kết nối";
        InputChanged(this, new RoutedEventArgs());
    }
    private bool SaveInput()
    {
        var key = KeyInput.Password.Trim();
        if (key.Length == 0 && GeminiPreferences.HasKey) { return true; }
        if (!GamingGemini.IsApiKey(key)) { SettingsStatus.Text = UiText.Translate("Nhập API key hợp lệ để tiếp tục."); KeyInput.Focus(); return false; }
        try
        {
            GeminiPreferences.Save(key, GeminiPreferences.Model);
            KeyInput.Clear(); return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        { SettingsStatus.Text = UiText.Translate("Không lưu được cấu hình có bảo vệ. Key không được lưu dạng văn bản; kiểm tra quyền thư mục cục bộ."); return false; }
    }
    private void SaveKey(object sender, RoutedEventArgs args) => LoadModels(sender, args);
    private async void LoadModels(object sender, RoutedEventArgs args)
    {
        if (_loading is not null || !SaveInput()) { return; }
        using var lifetime = new CancellationTokenSource(); _loading = lifetime;
        KeyInput.IsEnabled = LoadModelsButton.IsEnabled = SaveKeyButton.IsEnabled = false;
        SettingsStatus.Text = UiText.Translate("Đang kết nối Google…");
        try
        {
            using var client = new GamingGemini();
            var models = await client.ListModelsAsync(GeminiPreferences.Key, lifetime.Token);
            if (lifetime.IsCancellationRequested) { return; }
            if (!models.Any(m => m.Id == GeminiPreferences.Model)) { GeminiPreferences.Save(GeminiPreferences.Key, models[0].Id); }
            GeminiPreferences.SetModels(models);
            SettingsStatus.Text = UiText.Translate($"Đã tải {models.Count} mô hình. Bạn có thể chọn trong khung chat.");
        }
        catch (OperationCanceledException) { if (!lifetime.IsCancellationRequested) { SettingsStatus.Text = UiText.Translate("Kết nối quá thời gian. Bạn có thể thử lại."); } }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or IOException or System.Text.Json.JsonException or InvalidDataException or ArgumentException or InvalidOperationException or TimeoutException or CryptographicException or UnauthorizedAccessException)
        { if (!lifetime.IsCancellationRequested) { SettingsStatus.Text = UiText.Translate(error is InvalidDataException or ArgumentException ? error.Message : "Chưa kết nối được Google. Kiểm tra mạng rồi thử lại."); } }
        finally { _loading = null; KeyInput.IsEnabled = LoadModelsButton.IsEnabled = SaveKeyButton.IsEnabled = true; }
    }
    private void BackToGaming(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.ReturnFromSettings(); } }
}
