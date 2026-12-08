using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed class StorageTreeRow : INotifyPropertyChanged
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
    public bool Selected { get => Entry?.Selected == true; set { if (Entry is null) { return; } Entry.Selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public string Kind => Entry?.Directory == true ? "▸" : "·";
    internal StorageTreeRow(StorageEntry entry, StorageTreeRow? parent = null)
    {
        Entry = entry; Parent = parent; Expanded = parent is null; Name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(entry.Path));
        if (Name.Length == 0) { Name = entry.Path; }
        if (entry.Directory) { Children.Add(new("Đang tải…", this)); }
    }
    private StorageTreeRow(string name, StorageTreeRow parent, StorageEntry? after = null) { Name = name; Parent = parent; After = after; }
    internal static StorageTreeRow More(StorageTreeRow parent, StorageEntry after) => new("Xem thêm…", parent, after);
    internal void ResetChildren() { Version++; Loaded = false; Children.Clear(); if (Entry?.Directory == true) { Children.Add(new("Đang tải…", this)); } }
}
