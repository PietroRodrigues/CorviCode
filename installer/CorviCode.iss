#define AppName "CorviCode"
#define AppPublisher "CorviCode"

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

#define AppExeName "CorviCode.cmd"

[Setup]
AppId={{6D3F9A10-7C42-4E8B-9A5D-2F1B0C3E4D56}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ChangesEnvironment=yes
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=installer
OutputBaseFilename=CorviCode-setup-{#AppVersion}-win-x64
UninstallDisplayIcon={app}\runtime\bun.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; Flags: unchecked

[Files]
Source: "payload\backend\*"; DestDir: "{app}\backend"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "payload\runtime\bun.exe"; DestDir: "{app}\runtime"; Flags: ignoreversion
Source: "payload\tui\dist\*"; DestDir: "{app}\tui\dist"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "payload\tui\node_modules\*"; DestDir: "{app}\tui\node_modules"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "payload\tui\package.json"; DestDir: "{app}\tui"; Flags: ignoreversion
Source: "payload\tui\bun.lock"; DestDir: "{app}\tui"; Flags: ignoreversion
Source: "payload\CorviCode.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\CorviCode-Service.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\CorviCode-Attach.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\bootstrap-ollama.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\START_HERE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "payload\.env.example"; DestDir: "{app}"; DestName: ".env.example"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Abrir o {#AppName} agora"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\artifacts"

[Code]
const
  WM_SETTINGCHANGE = $001A;

procedure NotifyEnvironmentChange;
begin
  PostMessage(HWND_BROADCAST, WM_SETTINGCHANGE, 0, 'Environment');
end;

function NormalizePathEntry(const Value: string): string;
var
  S: string;
begin
  S := Trim(Value);
  while (Length(S) > 0) and (S[Length(S)] = '\') do
    SetLength(S, Length(S) - 1);
  Result := S;
end;

function PathContainsEntry(const PathList, Entry: string): Boolean;
var
  Remaining, Item: string;
  SeparatorPos: Integer;
begin
  Result := False;
  Remaining := PathList;
  while Length(Remaining) > 0 do
  begin
    SeparatorPos := Pos(';', Remaining);
    if SeparatorPos > 0 then
    begin
      Item := Copy(Remaining, 1, SeparatorPos - 1);
      Delete(Remaining, 1, SeparatorPos);
    end
    else
    begin
      Item := Remaining;
      Remaining := '';
    end;
    if CompareText(NormalizePathEntry(Item), Entry) = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure AddToUserPath(const Entry: string);
var
  CurrentPath: string;
begin
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', CurrentPath) then
    CurrentPath := '';
  if PathContainsEntry(CurrentPath, Entry) then
    Exit;

  if (CurrentPath <> '') and (CurrentPath[Length(CurrentPath)] <> ';') then
    CurrentPath := CurrentPath + ';';
  CurrentPath := CurrentPath + Entry;

  if RegWriteStringValue(HKCU, 'Environment', 'Path', CurrentPath) then
    NotifyEnvironmentChange;
end;

procedure RemoveFromUserPath(const Entry: string);
var
  OriginalPath, Remaining, NewPath, Item: string;
  SeparatorPos: Integer;
begin
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', OriginalPath) then
    Exit;

  Remaining := OriginalPath;
  NewPath := '';
  while Length(Remaining) > 0 do
  begin
    SeparatorPos := Pos(';', Remaining);
    if SeparatorPos > 0 then
    begin
      Item := Copy(Remaining, 1, SeparatorPos - 1);
      Delete(Remaining, 1, SeparatorPos);
    end
    else
    begin
      Item := Remaining;
      Remaining := '';
    end;
    if CompareText(NormalizePathEntry(Item), Entry) <> 0 then
    begin
      if NewPath <> '' then
        NewPath := NewPath + ';';
      NewPath := NewPath + Item;
    end;
  end;

  if (NewPath <> OriginalPath) and
     RegWriteStringValue(HKCU, 'Environment', 'Path', NewPath) then
    NotifyEnvironmentChange;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    AddToUserPath(NormalizePathEntry(ExpandConstant('{app}')));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RemoveFromUserPath(NormalizePathEntry(ExpandConstant('{app}')));
end;
