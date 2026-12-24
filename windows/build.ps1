# Builds the Windows app into dist\Agent Pet. Needs the .NET SDK.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'dist\Agent Pet'
$work = Join-Path $root 'dist\work'
Remove-Item $app -Recurse -Force -ErrorAction SilentlyContinue
New-Item $app, "$app\skins", "$app\collector", $work -ItemType Directory -Force | Out-Null

# The collector runs on a private copy of the official Python, so nothing has to be installed.
$python = 'python-3.14.11-embeddable-amd64.zip'
$checksum = '516a66eb4ac3e0ae7d3ec16ae637f7857b4e7e50bfd7655a66a3c483cfbc8c47'
if (-not (Test-Path "$work\$python")) {
  Invoke-WebRequest "https://www.python.org/ftp/python/3.14.11/$python" -OutFile "$work\$python" -UseBasicParsing
}
if ((Get-FileHash "$work\$python" -Algorithm SHA256).Hash -ne $checksum) { throw "$python does not match its checksum" }
Expand-Archive "$work\$python" "$app\python" -Force
# This Python only looks where its path file says.
Set-Content "$app\python\python314._pth" 'python314.zip', '.', '..\collector' -Encoding Ascii

Copy-Item "$root\collector\*.py" "$app\collector" -Exclude 'test_*'
Copy-Item "$root\skins\*" "$app\skins" -Recurse -Exclude '*.py'
Copy-Item "$root\LICENSE" "$app\LICENSE.txt"
Copy-Item "$root\skins\nai\setup.py" "$app\skins\nai\setup.py"
Copy-Item "$PSScriptRoot\Nai-Setup.cmd" "$app\Nai-Setup.cmd"

& "$app\python\python.exe" "$PSScriptRoot\pixels.py" $root "$app\skins\pixel.json"
if ($LASTEXITCODE) { throw 'The pixel theme was not read' }
& "$app\python\python.exe" "$PSScriptRoot\make_icon.py" $root "$PSScriptRoot\AgentPet.ico"
if ($LASTEXITCODE) { throw 'The icon was not made' }

# Both apps carry the same version number.
$version = [regex]::Match((Get-Content "$root\native\build.sh" -Raw), 'CFBundleShortVersionString</key><string>([\d.]+)').Groups[1].Value
dotnet build "$PSScriptRoot\AgentPet.csproj" -c Release -o "$work\app" "-p:Version=$version" --nologo -v minimal
if ($LASTEXITCODE) { throw 'The app did not build' }
Copy-Item "$work\app\AgentPet.exe" $app
if (Test-Path "$work\app\AgentPet.exe.config") { Copy-Item "$work\app\AgentPet.exe.config" $app }
Get-ChildItem $app | Format-Table Name, Length
