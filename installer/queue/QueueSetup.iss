#define Package "SubtitleEdit-MKV-Queue-v1.1.0-win-x64"
#define Output Package + "-Setup"
#define PackageUrl "https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/"
#define AppSHA "8d3945623f45505e61998f15291ee7013c8b9ccb124c09cf57d216b8ef6aaca1"
#define CpuFile "whisper-blas-bin-x64.zip"
#define CpuSHA "98a4691eb23a3a2afe91b0773bea5b2b4bcd5e7432a49e588724e84268711f11"
#define VulkanFile "whisper-vulkan-x64.zip"
#define VulkanSHA "5cb0a2545a51bc2a48804164fbef4d7f1709c5de4764712c68d9940d1e9823ea"
#define VadFile "ggml-silero-v6.2.0.zip"
#define VadSHA "ff4b49d759c5f770848c6456fbefd540f18c9d960978c375bca417e174884b8e"
#define SpeechModel "large-v3-turbo.bin"
#define SpeechSHA "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69"
#define VcSHA "7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835"
#define MkvFile "mkvtoolnix-64-bit-104.0.7z"
#define MkvSHA "4d14b615819d2e106893d68114e45f7bbe8092dcb4c7c3599a0c0a52313321a9"
#define FFFile "ffmpeg-9.1-essentials_build.zip"
#define FFSHA "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd"
#define OllamaSHA "c9863bd8abebee1edc956b10513ee80e553e8a9e23c23b3b2ba342e9d4ffcd66"

[Setup]
AppId={{217D784A-0887-41E2-9B9B-F90D824194A1}
AppName=Subtitle Edit MKV Queue
AppVersion=1.1.0
AppPublisher=vjekoslavdiklic
AppPublisherURL=https://github.com/vjekoslavdiklic/subtitleedit
AppSupportURL=https://github.com/vjekoslavdiklic/subtitleedit#readme
AppUpdatesURL=https://github.com/vjekoslavdiklic/subtitleedit/releases
VersionInfoVersion=1.1.0.0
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
Source: "{tmp}\cpu\Release\whisper-cli.exe"; DestDir: "{app}\SpeechToText\Cpp"; Flags: external ignoreversion; ExternalSize: 500736
Source: "{tmp}\cpu\Release\*.dll"; DestDir: "{app}\SpeechToText\Cpp"; Excludes: "llama.dll,parakeet.dll,SDL2.dll"; Flags: external ignoreversion; ExternalSize: 90000000
Source: "{tmp}\cpu\Release\.installed.sha256"; DestDir: "{app}\SpeechToText\Cpp"; Flags: external ignoreversion; ExternalSize: 100
Source: "{tmp}\vulkan\whisper-cli.exe"; DestDir: "{app}\SpeechToText\CppVulkan"; Flags: external ignoreversion; ExternalSize: 500736
Source: "{tmp}\vulkan\*.dll"; DestDir: "{app}\SpeechToText\CppVulkan"; Flags: external ignoreversion; ExternalSize: 47000000
Source: "{tmp}\vulkan\.installed.sha256"; DestDir: "{app}\SpeechToText\CppVulkan"; Flags: external ignoreversion; ExternalSize: 100
Source: "{tmp}\vad\ggml-silero-v6.2.0.bin"; DestDir: "{app}\SpeechToText\Cpp"; Flags: external ignoreversion; ExternalSize: 885098
Source: "{tmp}\vad\ggml-silero-v6.2.0.bin"; DestDir: "{app}\SpeechToText\CppVulkan"; Flags: external ignoreversion; ExternalSize: 885098
Source: "{tmp}\ggml-{#SpeechModel}"; DestDir: "{app}\SpeechToText\Cpp\Models"; DestName: "{#SpeechModel}"; Flags: external ignoreversion; ExternalSize: 1624555275; Check: InstallSpeechModel

[Icons]
Name: "{group}\Subtitle Edit MKV Queue"; Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"
Name: "{group}\Queue guide"; Filename: "{app}\README.md"
Name: "{autodesktop}\Subtitle Edit MKV Queue"; Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\SubtitleEdit.exe"; WorkingDir: "{app}"; Description: "Open Subtitle Edit MKV Queue"; Flags: nowait postinstall skipifsilent

[Code]
var
  Progress: TOutputProgressWizardPage;
  NeedMkv, NeedFFmpeg, NeedOllama, NeedVC, NeedSpeechModel: Boolean;
  Ollama, Mkv, FFmpeg: String;
  ModelStatus: Integer;

function InstallSpeechModel: Boolean;
begin
  Result := NeedSpeechModel;
end;

function HasRuntime: Boolean;
var
  Version: Int64;
begin
  Result := GetPackedVersion(ExpandConstant('{sys}\msvcp140.dll'), Version) and
    (ComparePackedVersion(Version, PackVersionComponents(14, 50, 0, 0)) >= 0) and
    FileExists(ExpandConstant('{sys}\vcruntime140.dll')) and
    FileExists(ExpandConstant('{sys}\vcruntime140_1.dll')) and
    FileExists(ExpandConstant('{sys}\vcomp140.dll'));
end;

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
  NeedVC := not HasRuntime;
  NeedSpeechModel := not FileExists(AddBackslash(WizardDirValue) + 'SpeechToText\Cpp\Models\{#SpeechModel}');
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
  Progress := CreateOutputProgressPage('Setting up local transcription and translation', 'Please keep Setup open.');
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
    'Whisper CPU + Vulkan and speech detection   38 MB' + NewLine +
    'Whisper Large v3 Turbo   Verify or download (1.62 GB)' + NewLine +
    'Visual C++ x64   ' + Plan(NeedVC, '(19 MB, may require admin approval)') + NewLine +
    'MKVToolNix   ' + Plan(NeedMkv, '(32 MB)') + NewLine +
    'FFmpeg   ' + Plan(NeedFFmpeg, '(119 MB)') + NewLine +
    'Ollama   ' + Plan(NeedOllama, '(2.1 GB)') + NewLine +
    'Qwen 3.5   ' + ModelPlan + NewLine + NewLine +
    'Setup downloads missing packages, starts local Ollama and checks qwen3.5:latest. ' +
    'Allow at least 20 GB free for a new installation. Ollama and its models remain available after uninstalling the queue.';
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
  if NeedVC then
    Package('https://download.visualstudio.microsoft.com/download/pr/c5d455ba-0384-409f-a5c4-c8faba4b0205/{#VcSHA}/VC_redist.x64.exe',
      'VC_redist.x64.exe', '{#VcSHA}');
  Package('https://github.com/ggml-org/whisper.cpp/releases/download/b5907/{#CpuFile}', '{#CpuFile}', '{#CpuSHA}');
  Package('https://github.com/SubtitleEdit/support-files/releases/download/whispercpp-197/{#VulkanFile}', '{#VulkanFile}', '{#VulkanSHA}');
  Package('https://github.com/SubtitleEdit/support-files/releases/download/whispercpp-184/{#VadFile}', '{#VadFile}', '{#VadSHA}');
  if NeedSpeechModel then
    Package('https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-{#SpeechModel}',
      'ggml-{#SpeechModel}', '{#SpeechSHA}');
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
  Progress.SetProgress(Index, 7);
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

procedure ConfigureWhisper(var NeedsRestart: Boolean);
var
  Code: Integer;
begin
  if NeedVC then begin
    Step('Installing Microsoft Visual C++ x64 runtime…', 3);
    if not Exec(Temp('VC_redist.x64.exe'), '/install /quiet /norestart',
        ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      RaiseException('Could not launch the Visual C++ installer. ' + SysErrorMessage(Code));
    if Code = 3010 then NeedsRestart := True
    else if Code <> 0 then
      RaiseException(Format('Visual C++ setup returned %d. Install or repair the x64 runtime and retry.', [Code]));
    if not HasRuntime then
      RaiseException('Visual C++ runtime unavailable. Restart Windows and retry setup.');
  end;
  Step('Checking Whisper for CPU and Vulkan…', 4);
  Unpack('{#CpuFile}', 'cpu');
  Unpack('{#VulkanFile}', 'vulkan');
  Unpack('{#VadFile}', 'vad');
  TestTool(Temp('cpu\Release\whisper-cli.exe'), '--help');
  TestTool(Temp('vulkan\whisper-cli.exe'), '--help');
  if not SaveStringToFile(Temp('cpu\Release\.installed.sha256'), 'WhisperCpp.Windows.Blas' + #13#10 + '{#CpuSHA}', False)
    or not SaveStringToFile(Temp('vulkan\.installed.sha256'), 'WhisperCpp.Windows.Vulkan' + #13#10 + '{#VulkanSHA}', False) then
    RaiseException('Unable to write the Whisper version records.');
end;

procedure ConfigureOllama(var NeedsRestart: Boolean);
var
  Code: Integer;
  Mode: String;
  Details: AnsiString;
begin
  if NeedOllama then begin
    Step('Installing Ollama for the current user…', 5);
    if not Exec(Temp('OllamaSetup.exe'), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-',
        ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      RaiseException('Unable to start Ollama Setup. ' + SysErrorMessage(Code));
    if Code = 3010 then NeedsRestart := True;
    if Code <> 0 then RaiseException(Format('Ollama Setup returned %d. Restart if needed and retry.', [Code]));
    Ollama := FindOllama;
  end;
  Step('Checking Ollama and qwen3.5:latest…', 6);
  if WizardSilent then Mode := 'silent' else Mode := 'install';
  Code := ModelTool(Mode + ' "' + Ollama + '" "' + Temp('model-error.txt') + '"');
  if Code <> 0 then begin
    if LoadStringFromFile(Temp('model-error.txt'), Details) then
      RaiseException(UTF8Decode(Details) + #13#10 + 'Check Ollama and your internet connection, then retry.');
    RaiseException('Could not set up qwen3.5:latest. Check Ollama on port 11434 and retry.');
  end;
  Step('Local transcription and translation are ready.', 7);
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
      if not NeedSpeechModel then begin
        Progress.SetText('Checking the existing Whisper model…', 'Verifying SHA-256.');
        NeedSpeechModel := CompareText(GetSHA256OfFile(AddBackslash(WizardDirValue) +
          'SpeechToText\Cpp\Models\{#SpeechModel}'), '{#SpeechSHA}') <> 0;
        if not NeedSpeechModel then Log('Reusing verified Whisper Large v3 Turbo model.');
      end;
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
      ConfigureWhisper(NeedsRestart);
      ConfigureOllama(NeedsRestart);
    finally
      Progress.Hide;
    end;
  except
    Result := GetExceptionMessage;
    Log('Preparation stopped: ' + Result);
  end;
end;
