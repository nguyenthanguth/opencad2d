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
; The setup speaks Windows' language (its display language) where it is one of the ten below, else English, and asks
; nothing: es-MX takes Spanish, pt-PT the Portuguese of Brazil, and Chinese in the traditional characters takes English,
; as the app's first start does. /LANG=vietnamese (a Name below) chooses one by hand.
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=no
; Not the language of the setup before: 7.1.0 and older had English alone and recorded it, so an update would stay
; English for ever.
UsePreviousLanguage=no

; The app's ten languages in its order, English first since it is taken where none matches. Inno Setup brings eight;
; Chinese (Simplified) is official only from Inno Setup 7 and Vietnamese not at all, so both are kept in languages\,
; whatever version of Inno Setup builds the setup.
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinesesimplified"; MessagesFile: "languages\ChineseSimplified.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "vietnamese"; MessagesFile: "languages\Vietnamese.isl"

; The texts of this script's own, each in the ten languages (tools\installer\check-languages.py holds them to it). The
; shortcuts are named OpenCAD2D in every language.
[CustomMessages]
english.FileTypes=File types:
english.AssociateFiles=Associate .dxf and .dwg files with {#AppName}
english.AssociatingFiles=Associating .dxf and .dwg files...
english.StartingApp=Starting {#AppName}...
chinesesimplified.FileTypes=文件类型：
chinesesimplified.AssociateFiles=将 {#AppName} 设为 .dxf 和 .dwg 文件的打开方式
chinesesimplified.AssociatingFiles=正在关联 .dxf 和 .dwg 文件...
chinesesimplified.StartingApp=正在启动 {#AppName}...
spanish.FileTypes=Tipos de archivo:
spanish.AssociateFiles=Asociar los archivos .dxf y .dwg a {#AppName}
spanish.AssociatingFiles=Asociando los archivos .dxf y .dwg...
spanish.StartingApp=Iniciando {#AppName}...
brazilianportuguese.FileTypes=Tipos de arquivo:
brazilianportuguese.AssociateFiles=Associar os arquivos .dxf e .dwg ao {#AppName}
brazilianportuguese.AssociatingFiles=Associando os arquivos .dxf e .dwg...
brazilianportuguese.StartingApp=Iniciando o {#AppName}...
french.FileTypes=Types de fichiers :
french.AssociateFiles=Associer les fichiers .dxf et .dwg à {#AppName}
french.AssociatingFiles=Association des fichiers .dxf et .dwg...
french.StartingApp=Démarrage d’{#AppName}...
german.FileTypes=Dateitypen:
german.AssociateFiles={#AppName} als App für .dxf- und .dwg-Dateien festlegen
german.AssociatingFiles=.dxf- und .dwg-Dateien werden zugeordnet...
german.StartingApp={#AppName} wird gestartet...
japanese.FileTypes=ファイルの種類:
japanese.AssociateFiles=.dxf と .dwg ファイルを {#AppName} に関連付ける
japanese.AssociatingFiles=.dxf と .dwg ファイルを関連付けています...
japanese.StartingApp={#AppName} を起動しています...
korean.FileTypes=파일 형식:
korean.AssociateFiles=.dxf 및 .dwg 파일을 {#AppName}에 연결
korean.AssociatingFiles=.dxf 및 .dwg 파일을 연결하는 중...
korean.StartingApp={#AppName} 시작 중...
russian.FileTypes=Типы файлов:
russian.AssociateFiles=Связать файлы .dxf и .dwg с {#AppName}
russian.AssociatingFiles=Связывание файлов .dxf и .dwg...
russian.StartingApp=Запуск {#AppName}...
vietnamese.FileTypes=Loại file:
vietnamese.AssociateFiles=Đặt {#AppName} làm ứng dụng mở file .dxf và .dwg
vietnamese.AssociatingFiles=Đang liên kết file .dxf và .dwg...
vietnamese.StartingApp=Đang khởi động {#AppName}...

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "associate"; Description: "{cm:AssociateFiles}"; GroupDescription: "{cm:FileTypes}"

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
Filename: "{app}\{#AppExe}"; Parameters: "--register"; Flags: runhidden; Tasks: associate; StatusMsg: "{cm:AssociatingFiles}"
; Starts the app again at the end of an update the app started itself (Check for Updates runs this setup with /RELAUNCH=1 and exits, so
; the Restart Manager has no app left to start again: /NORESTARTAPPLICATIONS keeps it from starting a second one). Not started for any
; other setup, and nowait, so that setup ends at once.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RelaunchRequested; StatusMsg: "{cm:StartingApp}"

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
