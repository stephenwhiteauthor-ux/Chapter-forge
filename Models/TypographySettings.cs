using CommunityToolkit.Mvvm.ComponentModel;

namespace ChapterForge.Models;

public partial class TypographySettings : ObservableObject
{
    [ObservableProperty] private string _bodyFont = "Times New Roman";
    [ObservableProperty] private double _bodySizePt = 12;
    [ObservableProperty] private string _bodyColor = "#000000";
    [ObservableProperty] private bool _justifyBody;
    [ObservableProperty] private double _firstLineIndentTwips = 0;
    [ObservableProperty] private double _paragraphSpaceAfterPt = 12;
    [ObservableProperty] private double _lineSpacing = 1.5;
    [ObservableProperty] private double _lineSpacingDouble = 2.0;
    [ObservableProperty] private bool _doubleSpaced;

    [ObservableProperty] private string _headingFont = "Times New Roman";
    [ObservableProperty] private double _headingSizePt = 16;
    [ObservableProperty] private bool _headingBold = true;
    [ObservableProperty] private string _headingColor = "#000000";
    [ObservableProperty] private double _headingSpaceBeforePt = 36;
    [ObservableProperty] private double _headingSpaceAfterPt = 18;
    [ObservableProperty] private bool _subtitleUnderHeading = true;

    [ObservableProperty] private bool _generateToc = true;
    [ObservableProperty] private string? _titlePagePath;
    [ObservableProperty] private string? _copyrightPagePath;
    [ObservableProperty] private string? _aboutAuthorPath;
    [ObservableProperty] private bool _runningHeaders;
    [ObservableProperty] private bool _stripBlankLines = true;
    [ObservableProperty] private bool _normalizeSceneBreaks = true;
    [ObservableProperty] private bool _collapseDoubleSpaces = true;
    [ObservableProperty] private bool _replaceEmDashes = true;
    [ObservableProperty] private bool _normalizeHeadingCase = true;
    [ObservableProperty] private bool _convertUkToUs = true;
    [ObservableProperty] private bool _fixRepeatedWords = true;
    [ObservableProperty] private bool _normalizePunctuation = true;
    [ObservableProperty] private bool _smartQuotes = true;
    [ObservableProperty] private bool _cleanMarkdownArtifacts = true;
}
