using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Nexalyt.Desktop;

public partial class WindowsRefreshView : UserControl
{
    internal WindowsRefreshViewModel Model { get; }
    internal bool IsBusy => Model.IsBusy;
    private readonly DispatcherTimer _clock;
    private readonly MaintenanceTextPages _reader = new();
    private bool _historyRead;
    private Window? _hostWindow;
    private int _stepPage;
    private readonly bool _loadHistory;
    internal WindowsRefreshView(Func<string?> admissionBlocker, Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? runner = null, bool loadHistory = false)
    {
        InitializeComponent();
        _loadHistory = loadHistory;
        Model = new(admissionBlocker, runner ?? WindowsRefresh.RunAsync); DataContext = Model;
        _clock = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Model.UpdateElapsed(), Dispatcher);
        _clock.Stop();
        PreviousPage.SetCurrentValue(AutomationProperties.NameProperty, "Trang chi tiết trước");
        NextPage.SetCurrentValue(AutomationProperties.NameProperty, "Trang chi tiết tiếp");
    }
    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        Model.PropertyChanged -= ModelChanged; Model.PropertyChanged += ModelChanged;
        UiText.Instance.PropertyChanged -= LanguageChanged; UiText.Instance.PropertyChanged += LanguageChanged;
        AppPreferences.Changed -= PreferencesChanged; AppPreferences.Changed += PreferencesChanged;
        if (_hostWindow is not null) { _hostWindow.StateChanged -= HostStateChanged; }
        _hostWindow = Window.GetWindow(this);
        if (_hostWindow is not null) { _hostWindow.StateChanged += HostStateChanged; }
        Model.RefreshLanguage();
        RefreshLayout(); UpdateMotion();
        // Offscreen controls and supplied-runner fixtures never inspect account history.
        if (_historyRead || !_loadHistory || Window.GetWindow(this) is null) { return; }
        _historyRead = true;
        var generation = Model.Generation;
        try { Model.AcceptLatest(await Task.Run(() => WindowsRefresh.ReadLatest()), generation); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        { Model.LatestUnavailable(generation); }
    }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        Model.PropertyChanged -= ModelChanged;
        UiText.Instance.PropertyChanged -= LanguageChanged; AppPreferences.Changed -= PreferencesChanged;
        if (_hostWindow is not null) { _hostWindow.StateChanged -= HostStateChanged; _hostWindow = null; }
        StopMotion(); _clock.Stop();
    }
    private async void Run(object sender, RoutedEventArgs args)
    { await Model.RunAsync(); }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(WindowsRefreshViewModel.IsBusy)) { UpdateMotion(); }
        if (args.PropertyName == nameof(WindowsRefreshViewModel.Headline))
        {
            var active = Model.Steps.LastOrDefault(row => row.State == "Running");
            if (active is not null) { _stepPage = active.Index / 2; }
            RefreshStepPage();
        }
        if (args.PropertyName == nameof(WindowsRefreshViewModel.HasDetails) && DetailsOverlay.Visibility == Visibility.Visible)
        { _reader.SetText(Model.Details); RefreshDetails(); }
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(UiText.Language)) { return; }
        Model.RefreshLanguage();
        AutomationProperties.SetName(PreviousPage, WindowsRefreshViewModel.Text("Trang chi tiết trước", "Previous details page"));
        AutomationProperties.SetName(NextPage, WindowsRefreshViewModel.Text("Trang chi tiết tiếp", "Next details page"));
        if (DetailsOverlay.Visibility == Visibility.Visible) { _reader.SetText(Model.Details); RefreshDetails(); }
    }
    private void PreferencesChanged() => UpdateMotion();
    private void HostStateChanged(object? sender, EventArgs args) => UpdateMotion();
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) => UpdateMotion();
    private void UpdateMotion()
    {
        if (_clock is null) { return; }
        StopMotion();
        if (!IsVisible || _hostWindow?.WindowState == WindowState.Minimized || !Model.IsBusy) { _clock.Stop(); return; }
        _clock.Start(); ScanArt.Visibility = Visibility.Visible;
        if (!SystemParameters.ClientAreaAnimation || AppPreferences.Current.Performance == "economy")
        { SweepPosition.Y = SweepLinePosition.Y = 34; return; }
        var animation = new DoubleAnimation(0, 62, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        SweepPosition.BeginAnimation(TranslateTransform.YProperty, animation);
        SweepLinePosition.BeginAnimation(TranslateTransform.YProperty, animation);
    }
    private void StopMotion()
    {
        SweepPosition.BeginAnimation(TranslateTransform.YProperty, null);
        SweepLinePosition.BeginAnimation(TranslateTransform.YProperty, null);
        ScanArt.Visibility = Visibility.Collapsed;
    }
    private void FrameChanged(object sender, SizeChangedEventArgs args) => RefreshLayout();
    private void RefreshLayout()
    {
        if (Station is null || Model is null) { return; }
        var compact = ActualHeight < 365;
        var tight = ActualHeight < 300;
        Model.Compact = tight;
        Resources["RefreshStepMargin"] = new Thickness(0, 0, 0, compact ? 6 : 16);
        Resources["RefreshStepTitleSize"] = tight ? 12d : 14d; Resources["RefreshStepDetailSize"] = tight ? 11d : 12d;
        SymbolArt.Height = tight ? 20 : compact ? 72 : 112; SymbolArt.Margin = new(0, 0, 0, tight ? 2 : compact ? 7 : 16);
        TitleText.FontSize = tight ? 18 : compact || ActualWidth < 650 ? 22 : 28; TitleText.Margin = new(0, 0, 0, tight ? 5 : 10);
        HeadlineText.FontSize = tight ? 16 : compact ? 18 : 23;
        ScopeText.FontSize = tight ? 12 : 13; ScopeText.LineHeight = tight ? 18 : 20;
        ScopeText.Margin = new(0, 0, 0, tight ? 7 : compact ? 10 : 22);
        CaptionText.FontSize = tight ? 11 : 12; CaptionText.LineHeight = tight ? 16 : 18; CaptionText.Margin = new(0, tight ? 6 : 10, 0, 0);
        HeadlineText.Margin = new(0, tight ? 6 : compact ? 10 : 20, 0, tight ? 8 : compact ? 10 : 18);
        Station.Padding = new(ActualWidth < 650 ? 12 : 24, tight ? 6 : compact ? 8 : 12, ActualWidth < 650 ? 12 : 24, tight ? 6 : compact ? 8 : 12);
        ActivityPanel.Margin = new(ActualWidth < 650 ? 12 : 28, tight ? 8 : compact ? 10 : 18, 12, tight ? 6 : compact ? 8 : 16);
        DetailsButton.MinHeight = compact ? 28 : 34; DetailsButton.Padding = new(12, compact ? 4 : 8, 12, compact ? 4 : 8);
        RefreshStepPage();
        RefreshDetails();
    }
    private void TurnStepPage(object sender, RoutedEventArgs args)
    {
        _stepPage = (sender as FrameworkElement)?.Tag as string == "-1" ? 0 : 1; RefreshStepPage();
    }
    private void RefreshStepPage()
    {
        if (StepList is null || Model is null) { return; }
        var paged = ActualHeight < 330;
        StepPager.Visibility = paged ? Visibility.Visible : Visibility.Collapsed;
        StepList.ItemsSource = paged ? Model.Steps.Skip(_stepPage * 2).Take(2).ToArray() : Model.Steps;
        StepPageLabel.Text = (_stepPage + 1).ToString(System.Globalization.CultureInfo.CurrentCulture) + "/2";
        PreviousSteps.IsEnabled = _stepPage > 0; NextSteps.IsEnabled = _stepPage < 1;
        AutomationProperties.SetName(PreviousSteps, WindowsRefreshViewModel.Text("Hai bước trước", "Previous two steps"));
        AutomationProperties.SetName(NextSteps, WindowsRefreshViewModel.Text("Hai bước tiếp", "Next two steps"));
    }
    private void OpenDetails(object sender, RoutedEventArgs args)
    {
        _reader.SetText(Model.Details); Workspace.IsEnabled = false;
        DetailsOverlay.Visibility = Visibility.Visible; RefreshDetails(); CloseDetailsButton.Focus();
    }
    private void CloseDetails(object sender, RoutedEventArgs args)
    { DetailsOverlay.Visibility = Visibility.Collapsed; Workspace.IsEnabled = true; DetailsButton.Focus(); }
    private void DetailsSizeChanged(object sender, SizeChangedEventArgs args) => RefreshDetails();
    private void TurnPage(object sender, RoutedEventArgs args)
    { _reader.Move((sender as FrameworkElement)?.Tag as string == "-1" ? -1 : 1); RefreshDetails(false); }
    private void RefreshDetails(bool resize = true)
    {
        if (DetailText is null || DetailsOverlay.Visibility != Visibility.Visible) { return; }
        if (resize) { _reader.Resize(DetailText.ActualWidth, DetailText.ActualHeight, VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        DetailText.Text = _reader.Text; PreviousPage.IsEnabled = _reader.HasPrevious; NextPage.IsEnabled = _reader.HasNext;
        PageLabel.Text = WindowsRefreshViewModel.Text("Trang ", "Page ") + (_reader.Index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
    }
    private void FrameKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape && DetailsOverlay.Visibility == Visibility.Visible)
        { CloseDetails(sender, args); args.Handled = true; }
    }
}
