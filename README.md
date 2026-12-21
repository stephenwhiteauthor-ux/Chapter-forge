# ChapterForge

**Manuscript Compiler & Formatter** — a Windows desktop tool that merges a folder of individual chapter `.docx` files into a single, clean, publication-ready manuscript.

![ChapterForge](Assets/ChapterForge-logo.jpg)

## What it does

- **Multi-source discovery** — scans local folders, subfolders, USB drives, and network shares for `*.docx` files (Word lock files `~$*` are ignored).
- **Natural book sorting** — automatically orders Front Matter → Prologue → Chapters 1..N → Epilogue → Back Matter, including word-numbers (`Chapter One` … `Chapter One Hundred`). Missing chapter numbers are flagged with gap markers.
- **Disguised-HTML sanitization** — files that are secretly HTML saved with a `.docx` extension are detected via their ZIP signature and converted to clean OpenXML paragraphs (`<b>`/`<i>` preserved, CSS/scripts/tables discarded).
- **Heading normalization** — chapter titles are detected by regex *and* by Word paragraph styles, then normalized to a single `Heading2` style; everything else becomes `Normal`. Run-level font/size/color overrides are stripped so the style sheet controls appearance 100%.
- **Text cleanup** — strips blank lines, normalizes scene breaks (`* * *` centered), collapses double spaces after punctuation.
- **Clean package assembly** — builds a brand-new `.docx` entirely in memory with `DocumentFormat.OpenXml`: no WINWORD.EXE, no clipboard locks, no `Normal.dotm` corruption risk.
- **Optional extras** — clickable Table of Contents with dot leaders and page numbers, running headers (`SURNAME / TITLE / page#`, suppressed on the title page), and front/back matter slots (title page, copyright, about-the-author).
- **Book profiles** — save/load project configurations (folders, files, output path, typography presets) as JSON.
- **Normal.dotm repair utility** — backs up and resets Word's template.

## Tech stack

| Layer | Choice |
|---|---|
| Framework | C# / .NET 8 (LTS), WPF |
| Document engine | DocumentFormat.OpenXml 3.x |
| HTML parsing | HtmlAgilityPack |
| MVVM | CommunityToolkit.Mvvm |

## Requirements

- Windows 10 / 11 (64-bit)
- .NET 8 SDK (or later) to build

## Build & run

```bash
dotnet restore
dotnet build
dotnet run
```

Or open `ChapterForge.slnx` in Visual Studio (17.13+) and press F5.

## Usage

1. **Add Folder** — point at your chapters directory (subfolders are scanned recursively).
2. **Rescan** — the grid populates in publishing order with integrity badges (Valid DOCX / Disguised HTML / Sequence Gap), word counts, and source paths.
3. Reorder with drag-and-drop or **Move Up / Move Down**; **Exclude** anything that shouldn't compile.
4. Set the **Output** path, optionally fill in Title Page / Copyright / About-the-Author slots and running-header identity.
5. **Compile Manuscript** — writes the final `.docx` atomically (temp file + move, so a failed compile can't corrupt the output).

## Project structure

```
ChapterForge/
├── ChapterForge.csproj
├── App.xaml / MainWindow.xaml     # UI shell
├── Models/                        # ManuscriptItem, TypographySettings, ProjectProfile, enums
├── Services/
│   ├── BookSequenceComparer.cs    # publishing-order weights + gap detection
│   ├── WordNumberParser.cs        # English number words → integers
│   ├── FileInspector.cs           # PK-signature sniffing, OpenXml + HTML extraction
│   ├── HeadingDetector.cs         # chapter-title regex + style detection
│   ├── ManuscriptCompiler.cs      # in-memory docx assembly, styles.xml, TOC, headers
│   ├── ProfileStore.cs            # JSON profile persistence
│   └── NormalDotmTool.cs          # Normal.dotm backup/reset utility
└── ViewModels/MainViewModel.cs    # all commands and scan/compile orchestration
```

## License

Private project — all rights reserved.
