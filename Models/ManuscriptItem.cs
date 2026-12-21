using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ChapterForge.Models;

public partial class ManuscriptItem : ObservableObject
{
    public int Sequence { get; set; }
    public required string FilePath { get; set; }
    public string FileName => Path.GetFileName(FilePath);
    public BookRole Role { get; set; } = BookRole.Unclassified;
    public IntegrityStatus Integrity { get; set; } = IntegrityStatus.Other;
    [ObservableProperty] private int _wordCount;
    [ObservableProperty] private bool _excluded;
    [ObservableProperty] private string? _gapNote;

    public string DisplayRole => Role switch
    {
        BookRole.FrontMatter => "Front Matter",
        BookRole.Prologue => "Prologue",
        BookRole.Chapter => "Chapter",
        BookRole.Epilogue => "Epilogue",
        BookRole.BackMatter => "Back Matter",
        _ => "Unclassified"
    };

    public string DisplayIntegrity => Integrity switch
    {
        IntegrityStatus.ValidDocx => "Valid DOCX",
        IntegrityStatus.DisguisedHtml => "Disguised HTML",
        IntegrityStatus.Missing => "Missing",
        IntegrityStatus.SequenceGap => "Sequence Gap",
        _ => "Unknown"
    };

    public string Folder => Path.GetDirectoryName(FilePath) ?? FilePath;
    public string DisplayName => string.IsNullOrEmpty(GapNote) ? FileName : GapNote;

    public void Refresh()
    {
        OnPropertyChanged(nameof(FileName));
        OnPropertyChanged(nameof(Folder));
        OnPropertyChanged(nameof(DisplayRole));
        OnPropertyChanged(nameof(DisplayIntegrity));
        OnPropertyChanged(nameof(DisplayName));
    }
}
