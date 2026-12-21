namespace ChapterForge.Models;

public enum BookRole
{
    Unclassified,
    FrontMatter,
    Prologue,
    Chapter,
    Epilogue,
    BackMatter
}

public enum IntegrityStatus
{
    ValidDocx,
    DisguisedHtml,
    Other,
    Missing,
    SequenceGap
}
