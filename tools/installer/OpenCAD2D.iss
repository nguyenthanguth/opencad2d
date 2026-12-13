; The setup of OpenCAD2D (Inno Setup 6). Built by make-installer.ps1, which publishes the app first and passes the
; version; run by hand, ISCC reads the version from the publish folder's OpenCAD2D.exe below.
;
; Per user: no administrator is asked for, the app goes to %LocalAppData%\Programs\OpenCAD2D. The uninstaller removes
; what this setup installed and nothing else: files a user added to Lisps, Pythons, Plugins or Fonts beside the exe stay
; (their folders too, while they hold a file), and so does %AppData%\OpenCAD2D, the settings.

#ifndef AppVersion
  #define AppVersion GetVersionNumbersString("..\..\artifacts\publish\app\OpenCAD2D.exe")
#endif
#ifndef PublishDir
  #define PublishDir "..\..\artifacts\publish\app"
#endif

; The built documentation site, made to work from the disk (publish-installer.yml builds it with docfx, as docs.yml does for the
; web, and tools\docs\offline.py rewrites it so that its sidebar, menu and search run from file://): the setup puts it
; in the help folder beside the exe, which Help opens where the online guide cannot be reached or Options says not to look
; for it. A run by hand without that folder compiles all the same, to a setup with no help folder.
#ifndef HelpDir
  #define HelpDir "..\..\artifacts\help"
#endif

#define AppName "OpenCAD2D"
#define AppExe "OpenCAD2D.exe"

[Setup]
; One fixed id for ever, generated once: it is how a newer setup finds the install to upgrade, and how Windows lists the
; uninstaller. Never change it, never reuse it for another product.
AppId={{CFF9090B-3DE5-438A-AC7A-86ED890B73FB}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Nguyen Thang
AppPublisherURL=https://github.com/nguyenthanguth/opencad2d
AppSupportURL=https://github.com/nguyenthanguth/opencad2d/issues
AppUpdatesURL=https://github.com/nguyenthanguth/opencad2d/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription={#AppName} setup
VersionInfoCompany=Nguyen Thang
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; An upgrade closes a running OpenCAD2D first, through the Restart Manager, and offers to start it again.
CloseApplications=yes
RestartApplications=yes
LicenseFile=..\..\LICENSE
SetupIconFile=..\..\src\OpenCAD2D.App\Icons\app.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\..\artifacts\installer
OutputBaseFilename=OpenCAD2D-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "associate"; Description: "Associate .dxf and .dwg files with {#AppName}"; GroupDescription: "File types:"

[Files]
; Everything dotnet publish wrote: the exe, the .NET runtime, the libraries, the support folders, Plugins\DrawingInfo, Plugins\DrawRandom and Plugins\HelloWorld; and python\runtime, the Python 3.12 that make-installer.ps1 laid out (with its
; LICENSE.txt), which Python tools run on where the machine has no Python of its own.
; The samples (Plugins and Pythons) are ours and are written like every other file: a setup puts them back as they ship, so a fix
; to a sample reaches an upgraded install, and a sample edited in place or deleted comes back. A tool of the user's own goes in a
; folder of its own beside them; setup never touches a file it does not ship.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifexist HelpDir + "\index.html"
; The guides, the .NET reference and the Python reference, as the site has them: Help finds a page at help\guides\presenter\plot.html
; for the address .../opencad2d/guides/presenter/plot.html. The uninstaller removes every file this puts down.
Source: "{#HelpDir}\*"; DestDir: "{app}\help"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
; The notices of the libraries and wheels the app carries (NuGet client, Newtonsoft.Json, pythonnet, clr_loader, cffi, pycparser), as their licences ask.
Source: "..\..\src\OpenCAD2D.Core\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; The MCP server's page was MCP_README.md up to 3.1; it is OpenCAD2D.Mcp.Readme.md now, so an upgrade does not leave the old copy.
Type: files; Name: "{app}\MCP_README.md"
; The guides are written afresh by every setup: a page an older version had and this one has not does not stay.
Type: filesandordirs; Name: "{app}\help"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Writes the ProgID and the Open with entries under HKEY_CURRENT_USER\Software\Classes; shows no window and exits at once.
Filename: "{app}\{#AppExe}"; Parameters: "--register"; Flags: runhidden; Tasks: associate; StatusMsg: "Associating .dxf and .dwg files..."
; Starts the app again at the end of an update the app started itself (Check for Updates runs this setup with /RELAUNCH=1 and exits, so
; the Restart Manager has no app left to start again: /NORESTARTAPPLICATIONS keeps it from starting a second one). Not started for any
; other setup, and nowait, so that setup ends at once.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RelaunchRequested; StatusMsg: "Starting {#AppName}..."

[UninstallDelete]
; The compiled copies Python writes beside the package opencad2d when a tool imports it from here: made by the app, not by this
; setup, so the uninstaller would leave them (and the python folder) behind.
Type: filesandordirs; Name: "{app}\python\opencad2d\__pycache__"
Type: filesandordirs; Name: "{app}\python\opencad2d\cad\__pycache__"
; The same for a sample Python tool: its folder is imported as a package, so the first run writes its __pycache__.
Type: filesandordirs; Name: "{app}\Pythons\DrawingInfo\__pycache__"
Type: filesandordirs; Name: "{app}\Pythons\DrawRandom\__pycache__"
Type: filesandordirs; Name: "{app}\Pythons\HelloWorld\__pycache__"
; The bundled Python writes __pycache__ folders through its Lib the first time a tool runs on it: the whole folder goes.
Type: filesandordirs; Name: "{app}\python\runtime"

[UninstallRun]
; Takes the association out. No Check here: Inno Setup evaluates a Check when it stores the entry at install time, before the
; [Run] of --register has written the key, so a check on the registry would never be true on a first install. The exe decides
; when it runs: --unregister leaves an association that names another folder's OpenCAD2D.exe (a copy run from a USB stick, a
; build folder) and removes the one that names this install, or none.
Filename: "{app}\{#AppExe}"; Parameters: "--unregister"; Flags: runhidden; RunOnceId: "Unregister"

[Code]
// True where the setup was started with /RELAUNCH=1, as the app starts it for an update.
function RelaunchRequested: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;
