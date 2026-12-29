# Run on Windows x64 with Inno Setup 6.7.4 and the Windows .NET Framework compiler.
[CmdletBinding()]
param(
    [string] $Iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $Iscc -PathType Leaf)) { throw 'Specify the installed Inno Setup 6 compiler with -Iscc.' }
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'The Windows .NET Framework compiler is missing.' }

$out = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
& $csc /nologo /target:winexe /optimize+ /platform:x64 /codepage:65001 /warnaserror+ "/out:$out\OllamaModel.exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $PSScriptRoot 'OllamaModel.cs')
if ($LASTEXITCODE -ne 0) { throw 'Ollama helper build failed.' }

& $Iscc /Qp "/DBuildDir=$out" (Join-Path $PSScriptRoot 'QueueSetup.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }

$file = Get-Item -LiteralPath (Join-Path $out 'SubtitleEdit-MKV-Queue-v1.0.0-win-x64-Setup.exe')
$sha = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha  $($file.Name)" | Set-Content -LiteralPath "$($file.FullName).sha256" -Encoding ascii
Write-Output $file.FullName
Write-Output $sha
