[Setup]
AppName=ChapterForge
AppVersion=1.0.0
AppVerName=ChapterForge 1.0.0
AppPublisher=Stephen White
AppPublisherURL=
DefaultDirName={localappdata}\Programs\ChapterForge
DefaultGroupName=ChapterForge
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=D:\ChapterForge
OutputBaseFilename=ChapterForge-Setup
SetupIconFile=D:\ChapterForge\Assets\ChapterForge.ico
UninstallDisplayIcon={app}\ChapterForge.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
LicenseFile=D:\ChapterForge\installer\License.txt
DisableProgramGroupPage=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "D:\ChapterForge\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\ChapterForge"; Filename: "{app}\ChapterForge.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall ChapterForge"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ChapterForge"; Filename: "{app}\ChapterForge.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\ChapterForge.exe"; Description: "Launch ChapterForge"; Flags: nowait postinstall skipifsilent
