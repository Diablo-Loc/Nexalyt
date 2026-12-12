using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed class StorageTreeRow : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;
    internal StorageEntry? Entry { get; }
    internal StorageTreeRow? Parent { get; }
    internal StorageEntry? After { get; }
    internal bool Loaded { get; set; }
    internal bool Loading { get; set; }
    internal int Version { get; set; }
    public ObservableCollection<StorageTreeRow> Children { get; } = [];
    public string Name { get; }
    public string Size => Entry?.Size ?? "";
    public string Category => Entry?.Category ?? "Context";
    public string Details => Path + "\n" + (Entry?.Reason ?? Name);
    public double PercentValue => Entry is not null && Parent?.Entry is { Bytes: > 0 } parent ? Math.Clamp(100d * Entry.Bytes / parent.Bytes, 0, 100) : Entry is null ? 0 : 100;
    public string Percentage => Entry is null ? "" : $"{PercentValue:0.#}%";
    private int Depth => Parent is null ? 0 : Parent.Depth + 1;
    // Keep arbitrarily deep branches usable without letting indentation consume the name.
    public System.Windows.Thickness ChildrenIndent => new(Depth < 8 ? 16 : 0, 0, 0, 0);
    public System.Windows.Media.Geometry Icon => StorageAppearance.Icon(Entry?.Directory == true);
    public System.Windows.Media.Brush IconBrush => StorageAppearance.TypeBrush(Entry);
    public string Path => Entry?.Path ?? Parent?.Path ?? "";
    public bool CanSelect => Entry?.CanSelect == true;
    public bool IsMore => After is not null;
    public bool Expanded { get; set; }
    public bool Selected { get => Entry?.Selected == true; set { if (Entry is not null) { Entry.Selected = value; } } }
    private void EntryChanged(object? sender, PropertyChangedEventArgs args) { if (args.PropertyName == nameof(StorageEntry.Selected)) { PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public override string ToString() => Name;
    public void Dispose() { if (Entry is not null) { Entry.PropertyChanged -= EntryChanged; } }
    public string Kind => Entry?.Directory == true ? "▸" : "·";
    internal StorageTreeRow(StorageEntry entry, StorageTreeRow? parent = null)
    {
        Entry = entry; Parent = parent; Expanded = parent is null; Name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(entry.Path));
        entry.PropertyChanged += EntryChanged;
        if (Name.Length == 0) { Name = entry.Path; }
        if (entry.Directory) { Children.Add(new("Đang tải…", this)); }
    }
    private StorageTreeRow(string name, StorageTreeRow parent, StorageEntry? after = null) { Name = name; Parent = parent; After = after; }
    internal static StorageTreeRow More(StorageTreeRow parent, StorageEntry after) => new("Xem thêm…", parent, after);
    internal void ResetChildren() { Version++; Loaded = false; Children.Clear(); if (Entry?.Directory == true) { Children.Add(new("Đang tải…", this)); } }
}
