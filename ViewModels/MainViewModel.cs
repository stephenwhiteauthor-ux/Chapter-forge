using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ChapterForge.Models;
using ChapterForge.Services;

namespace ChapterForge.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly ManuscriptCompiler _compiler = new();

    public ObservableCollection<ManuscriptItem> Items { get; } = new();
    public ObservableCollection<string> StatusFeed { get; } = new();
    public ObservableCollection<string> Profiles { get; } = new();

    [ObservableProperty] private ProjectProfile _profile = new();
    [ObservableProperty] private ManuscriptItem? _selectedItem;
    [ObservableProperty] private string _profileName = "";
    [ObservableProperty] private string? _selectedProfile;
    [ObservableProperty] private string _statusText = "Ready.";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _isBusy;

    public bool CanCompile => !IsBusy;

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanCompile));

    public TypographySettings Typography => Profile.Typography;

    public int TotalSections => Items.Count(i => !i.Excluded);
    public int TotalWords => Items.Where(i => !i.Excluded).Sum(i => i.WordCount);
    public int EstPages => TotalWords / 250;

    public MainViewModel()
    {
        RefreshProfiles();
        RefreshSummary();
    }

    partial void OnProfileChanged(ProjectProfile value)
    {
        OnPropertyChanged(nameof(Typography));
        ProfileName = value.Name;
        RefreshSummary();
    }

    // ---------------- Profiles ----------------

    [RelayCommand]
    private void RefreshProfiles()
    {
        Profiles.Clear();
        foreach (var p in ProfileStore.ListProfiles()) Profiles.Add(p);
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        if (string.IsNullOrWhiteSpace(ProfileName)) { StatusText = "Enter a profile name first."; return; }
        try
        {
            Profile.Name = ProfileName.Trim();
            var safe = string.Join("_", ProfileName.Trim().Split(Path.GetInvalidFileNameChars()));
            await ProfileStore.SaveAsync(Profile, ProfileStore.ProfilePath(safe));
            StatusText = $"Profile '{Profile.Name}' saved.";
            RefreshProfiles();
            SelectedProfile = safe;
        }
        catch (Exception ex) { StatusText = $"Save failed: {ex.Message}"; }
    }

    partial void OnSelectedProfileChanged(string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        _ = LoadProfileAsync(value);
    }

    private async Task LoadProfileAsync(string name)
    {
        var loaded = await ProfileStore.LoadAsync(ProfileStore.ProfilePath(name));
        if (loaded != null)
        {
            Profile = loaded;
            StatusText = $"Loaded profile '{name}'.";
            _ = RescanAsync();
        }
    }

    [RelayCommand]
    private async Task NewProfileAsync()
    {
        var name = ProfileName.Trim();
        if (name.Length == 0) { StatusText = "Enter a profile name first."; return; }
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        var existing = await ProfileStore.LoadAsync(ProfileStore.ProfilePath(safe));
        Profile = existing ?? new ProjectProfile { Name = name };
        Items.Clear();
        StatusText = existing != null ? $"Loaded profile '{name}'." : $"Created new profile '{name}'.";
        RefreshProfiles();
    }

    // ---------------- Workspace ----------------

    [RelayCommand]
    private void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Add manuscript folder", Multiselect = false };
        if (dlg.ShowDialog() == true)
        {
            if (!Profile.Folders.Contains(dlg.FolderName))
                Profile.Folders.Add(dlg.FolderName);
            StatusText = $"Added folder: {dlg.FolderName}";
            _ = RescanAsync();
        }
    }

    [RelayCommand]
    private void AddFiles()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Add manuscript files",
            Multiselect = true,
            Filter = "Word documents (*.docx)|*.docx|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            foreach (var f in dlg.FileNames)
                if (!Profile.Files.Contains(f)) Profile.Files.Add(f);
            StatusText = $"Added {dlg.FileNames.Length} file(s).";
            _ = RescanAsync();
        }
    }

    [RelayCommand]
    private async Task RescanAsync() => await ScanAsync();

    private async Task ScanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            StatusText = "Scanning for manuscript files...";
            var paths = new List<string>();
            foreach (var folder in Profile.Folders)
            {
                if (!Directory.Exists(folder)) { Log($"Folder not found: {folder}"); continue; }
                paths.AddRange(Directory.EnumerateFiles(folder, "*.docx", SearchOption.AllDirectories)
                    .Where(f => !Path.GetFileName(f).StartsWith("~$")));
            }
            paths.AddRange(Profile.Files.Where(File.Exists));

            // Never ingest our own compiled output — otherwise each compile
            // would feed the finished book back in as a source and duplicate
            // every chapter on the next run.
            if (!string.IsNullOrWhiteSpace(Profile.OutputPath))
                paths.RemoveAll(p => string.Equals(p, Profile.OutputPath, StringComparison.OrdinalIgnoreCase));

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var scanned = new List<(string Path, ChapterForge.Services.ExtractedDocument Doc)>();
            foreach (var p in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(p)) continue;
                try
                {
                    var doc = await FileInspector.ExtractAsync(p);
                    scanned.Add((p, doc));
                }
                catch (Exception ex) { Log($"  ! {Path.GetFileName(p)}: {ex.Message}"); }
            }

            // Sort by publishing weight.
            var ordered = scanned
                .Select(s => (s.Path, s.Doc, Role: BookSequenceComparer.Classify(Path.GetFileName(s.Path))))
                .OrderBy(x => BookSequenceComparer.WeightFor(Path.GetFileName(x.Path), x.Role))
                .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();

            Items.Clear();
            var seq = 1;
            foreach (var (path, doc, role) in ordered)
            {
                var item = new ManuscriptItem
                {
                    Sequence = seq++,
                    FilePath = path,
                    Role = role,
                    Integrity = doc.Integrity,
                    WordCount = doc.WordCount
                };
                item.Refresh();
                Items.Add(item);
            }

            InsertGapMarkers();
            Renumber();
            RefreshSummary();
            StatusText = $"Found {Items.Count(i => !i.Excluded)} sections.";
            Log($"Scan complete: {scanned.Count} file(s).");
        }
        finally { IsBusy = false; }
    }

    private void InsertGapMarkers()
    {
        // Remove old markers, find gaps, insert markers after preceding chapter.
        var markers = Items.Where(i => i.Integrity == IntegrityStatus.SequenceGap).ToList();
        foreach (var m in markers) Items.Remove(m);

        var gaps = BookSequenceComparer.FindGaps(Items.Where(i => i.Role == BookRole.Chapter && !i.Excluded));
        foreach (var gap in gaps.OrderBy(g => g))
        {
            var marker = new ManuscriptItem
            {
                Sequence = 0,
                FilePath = $"__gap_{gap}",
                GapNote = $"⚠ Missing Chapter {gap}",
                Integrity = IntegrityStatus.SequenceGap,
                Excluded = true,
                Role = BookRole.Chapter
            };
            marker.Refresh();
            // insert after the chapter with the greatest number < gap
            var chapters = Items.Where(i => i.Role == BookRole.Chapter && !i.Excluded)
                .Select(i => (Item: i, Num: BookSequenceComparer.ChapterNumberOf(i.FileName)))
                .Where(x => x.Num > 0 && x.Num < gap)
                .OrderByDescending(x => x.Num)
                .ToList();
            if (chapters.Count > 0)
            {
                var idx = Items.IndexOf(chapters[0].Item);
                Items.Insert(idx + 1, marker);
            }
            else Items.Add(marker);
        }
    }

    private void Renumber()
    {
        var seq = 1;
        foreach (var item in Items)
        {
            item.Sequence = seq++;
            item.Refresh();
        }
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        OnPropertyChanged(nameof(TotalSections));
        OnPropertyChanged(nameof(TotalWords));
        OnPropertyChanged(nameof(EstPages));
    }

    private void Log(string msg)
    {
        StatusFeed.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {msg}");
        while (StatusFeed.Count > 300) StatusFeed.RemoveAt(StatusFeed.Count - 1);
    }

    // ---------------- Grid commands ----------------

    /// <summary>Moves an item from oldIndex to newIndex (drag-and-drop reorder).</summary>
    public void MoveItem(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || newIndex < 0 || oldIndex >= Items.Count || newIndex >= Items.Count || oldIndex == newIndex)
            return;
        var item = Items[oldIndex];
        Items.RemoveAt(oldIndex);
        Items.Insert(newIndex, item);
        Renumber();
    }

    [RelayCommand]
    private void MoveUp()
    {
        if (SelectedItem == null) return;
        var i = Items.IndexOf(SelectedItem);
        if (i <= 0) return;
        Items.Move(i, i - 1);
        Renumber();
    }

    [RelayCommand]
    private void MoveDown()
    {
        if (SelectedItem == null) return;
        var i = Items.IndexOf(SelectedItem);
        if (i < 0 || i >= Items.Count - 1) return;
        Items.Move(i, i + 1);
        Renumber();
    }

    [RelayCommand]
    private void ToggleExclude()
    {
        if (SelectedItem == null) return;
        SelectedItem.Excluded = !SelectedItem.Excluded;
        SelectedItem.Refresh();
        RefreshSummary();
    }

    [RelayCommand]
    private void RemoveSelected()
    {
        if (SelectedItem == null) return;
        var path = SelectedItem.FilePath;
        Items.Remove(SelectedItem);
        Profile.Files.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        Renumber();
        StatusText = $"Removed {Path.GetFileName(path)}.";
    }

    // ---------------- Compile ----------------

    [RelayCommand]
    private async Task CompileAsync()
    {
        if (IsBusy) return;
        if (string.IsNullOrWhiteSpace(Profile.OutputPath))
        {
            StatusText = "Choose an output .docx path first.";
            return;
        }
        if (!Profile.OutputPath.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
        {
            StatusText = "Output path must end in .docx.";
            return;
        }
        if (Items.All(i => i.Excluded))
        {
            StatusText = "Nothing to compile — all sections excluded.";
            return;
        }
        if (Items.Any(i => string.Equals(i.FilePath, Profile.OutputPath, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = "Output path can't be one of the source files — choose a different .docx.";
            return;
        }

        IsBusy = true;
        Progress = 0;
        try
        {
            var progress = new Progress<string>(msg =>
            {
                Log(msg);
                Progress = Math.Min(Progress + 4, 95);
            });

            var result = await _compiler.CompileAsync(Profile, Items, progress);
            Progress = 100;

            foreach (var w in result.Warnings) Log($"Warning: {w}");
            StatusText = $"Compiled {result.SectionCount} sections → {Profile.OutputPath}";
        }
        catch (Exception ex)
        {
            StatusText = $"Compile failed: {ex.Message}";
            Log($"ERROR: {ex}");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save compiled manuscript",
            Filter = "Word document (*.docx)|*.docx",
            FileName = $"{Profile.Name}.docx",
            OverwritePrompt = true
        };
        if (dlg.ShowDialog() == true)
            Profile.OutputPath = dlg.FileName;
    }

    [RelayCommand]
    private void PickFileSlot(string slot)
    {
        var dlg = new OpenFileDialog
        {
            Title = $"Select {slot}",
            Filter = "Word documents (*.docx)|*.docx|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() != true) return;
        switch (slot)
        {
            case "TitlePage": Typography.TitlePagePath = dlg.FileName; break;
            case "Copyright": Typography.CopyrightPagePath = dlg.FileName; break;
            case "AboutAuthor": Typography.AboutAuthorPath = dlg.FileName; break;
        }
    }

    [RelayCommand]
    private void RepairNormalDotm()
    {
        var res = MessageBox.Show(
            "This backs up your Normal.dotm template, then deletes it so Word regenerates a clean factory default on next launch.\n\nContinue?",
            "Repair Normal.dotm", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res != MessageBoxResult.Yes) return;

        try
        {
            if (NormalDotmTool.Reset(out var backup))
            {
                StatusText = backup != null
                    ? $"Normal.dotm reset. Backup saved to {backup}"
                    : "Normal.dotm reset.";
                Log($"Normal.dotm backed up to {backup} and reset.");
            }
            else StatusText = "Normal.dotm not found (Word may not have been run yet).";
        }
        catch (Exception ex) { StatusText = $"Repair failed: {ex.Message}"; }
    }
}
