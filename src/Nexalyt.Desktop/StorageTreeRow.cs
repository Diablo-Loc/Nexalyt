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
