namespace ChapterForge.Models;

public class ProjectProfile
{
    public string Name { get; set; } = "Untitled Book";
    public List<string> Folders { get; set; } = new();
    public List<string> Files { get; set; } = new();
    public string? OutputPath { get; set; }
    public TypographySettings Typography { get; set; } = new();
    public string? AuthorSurname { get; set; }
    public string? BookTitle { get; set; }
}
