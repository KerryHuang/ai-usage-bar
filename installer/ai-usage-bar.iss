; Windows 安裝程式（Inno Setup 6）。由 scripts\package-windows.ps1 呼叫，傳入 Version。
; 只裝給目前使用者，不需要系統管理員權限。

[Setup]
AppId={{D71018D3-F115-4837-A536-4D10C44337A5}
AppName=AI 用量小條
AppVersion={#Version}
AppPublisher=Kerry Huang
DefaultDirName={localappdata}\Programs\AiUsageBar
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\src\AiUsageBar.App\Assets\app.ico
UninstallDisplayIcon={app}\AiUsageBar.exe
OutputDir=..\artifacts
OutputBaseFilename=AiUsageBar-{#Version}-win-x64-setup
WizardStyle=modern
; 升級時小條多半正在執行：直接關掉，位置在拖曳當下就存好了
CloseApplications=force
RestartApplications=no

[Languages]
Name: "zhtw"; MessagesFile: "ChineseTraditional.isl"

[Files]
Source: "..\artifacts\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\AI 用量小條"; Filename: "{app}\AiUsageBar.exe"

[Registry]
; 安裝時不寫入；解除安裝時移除程式自己設的「開機時啟動」
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "AiUsageBar"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\AiUsageBar.exe"; Description: "立即執行 AI 用量小條"; Flags: nowait postinstall skipifsilent
; 自動更新是靜默安裝，裝完要把小條開回來
Filename: "{app}\AiUsageBar.exe"; Flags: nowait; Check: ShouldRelaunch

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM AiUsageBar.exe"; Flags: runhidden; RunOnceId: "StopApp"

[Code]
function ShouldRelaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;
