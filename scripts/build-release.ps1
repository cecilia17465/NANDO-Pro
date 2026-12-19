param(
    [string]$Configuration = "Release",
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "source\host\NandoPro.csproj"
$bin = Join-Path $root "source\host\bin\$Configuration\net8.0-windows"
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $root "artifacts"
}
$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("NANDO-release-" + [guid]::NewGuid().ToString("N"))

& dotnet build $project -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

New-Item -ItemType Directory -Path (Join-Path $staging "Assets") -Force | Out-Null

foreach ($file in "NANDO.exe", "NANDO.dll", "NANDO.deps.json", "NANDO.runtimeconfig.json") {
    Copy-Item (Join-Path $bin $file) (Join-Path $staging $file) -Force
}
Copy-Item (Join-Path $bin "Assets\*.csv") (Join-Path $staging "Assets") -Force

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$zip = Join-Path $OutputDirectory "NANDO-3.5.0-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $zip
Remove-Item $staging -Recurse -Force

Write-Host "Release artifact created: $zip"
