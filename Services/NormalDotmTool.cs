using System.IO;

namespace ChapterForge.Services;

/// <summary>
/// Maintenance utility: backs up %APPDATA%\Microsoft\Templates\Normal.dotm,
/// resets it to factory defaults, then injects default font rules.
/// </summary>
public static class NormalDotmTool
{
    public static string NormalDotmPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Templates", "Normal.dotm");

    /// <summary>Returns backup path created, or null if no Normal.dotm exists.</summary>
    public static string? Backup()
    {
        var path = NormalDotmPath;
        if (!File.Exists(path)) return null;
        var backup = $"{path}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
        File.Copy(path, backup, overwrite: false);
        return backup;
    }

    /// <summary>
    /// Resets Normal.dotm by deleting it (Word regenerates a factory-default copy
    /// on next launch). Returns true if a reset was performed.
    /// </summary>
    public static bool Reset(out string? backupPath)
    {
        backupPath = Backup();
        if (!File.Exists(NormalDotmPath)) return false;
        File.Delete(NormalDotmPath);
        return true;
    }
}
