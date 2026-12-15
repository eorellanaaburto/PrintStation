; Instalador de PrintStation 1.0.1 (Inno Setup 6)
; Compilar con: ISCC.exe installer\PrintStation.iss  (desde C:\BatchPrintStudio)
; Requiere el ejecutable portable D:\app\PrintStation-portable.exe (publicado como archivo único).

#define MyAppName "PrintStation"
#define MyAppVersion "1.0.1"
#define MyAppPublisher "Dev. Meinmundy"
#define MyAppExeName "PrintStation.exe"

[Setup]
AppId={{2DC3DA58-63CC-4266-A56A-3CD82C1656EC}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=D:\app
OutputBaseFilename=PrintStation-{#MyAppVersion}-setup
SetupIconFile=..\src\BatchPrintStudio.App\Assets\PrintStation.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
VersionInfoVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"; Flags: unchecked

[Files]
Source: "D:\app\PrintStation-portable.exe"; DestDir: "{app}"; DestName: "{#MyAppExeName}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Abrir {#MyAppName}"; Flags: nowait postinstall skipifsilent


