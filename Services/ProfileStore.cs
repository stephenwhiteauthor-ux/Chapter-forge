using System.IO;
using System.Text.Json;
using ChapterForge.Models;

namespace ChapterForge.Services;

public static class ProfileStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static async Task SaveAsync(ProjectProfile profile, string path)
    {
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(profile, Options));
    }

    public static async Task<ProjectProfile?> LoadAsync(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var json = await File.ReadAllTextAsync(path);
            return JsonSerializer.Deserialize<ProjectProfile>(json, Options);
        }
        catch
        {
            return null;
        }
    }

    public static IEnumerable<string> ListProfiles()
    {
        var dir = ProfilesDirectory();
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
            yield return Path.GetFileNameWithoutExtension(f);
    }

    public static string ProfilesDirectory()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChapterForge", "Profiles");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string ProfilePath(string name)
        => Path.Combine(ProfilesDirectory(), $"{name}.json");
}
