using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nexalyt.Desktop;

// A review can only narrow the immutable, already inspected targets.
internal sealed class CleanupFileChoice(int plan, int target, CleanupKind kind, CleanerTarget file) : INotifyPropertyChanged
{
    internal int Plan { get; } = plan;
    internal int Target { get; } = target;
    internal CleanupKind Kind { get; } = kind;
    internal CleanerTarget File { get; } = file;
    public string Name => File.Facts.Directory ? File.Name + "\\" : File.Name;
    public string Size => File.Facts.Directory ? CleanupText.T("Thư mục") : MaintenanceInspection.Size(File.Facts.Length);
    private bool _selected = true;
    public bool Selected { get => _selected; set { if (_selected == value) { return; } _selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class CleanupReviewDraft
{
    private readonly CleanupPreview _preview;
    private bool _approved;
    internal bool IncludesFolders { get; }
    internal CleanupReviewDraft(CleanupPreview preview)
    {
        _preview = preview;
        IncludesFolders = preview.Files.Any(plan => plan.Targets.Any(target => target.Facts.Directory));
        Rows = preview.Files.SelectMany((plan, index) => plan.Targets.Select((file, target) => new CleanupFileChoice(index, target, preview.FileGroups[plan.Id], file))).ToArray();
    }
    internal IReadOnlyList<CleanupFileChoice> Rows { get; }
    internal int Selected => Rows.Count(row => row.Selected);
    internal bool CanApprove => Selected > 0 || _preview.Recycle is not null || _preview.SystemTasks.Count > 0;
    internal CleanupPreview Approve()
    {
        var now = DateTimeOffset.UtcNow;
        if (_approved || !CanApprove || !_preview.HasCurrentAuthority(now)) { throw new System.IO.IOException("CleanupReviewExpiredOrEmpty"); }
        _approved = true;
        var files = new List<CleanerPlan>(); var groups = new Dictionary<Guid, CleanupKind>(); var withheld = new List<CleanupWithheld>();
        var byPlan = Rows.ToLookup(row => row.Plan);
        for (var index = 0; index < _preview.Files.Count; index++)
        {
            var source = _preview.Files[index]; var choices = byPlan[index].ToArray();
            var kept = choices.Where(row => row.Selected).Select(row => row.Target).ToHashSet();
            var kind = _preview.FileGroups[source.Id];
            if (choices.Length > 0 && kept.Count == 0) { withheld.Add(new(kind, choices.Select(row => row.Name).ToArray(), source.Skipped.Count)); continue; }
            var plan = kept.Count == source.Targets.Count ? source : source.KeepTargets(kept);
            files.Add(plan); groups.Add(plan.Id, kind);
        }
        return _preview with { Files = files.AsReadOnly(), FileGroups = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, CleanupKind>(groups), Withheld = withheld.AsReadOnly() };
    }
}

internal static class CleanupText
{
    internal static string T(string text) => UiText.Translate(text);
    internal static string F(string text, params object[] values) => string.Format(CultureInfo.CurrentCulture, T(text), values);
    internal static string Source(string group, bool display) => BrowserCleanupSources.IsGroup(group) ? BrowserCleanupSources.Label(group, display) : display ? T(group) : group;
    internal static string Preview(CleanupPreview preview, bool display)
    {
        string Text(string text) => display ? T(text) : text;
        string Format(string text, params object[] args) => string.Format(CultureInfo.CurrentCulture, Text(text), args);
        var lines = new List<string> { Text(preview.Files.Any(plan => plan.Targets.Count > 0) ? "Xóa vĩnh viễn các mục đã chọn; không có Undo." : "Không có tệp được yêu cầu xóa trong bản xem trước này."), Text("Tệp thay đổi, đang dùng hoặc thiếu quyền sẽ được giữ lại. Chỉ xóa thư mục con Temp đã chọn khi rỗng.") };
        if (preview.Locations.Count > 0)
        { lines.Add(Text("Vị trí đã xem trước:") + "\n" + string.Join('\n', preview.Locations.Select(source => Source(source.Key, display) + " · " + source.Value))); }
        var compact = preview.Files.Count > 25 && preview.Files.Any(plan => plan.Targets.Count > 0);
        if (compact)
        {
            foreach (var group in preview.Files.GroupBy(p => preview.FileGroups[p.Id]))
            {
                var targets = group.SelectMany(p => p.Targets).ToArray();
                foreach (var warning in group.Where(p => p.ManualTemp && p.Targets.Count > 0).Select(p => p.ManualWarning.Trim()).Distinct()) { lines.Add(Text(warning)); }
                foreach (var source in targets.GroupBy(t => t.Group))
                {
                    lines.Add(Source(source.Key, display) + " · " + Format("{0} mục đã chọn · {1} nội dung", source.Count(), MaintenanceInspection.Size(source.Sum(t => t.Facts.Length))));
                }
                lines.Add(Format("{0} mục được giữ lại/bỏ qua.", group.Sum(p => p.Skipped.Count)));
            }
        }
        else
        {
            foreach (var plan in preview.Files)
            {
                if (plan.ManualTemp && plan.Targets.Count > 0) { lines.Add(Text(plan.ManualWarning.Trim())); }
                lines.Add(Format("{0} mục đã chọn · {1} nội dung", plan.Targets.Count, MaintenanceInspection.Size(plan.Targets.Sum(target => target.Facts.Length))));
                foreach (var target in plan.Targets) { lines.Add("• " + Source(target.Group, display) + " · " + target.Name + " · " + (target.Facts.Directory ? Text("Thư mục") : MaintenanceInspection.Size(target.Facts.Length))); }
                lines.Add(Format("{0} mục được giữ lại/bỏ qua.", plan.Skipped.Count));
                if (plan.Skipped.Count > 0) { lines.Add(Text("Giữ lại/bỏ qua (nhật ký gốc):") + "\n" + string.Join('\n', plan.Skipped)); }
            }
        }
        var withheld = preview.Withheld.Sum(batch => batch.Names.Count);
        if (withheld > 0) { lines.Add(Format("Bạn đã giữ lại {0} mục.", withheld)); }
        if (preview.Recycle is { } bin) { lines.Add(Format("Thùng rác trên {0}: toàn bộ {1} mục hiện có. Windows sẽ xác nhận riêng; không có Undo.", bin.Drive, bin.Items)); }
        foreach (var task in preview.SystemTasks)
        {
            lines.Add(Text(task switch
            {
                WindowsRepairTask.CleanComponents => "Windows Update · thành phần cũ: DISM StartComponentCleanup; không ResetBase.",
                WindowsRepairTask.CleanDelivery => "Cache phân phối cập nhật: chỉ cache không ghim.",
                _ => throw new System.IO.IOException("CleanupTaskScopeRejected")
            }));
        }
        if (preview.SystemTasks.Count > 0) { lines.Add(Text("Tác vụ hệ thống kiểm tra lại điều kiện qua helper UAC; không tự khởi động lại, không có Undo và chưa xác minh dung lượng thu hồi.")); }
        return string.Join("\n\n", lines);
    }
}

public partial class MaintenanceView
{
    private CleanupReviewDraft? _fileDraft;
    private TaskCompletionSource<CleanupPreview?>? _fileReviewCompletion;
    private int _filePage;
    private int _fileRows = 1;
    private Task<CleanupPreview?> ReviewCleanupFiles(CleanupPreview preview)
    {
        if (_fileReviewCompletion is not null) { return Task.FromResult<CleanupPreview?>(null); }
        _fileDraft = new(preview); _filePage = 0; FileReviewSearch.Text = "";
        foreach (var row in _fileDraft.Rows) { row.PropertyChanged += FileChoiceChanged; }
        _fileReviewCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkSurface.IsEnabled = false; FileReviewOverlay.Visibility = Visibility.Visible;
        FileReviewOverlay.UpdateLayout(); RefreshFileReview(); FileReviewOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        return _fileReviewCompletion.Task;
    }
    private void FileChoiceChanged(object? sender, PropertyChangedEventArgs args) => RefreshFileReview();
    private void FileReviewChanged(object sender, EventArgs args) { if (_fileReviewCompletion is not null) { _filePage = 0; RefreshFileReview(); } }
    private void FileReviewResized(object sender, SizeChangedEventArgs args) { if (_fileReviewCompletion is not null) { RefreshFileReview(); } }
    private void RefreshFileReview()
    {
        if (_fileDraft is null || FileReviewList.ActualHeight <= 0) { return; }
        _fileRows = Math.Clamp((int)(FileReviewList.ActualHeight / 52), 1, 100);
        var query = FileReviewSearch.Text.Trim();
        var rows = _fileDraft.Rows.Where(row => row.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        _filePage = ClampPage(_filePage, rows.Length, _fileRows);
        var visible = rows.Skip(_filePage * _fileRows).Take(_fileRows).ToArray();
        if (!FileReviewList.Items.Cast<CleanupFileChoice>().SequenceEqual(visible)) { FileReviewList.ItemsSource = visible; }
        if (FileReviewList.SelectedItem is not CleanupFileChoice current || !visible.Contains(current)) { FileReviewList.SelectedItem = visible.FirstOrDefault(); }
        FileReviewDetailButton.IsEnabled = visible.Length > 0;
        SetPager(FileReviewPosition, FileReviewBack, FileReviewNext, _filePage, rows.Length, _fileRows);
        FileReviewSummary.Text = CleanupText.F(_fileDraft.IncludesFolders ? "Chọn {0} / {1} mục để xóa" : "Chọn {0} / {1} tệp để xóa", _fileDraft.Selected, _fileDraft.Rows.Count);
        FileReviewProceed.IsEnabled = _fileDraft.CanApprove;
        UiText.Schedule(this);
    }
    private void FileReviewPageTurn(object sender, RoutedEventArgs args) { _filePage += int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); RefreshFileReview(); }
    private async void FileReviewDetails(object sender, RoutedEventArgs args)
    {
        if (FileReviewList.SelectedItem is not CleanupFileChoice row) { return; }
        FileReviewOverlay.IsEnabled = false;
        try { await ReadInFrame("Chi tiết mục đã chọn", row.Name + "\n\n" + row.File.Group + "\n" + row.Size, displayText: () => row.Name + "\n\n" + CleanupText.Source(row.File.Group, true) + "\n" + row.Size); }
        finally
        {
            FileReviewOverlay.IsEnabled = true; WorkSurface.IsEnabled = _fileReviewCompletion is null;
            if (_fileReviewCompletion is not null) { FileReviewOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        }
    }
    private void CloseFileReview(object sender, RoutedEventArgs args) => FinishFileReview(null);
    private void AcceptFileReview(object sender, RoutedEventArgs args)
    {
        if (_fileDraft is null || !_fileDraft.CanApprove) { return; }
        try { FinishFileReview(_fileDraft.Approve()); }
        catch (System.IO.IOException) { FinishFileReview(null); _model.CleanupReviewExpired(); }
    }
    private void FinishFileReview(CleanupPreview? preview)
    {
        if (_fileReviewCompletion is not { } completion) { return; }
        _fileReviewCompletion = null;
        if (_fileDraft is not null) { foreach (var row in _fileDraft.Rows) { row.PropertyChanged -= FileChoiceChanged; } }
        _fileDraft = null; FileReviewList.ItemsSource = null; FileReviewOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true;
        completion.TrySetResult(preview);
    }
}
