using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Automation;
namespace Nexalyt.Desktop;

// Display-only localization. Native output, identifiers, user input, archives and chat payloads are not rewritten.
internal sealed class UiText : INotifyPropertyChanged
{
    internal static UiText Instance { get; } = new();
    private static readonly Dictionary<string, string> English = Load();
    private static readonly Dictionary<string, string> Vietnamese = English.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First().Key, StringComparer.OrdinalIgnoreCase);
    private static readonly (Regex Pattern, string Value)[] Templates = English.Where(p => p.Key.Contains("{0}", StringComparison.Ordinal))
        .Select(p => (new Regex("^" + string.Concat(Regex.Split(p.Key, @"(\{\d+\})").Select(part =>
            Regex.IsMatch(part, @"^\{\d+\}$") ? "(?<v" + part[1..^1] + ">.+?)" : Regex.Escape(part))) + "$",
            RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(30)), p.Value)).ToArray();
    private static readonly (Regex Pattern, string Value)[] HistoryTemplates = English.Where(p => p.Key.Contains("{0}", StringComparison.Ordinal) &&
        (p.Value.StartsWith("System recording ·", StringComparison.Ordinal) || p.Value.StartsWith("File review:", StringComparison.Ordinal) ||
         p.Value.StartsWith("Captured system session:", StringComparison.Ordinal) || p.Value.Contains("recent snapshots — RAM only", StringComparison.Ordinal) ||
         p.Value.StartsWith("Historical sample ", StringComparison.Ordinal) || p.Value.StartsWith("Historical measured samples:", StringComparison.Ordinal) || p.Value.StartsWith("Supplied test samples:", StringComparison.Ordinal)))
        .Select(p => (new Regex("^" + string.Concat(Regex.Split(p.Value, @"(\{\d+\})").Select(part =>
            Regex.IsMatch(part, @"^\{\d+\}$") ? "(?<v" + part[1..^1] + ">.+?)" : Regex.Escape(part))) + "$",
            RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(30)), p.Key)).ToArray();
    private static readonly Regex Phrases = new(string.Join("|", English.Keys
        .Where(k => k.Length >= 28 && k.Any(c => c > 127) && !k.Contains('{') && k.TrimEnd().EndsWith('.')).OrderByDescending(k => k.Length).Select(Regex.Escape)),
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    public string Language { get; private set; } = "vi";
    public event PropertyChangedEventHandler? PropertyChanged;
    private static readonly DependencyProperty LocalizedProperty = DependencyProperty.RegisterAttached("Localized", typeof(bool), typeof(UiText), new PropertyMetadata(false));
    private static readonly List<WeakReference<Window>> Roots = [];
    private static readonly DependencyProperty PendingProperty = DependencyProperty.RegisterAttached("Pending", typeof(bool), typeof(UiText), new PropertyMetadata(false));
    internal static void AttachRoot(Window window)
    {
        Roots.Add(new(window));
        window.Loaded += (_, _) => Schedule(window);
        window.ContentRendered += (_, _) => Schedule(window);
        window.Closed += (_, _) => Roots.RemoveAll(r => !r.TryGetTarget(out var w) || ReferenceEquals(w, window));
    }
    internal static void Schedule(FrameworkElement root)
    {
        if ((bool)root.GetValue(PendingProperty) || root.Dispatcher.HasShutdownStarted) { return; }
        root.SetValue(PendingProperty, true);
        root.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        { root.SetValue(PendingProperty, false); if (root.IsLoaded) { LocalizeTree(root); } });
    }
    private static void LocalizeTree(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>(); var pending = new Stack<DependencyObject>(); pending.Push(root);
        while (pending.TryPop(out var current))
        {
            if (!seen.Add(current)) { continue; }
            if (current is FrameworkElement { IsLoaded: true } e) { Localize(e); }
            if (current is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
            { for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(current); i++) { pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(current, i)); } }
            foreach (var child in LogicalTreeHelper.GetChildren(current).OfType<DependencyObject>()) { pending.Push(child); }
        }
    }
    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("Nexalyt.Localization.json")
            ?? throw new InvalidOperationException("LocalizationCatalogMissing");
        return new(JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [], StringComparer.OrdinalIgnoreCase);
    }
    internal static void SetLanguage(string language)
    {
        if (language is not ("vi" or "en")) { throw new ArgumentException("LanguageInvalid", nameof(language)); }
        Instance.Language = language;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language == "en" ? "en-US" : "vi-VN");
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
        foreach (var reference in Roots.ToArray()) { if (reference.TryGetTarget(out var root) && root.IsLoaded && root.Dispatcher.CheckAccess()) { LocalizeTree(root); } }
        Instance.PropertyChanged?.Invoke(Instance, new(nameof(Language)));
    }
    internal static string Translate(string? text)
    {
        try { return TranslateCore(text); }
        // Localization is presentation only. Preserve the original text if a
        // bounded catalog match times out; never let translation close the app.
        catch (RegexMatchTimeoutException) { return text ?? ""; }
    }
    private static string TranslateCore(string? text)
    {
        if (string.IsNullOrEmpty(text)) { return text ?? ""; }
        if (Instance.Language == "vi")
        {
            if (Vietnamese.TryGetValue(text.Replace("_", "", StringComparison.Ordinal), out var exactVietnamese)) { return exactVietnamese; }
            if (text.Length is > 20 and <= 16000 && (text.StartsWith("System recording ·", StringComparison.Ordinal) || text.StartsWith("File review:", StringComparison.Ordinal) ||
                text.StartsWith("Captured system session:", StringComparison.Ordinal) || text.Contains("recent snapshots — RAM only", StringComparison.Ordinal) ||
                text.StartsWith("Historical sample ", StringComparison.Ordinal) || text.StartsWith("Historical measured samples:", StringComparison.Ordinal) || text.StartsWith("Supplied test samples:", StringComparison.Ordinal)))
            {
                foreach (var (pattern, value) in HistoryTemplates)
                {
                    var match = pattern.Match(text);
                    if (match.Success) { return Regex.Replace(value, @"\{(\d+)\}", m => Vietnamese.GetValueOrDefault(match.Groups["v" + m.Groups[1].Value].Value, match.Groups["v" + m.Groups[1].Value].Value)); }
                }
            }
            return text;
        }
        var normalized = text.Replace("_", "", StringComparison.Ordinal);
        if (English.TryGetValue(normalized, out var exact)) { return exact; }
        // Numeric readings and already-English source values are the hot path during Live.
        if (!text.Any(c => c > 127 && char.IsLetter(c))) { return text; }
        if (text.Length > 16000 || Regex.IsMatch(text, @"^(?:[A-Za-z]:\\|\\\\|https?://)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30))) { return text; }
        foreach (var (pattern, value) in Templates)
        {
            var match = pattern.Match(text);
            if (match.Success) { return Regex.Replace(value, @"\{(\d+)\}", m => match.Groups["v" + m.Groups[1].Value].Value); }
        }
        if (text.Contains('\n')) { return string.Join("\n", text.Split('\n').Select(Translate)); }
        return Phrases.Replace(text, match => English[match.Value]); // Only authored catalog phrases; unknown source values stay unchanged.
    }
    internal static void Localize(FrameworkElement e)
    {
        var observed = (bool)e.GetValue(LocalizedProperty);
        e.SetValue(LocalizedProperty, true);
        if (!observed && e is ItemsControl items) { items.ItemContainerGenerator.StatusChanged += (_, _) => Schedule(items); }
        // Explicit ComboBoxItems exist before the popup is realized. Localize their content,
        // rather than the selection presenter, so the selected label and popup agree.
        if (e is ComboBox combo) { foreach (var item in combo.Items.OfType<ComboBoxItem>()) { Localize(item); } }
        if (e.DataContext is SupportAttachment) { return; }
        if (e is Window) { Wrap(e, Window.TitleProperty); }
        if (e is DataGrid grid) { foreach (var column in grid.Columns) { Wrap(column, DataGridColumn.HeaderProperty); } }
        if (e is TextBlock block)
        {
            // Setting aggregate Text destroys authored Inlines and their live bindings.
            // Translate direct runs without replacing the parent text/formatting tree.
            if (block.Inlines.Count > 1 || block.Inlines.FirstInline is Span ||
                block.Inlines.FirstInline is Run run && BindingOperations.IsDataBound(run, Run.TextProperty))
            { foreach (var inline in block.Inlines.OfType<Run>().ToArray()) { Wrap(inline, Run.TextProperty); } }
            else { Wrap(e, TextBlock.TextProperty); }
        }
        if (e is HeaderedContentControl) { Wrap(e, HeaderedContentControl.HeaderProperty); }
        if (e is ContentControl) { Wrap(e, ContentControl.ContentProperty); }
        Wrap(e, FrameworkElement.ToolTipProperty); Wrap(e, AutomationProperties.NameProperty);
    }
    private static void Wrap(DependencyObject e, DependencyProperty property)
    {
        var current = e.GetValue(property);
        var binding = BindingOperations.GetBinding(e, property);
        var source = DependencyPropertyHelper.GetValueSource(e, property);
        // Template text follows its owning header/content; do not freeze a not-yet-bound template value.
        if (binding is null && (current is "" || source.IsExpression || source.BaseValueSource == BaseValueSource.ParentTemplate)) { return; }
        // Do not mask status text supplied by a style trigger with a local value.
        if (binding is null && (DependencyPropertyHelper.GetValueSource(e, property).BaseValueSource is BaseValueSource.StyleTrigger or BaseValueSource.DefaultStyleTrigger or BaseValueSource.ParentTemplateTrigger || HasTextTrigger((e as FrameworkElement)?.Style, property))) { return; }
        if (current is not string && binding is null) { return; }
        if (binding is not null)
        {
            var name = binding.Path?.Path.Split('.').LastOrDefault();
            if (name == "Text" && (e as FrameworkElement)?.DataContext?.GetType().Name is "ChatEntry" or "DiagnosticsChatMessage") { return; }
            var context = (e as FrameworkElement)?.DataContext;
            var authoredMaintenance = context is CleanupGroup or RepairChoice or TweakRow or WindowsTweak or PowerSetting ||
                context is MaintenanceViewModel && binding.Path?.Path == "TweakSelected.Definition.Name";
            if (name == "Name" && !authoredMaintenance || name is "DisplayName" or "GameName" or "Path" or "FileName" or "Publisher" or "Version" or "Text" ||
                name == "Title" && (e as FrameworkElement)?.DataContext is not (DiagnosticFinding or AutoStep)) { return; }
            if (binding.Mode == BindingMode.TwoWay || binding.Mode == BindingMode.OneWayToSource) { return; }
        }
        if (BindingOperations.GetMultiBinding(e, property) is not null) { return; }
        var multi = new MultiBinding { Converter = new LanguageConverter(binding?.StringFormat, binding?.ConverterCulture), Mode = BindingMode.OneWay };
        multi.Bindings.Add(binding ?? new Binding { Source = current });
        multi.Bindings.Add(new Binding(nameof(Language)) { Source = Instance });
        BindingOperations.SetBinding(e, property, multi);
    }
    private static bool HasTextTrigger(Style? style, DependencyProperty property)
    {
        for (; style is not null; style = style.BasedOn)
        {
            foreach (var trigger in style.Triggers)
            {
                var setters = trigger switch { Trigger t => t.Setters, DataTrigger t => t.Setters, MultiTrigger t => t.Setters, MultiDataTrigger t => t.Setters, _ => null };
                if (setters?.OfType<Setter>().Any(s => s.Property == property) == true) { return true; }
            }
        }
        return false;
    }
    private sealed class LanguageConverter(string? format, CultureInfo? formatCulture) : IMultiValueConverter
    {
        public object Convert(object[] values, Type type, object parameter, CultureInfo culture)
        {
            var value = values[0];
            if (ReferenceEquals(value, DependencyProperty.UnsetValue) || ReferenceEquals(value, Binding.DoNothing)) { return value; }
            // WPF ignores a child Binding.StringFormat inside MultiBinding. Retain the
            // authored format here, and return text for enum/date/number Text properties.
            // Otherwise localization makes valid historical samples render as blank cells.
            var effectiveCulture = formatCulture ?? culture;
            var text = format is { Length: > 0 }
                ? string.Format(effectiveCulture, format.StartsWith("{}", StringComparison.Ordinal) ? format[2..] : format, value)
                : System.Convert.ToString(value, effectiveCulture) ?? "";
            return Translate(text);
        }
        public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
