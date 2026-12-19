param(
  [switch]$SkipInstaller,
  [string]$Runtime = "win-x64"
)
$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "GlassDeskWidget.csproj"
$publish = Join-Path $PSScriptRoot "publish"
$installer = Join-Path $PSScriptRoot "installer"
New-Item -ItemType Directory -Force -Path $publish,$installer | Out-Null

Write-Host "Publishing self-contained Windows app ($Runtime)..."
dotnet publish $project -c Release -r $Runtime --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o $publish

if ($SkipInstaller) {
  Write-Host "EXE created: $publish\GlassDeskWidget.exe"
  exit 0
}

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (!(Test-Path $iscc)) { $iscc = "$env:ProgramFiles\Inno Setup 6\ISCC.exe" }
if (!(Test-Path $iscc)) {
  throw "Inno Setup 6 not found. Install it from https://jrsoftware.org/isinfo.php, then rerun this script."
}
Write-Host "Building installer..."
& $iscc (Join-Path $PSScriptRoot "GlassDeskWidget.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }
Write-Host "Installer output: $installer\GlassDeskWidget-Setup.exe"
