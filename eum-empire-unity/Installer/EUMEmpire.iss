; EUM BUSINESS EMPIRE 3D — Windows 설치 파일 스크립트 (Inno Setup 6)
; 1) Unity 메뉴 [EUM ▸ Windows 빌드 만들기]로 Builds\Windows 폴더를 만든 뒤
; 2) Inno Setup Compiler로 이 파일을 열고 Compile(Ctrl+F9) → Installer\Output\EUMEmpire-Setup.exe 생성

#define AppName "EUM BUSINESS EMPIRE 3D"
#define AppVersion "0.1.0"
#define AppExe "EUM Empire.exe"

[Setup]
AppId={{6E1F3C2A-8B4D-4E7A-9C51-3F0A2B7D9E11}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=EUM
DefaultDirName={autopf}\EUM Empire
DefaultGroupName={#AppName}
OutputDir=Output
OutputBaseFilename=EUMEmpire-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"

[Tasks]
Name: "desktopicon"; Description: "바탕 화면에 바로가기 만들기"; GroupDescription: "추가 작업:"

[Files]
Source: "..\Builds\Windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{#AppName} 제거"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "지금 실행"; Flags: nowait postinstall skipifsilent
