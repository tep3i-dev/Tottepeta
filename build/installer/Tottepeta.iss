; Tottepeta のインストーラー（Inno Setup 6）。build/package.ps1 -Installer から呼ぶ。
; 管理者権限を要求せず（仕様§7）、ユーザーのフォルダ（%LOCALAPPDATA%\Programs\Tottepeta）に入れる。
; 同梱する ffmpeg（LGPL 版）は StageDir に入っている。

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef StageDir
  #error StageDir を /DStageDir=... で指定してください
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef OutputName
  #define OutputName "Tottepeta-" + AppVersion + "-setup"
#endif

[Setup]
; 同梱の違う版を入れ直しても同じアプリとして上書きする。
AppId={{6B7E3A2C-4F1D-4C8E-9A57-2E0F5D3B8C41}
AppName=Tottepeta
AppVersion={#AppVersion}
AppVerName=Tottepeta {#AppVersion}
PrivilegesRequired=lowest
DefaultDirName={autopf}\Tottepeta
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\Tottepeta.exe
SetupIconFile=..\..\src\Tottepeta.App\Assets\Tottepeta.ico
UninstallDisplayName=Tottepeta
; アプリが動いていたら閉じてから上書きする。
CloseApplications=yes
; 言語は Windows の表示言語で決める（日本語なら日本語、それ以外は英語）。
; 一致する言語が無いときだけ選ぶ画面が出て、[Languages] の先頭（英語）が選ばれている。
ShowLanguageDialog=auto
; 日本語だけだった版からの上書きでも、前回の言語を引き継がずに表示言語で決め直す。
UsePreviousLanguage=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; 同梱の違う版からの入れ直しで、古い ffmpeg が残らないようにする（none 版に入れ直したら PATH の ffmpeg を使う）。
Type: filesandordirs; Name: "{app}\ffmpeg"

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Tottepeta"; Filename: "{app}\Tottepeta.exe"
Name: "{autodesktop}\Tottepeta"; Filename: "{app}\Tottepeta.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Tottepeta.exe"; Description: "{cm:LaunchProgram,Tottepeta}"; Flags: nowait postinstall skipifsilent
