#define Package "SubtitleEdit-MKV-Queue-v1.0.0-win-x64"
#define Output "SubtitleEdit-MKV-Queue-v1.0.0-win-x64-Setup"
#define PackageUrl "https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.0.0/"
#define AppSHA "cb54189a6589d8ca59bcbf7b9dfd3af37aab479e15bcae908084a4e724079ddf"
#define MkvFile "mkvtoolnix-64-bit-104.0.7z"
#define MkvSHA "4d14b615819d2e106893d68114e45f7bbe8092dcb4c7c3599a0c0a52313321a9"
#define FFFile "ffmpeg-9.1-essentials_build.zip"
#define FFSHA "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd"
#define OllamaSHA "c9863bd8abebee1edc956b10513ee80e553e8a9e23c23b3b2ba342e9d4ffcd66"

[Setup]
AppId={{217D784A-0887-41E2-9B9B-F90D824194A1}
AppName=Subtitle Edit MKV Queue
AppVersion=1.0.0
AppPublisher=vjekoslavdiklic
AppPublisherURL=https://github.com/vjekoslavdiklic/subtitleedit
AppSupportURL=https://github.com/vjekoslavdiklic/subtitleedit#readme
AppUpdatesURL=https://github.com/vjekoslavdiklic/subtitleedit/releases
VersionInfoVersion=1.0.0.0
DefaultDirName={localappdata}\Programs\Subtitle Edit MKV Queue
DefaultGroupName=Subtitle Edit MKV Queue
DisableProgramGroupPage=yes
DisableDirPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
UninstallDisplayIcon={app}\SubtitleEdit.exe
SetupIconFile=..\..\src\ui\SE.ico
OutputDir={#BuildDir}
OutputBaseFilename={#Output}
WizardStyle=modern
WizardSizePercent=118
ArchiveExtraction=full
Compression=lzma2
SolidCompression=yes
CloseApplications=no
LicenseFile=..\..\LICENSE
ShowLanguageDialog=no

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#BuildDir}\OllamaModel.exe"; Flags: dontcopy
Source: "{tmp}\app\{#Package}\*"; DestDir: "{app}"; Flags: external ignoreversion recursesubdirs; ExternalSize: 289000000
Source: "{tmp}\mkv\mkvtoolnix\*"; DestDir: "{app}\tools\mkvtoolnix"; Flags: external ignoreversion recursesubdirs; ExternalSize: 200000000; Check: InstallMkv
Source: "{tmp}\ffmpeg\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe"; DestDir: "{app}\tools"; Flags: external ignoreversion; ExternalSize: 110590976; Check: InstallFFmpeg
Source: "{tmp}\ffmpeg\ffmpeg-9.1-essentials_build\LICENSE"; DestDir: "{app}\tools"; DestName: "FFmpeg-LICENSE.txt"; Flags: external ignoreversion; ExternalSize: 35147; Check: InstallFFmpeg

[Icons]
Name: "{group}\Subtitle Edit MKV Queue"; Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"
Name: "{group}\Queue guide"; Filename: "{app}\README.md"
Name: "{autodesktop}\Subtitle Edit MKV Queue"; Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"; Description: "Open Subtitle Edit MKV Queue"; Flags: nowait postinstall skipifsilent

[Code]
var
  Progress: TOutputProgressWizardPage;
  NeedMkv, NeedFFmpeg, NeedOllama: Boolean;
  Ollama, Mkv, FFmpeg: String;
  ModelStatus: Integer;

function InstallMkv: Boolean;
begin
  Result := NeedMkv;
end;

function InstallFFmpeg: Boolean;
begin
  Result := NeedFFmpeg;
end;

function Temp(const FileName: String): String;
begin
  Result := ExpandConstant('{tmp}\') + FileName;
end;

function SearchPath(const FileName: String): String;
var
  Dirs, Dir: String;
  Cut: Integer;
begin
  Result := '';
  Dirs := GetEnv('PATH') + ';';
  while Dirs <> '' do begin
    Cut := Pos(';', Dirs);
    Dir := RemoveQuotes(Trim(Copy(Dirs, 1, Cut-1)));
    Delete(Dirs, 1, Cut);
    if (Length(Dir) >= 3) and (Copy(Dir, 2, 2) = ':\') then
      if FileExists(AddBackslash(Dir) + FileName) then begin
        Result := AddBackslash(Dir) + FileName;
        Exit;
      end;
  end;
end;

function FindOllama: String;
var
  Folder: String;
begin
  Result := ExpandConstant('{localappdata}\Programs\Ollama\ollama.exe');
  if FileExists(Result) then Exit;
  if RegQueryStringValue(HKCU,
     'Software\Microsoft\Windows\CurrentVersion\Uninstall\{44E83376-CE68-45EB-8FC1-393500EB558C}_is1',
     'InstallLocation', Folder) then begin
    Result := AddBackslash(Folder) + 'ollama.exe';
    if FileExists(Result) then Exit;
  end;
  Result := ExpandConstant('{pf64}\Ollama\ollama.exe');
  if not FileExists(Result) then Result := SearchPath('ollama.exe');
end;

function FindTool(const FileName: String): String;
begin
  Result := AddBackslash(WizardDirValue) + FileName;
  if FileExists(Result) then Exit;
  Result := AddBackslash(WizardDirValue) + 'tools\' + FileName;
  if FileExists(Result) then Exit;
  Result := AddBackslash(WizardDirValue) + 'tools\mkvtoolnix\' + FileName;
  if FileExists(Result) then Exit;
  Result := ExpandConstant('{pf64}\MKVToolNix\') + FileName;
  if not FileExists(Result) then Result := SearchPath(FileName);
end;

function ModelTool(const Args: String): Integer;
var
  ShowMode: Integer;
begin
  ShowMode := SW_HIDE;
  if Pos('install ', Args) = 1 then ShowMode := SW_SHOWNORMAL;
  if not Exec(Temp('OllamaModel.exe'), Args, ExpandConstant('{tmp}'), ShowMode,
      ewWaitUntilTerminated, Result) then
    RaiseException('Could not start the Ollama setup helper. ' + SysErrorMessage(Result));
end;

procedure Detect;
begin
  Mkv := FindTool('mkvmerge.exe');
  FFmpeg := FindTool('ffmpeg.exe');
  Ollama := FindOllama;
  ModelStatus := ModelTool('probe');
  NeedMkv := Mkv = '';
  NeedFFmpeg := FFmpeg = '';
  NeedOllama := (Ollama = '') and (ModelStatus = 2);
  Log(Format('Dependency check: MKVToolNix=%s FFmpeg=%s Ollama=%s model probe=%d', [Mkv, FFmpeg, Ollama, ModelStatus]));
end;

procedure InitializeWizard;
begin
  ExtractTemporaryFile('OllamaModel.exe');
  Progress := CreateOutputProgressPage('Setting up the translation queue', 'Please keep Setup open.');
end;

function Plan(const Missing: Boolean; const Size: String): String;
begin
  if Missing then Result := 'Install if missing   ' + Size
  else Result := 'Use existing installation';
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  ModelPlan: String;
begin
  Detect;
  if ModelStatus = 0 then ModelPlan := 'Use installed model'
  else ModelPlan := 'Pull with Ollama if missing (about 6.6 GB)';
  Result := MemoDirInfo + NewLine + NewLine +
    'Subtitle Edit MKV Queue   120 MB' + NewLine +
    'MKVToolNix   ' + Plan(NeedMkv, '(32 MB)') + NewLine +
    'FFmpeg   ' + Plan(NeedFFmpeg, '(119 MB)') + NewLine +
    'Ollama   ' + Plan(NeedOllama, '(2.1 GB)') + NewLine +
    'Qwen 3.5   ' + ModelPlan + NewLine + NewLine +
    'Setup downloads missing packages, starts local Ollama and checks qwen3.5:latest. ' +
    'Allow at least 16 GB free for a new installation. Ollama and its models remain available after uninstalling the queue.';
  if MemoTasksInfo <> '' then Result := Result + NewLine + NewLine + MemoTasksInfo;
end;

// Only use a local archive when its content matches the release pin.
procedure Package(const Url, Name, Hash: String);
var
  Local, Mode: String;
  Details: AnsiString;
  Code: Integer;
begin
  Progress.SetText('Preparing ' + Name, 'Verifying the package before use.');
  if FileExists(Temp(Name)) and (CompareText(GetSHA256OfFile(Temp(Name)), Hash) = 0) then Exit;
  Local := ExpandConstant('{src}\') + Name;
  if FileExists(Local) and (CompareText(GetSHA256OfFile(Local), Hash) = 0) then begin
    if not CopyFile(Local, Temp(Name), False) then RaiseException('Cannot stage ' + Name);
    Log('Verified local package ' + Name);
  end else begin
    Log('Downloading ' + Name);
    if WizardSilent then Mode := 'silent' else Mode := 'install';
    Code := ModelTool(Mode + ' "' + Url + '" "' + Temp(Name) + '" ' + Hash + ' "' + Temp('download-error.txt') + '"');
    if Code <> 0 then begin
      if LoadStringFromFile(Temp('download-error.txt'), Details) then
        RaiseException(Name + ' — ' + UTF8Decode(Details));
      RaiseException('Could not download ' + Name + '. Check the connection and retry.');
    end;
  end;
  if CompareText(GetSHA256OfFile(Temp(Name)), Hash) <> 0 then RaiseException('Checksum mismatch for ' + Name);
end;

procedure DownloadPackages;
begin
  Package('{#PackageUrl}{#Package}.zip', '{#Package}.zip', '{#AppSHA}');
  if NeedMkv then
    Package('https://mkvtoolnix.download/windows/releases/104.0/{#MkvFile}', '{#MkvFile}', '{#MkvSHA}');
  if NeedFFmpeg then
    Package('https://github.com/GyanD/codexffmpeg/releases/download/9.1/{#FFFile}', '{#FFFile}', '{#FFSHA}');
  if NeedOllama then
    Package('https://github.com/ollama/ollama/releases/download/v0.40.26/OllamaSetup.exe',
      'OllamaSetup.exe', '{#OllamaSHA}');
end;

procedure Step(const Text: String; const Index: Integer);
begin
  Log(Text);
  Progress.SetText(Text, '');
  Progress.SetProgress(Index, 5);
end;

procedure Unpack(const Name, Folder: String);
begin
  if not ForceDirectories(Temp(Folder)) then RaiseException('Cannot create staging directory.');
  ExtractArchive(Temp(Name), Temp(Folder), '', True, nil);
end;

procedure TestTool(const Path, Param: String);
var
  Code: Integer;
begin
  if not Exec(Path, Param, ExtractFileDir(Path), SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    RaiseException('Unable to run ' + Path + '. Check the installation and retry.');
end;

procedure ConfigureOllama(var NeedsRestart: Boolean);
var
  Code: Integer;
  Mode: String;
  Details: AnsiString;
begin
  if NeedOllama then begin
    Step('Installing Ollama for the current user…', 3);
    if not Exec(Temp('OllamaSetup.exe'), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-',
        ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      RaiseException('Unable to start Ollama Setup. ' + SysErrorMessage(Code));
    if Code = 3010 then NeedsRestart := True;
    if Code <> 0 then RaiseException(Format('Ollama Setup returned %d. Restart if needed and retry.', [Code]));
    Ollama := FindOllama;
  end;
  Step('Checking Ollama and qwen3.5:latest…', 4);
  if WizardSilent then Mode := 'silent' else Mode := 'install';
  Code := ModelTool(Mode + ' "' + Ollama + '" "' + Temp('model-error.txt') + '"');
  if Code <> 0 then begin
    if LoadStringFromFile(Temp('model-error.txt'), Details) then
      RaiseException(UTF8Decode(Details) + #13#10 + 'Check Ollama and your internet connection, then retry.');
    RaiseException('Could not set up qwen3.5:latest. Check Ollama on port 11434 and retry.');
  end;
  Step('Local translation is ready.', 5);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  try
    Detect;
    if (ModelStatus <> 0) and (ModelStatus <> 2) and (ModelStatus <> 3) then
      RaiseException('Could not query local Ollama. Check the service on port 11434.');
    Progress.Show;
    try
      DownloadPackages;
      Step('Extracting Subtitle Edit…', 0);
      Unpack('{#Package}.zip', 'app');
      if not FileExists(Temp('app\{#Package}\SubtitleEdit.exe')) then
        RaiseException('Missing application executable in the release archive.');
      Step('Checking MKVToolNix…', 1);
      if NeedMkv then begin
        Unpack('{#MkvFile}', 'mkv');
        Mkv := Temp('mkv\mkvtoolnix\mkvmerge.exe');
      end;
      TestTool(Mkv, '--version');
      Step('Checking FFmpeg…', 2);
      if NeedFFmpeg then begin
        Unpack('{#FFFile}', 'ffmpeg');
        FFmpeg := Temp('ffmpeg\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe');
      end;
      TestTool(FFmpeg, '-version');
      ConfigureOllama(NeedsRestart);
    finally
      Progress.Hide;
    end;
  except
    Result := GetExceptionMessage;
    Log('Preparation stopped: ' + Result);
  end;
end;
