param(
    [switch]$Build,
    [switch]$NoAutostart
)
$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$publishDir = Join-Path $projectRoot "publish"
$exe = Join-Path $publishDir "GlassDeskWidget.exe"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\GlassDeskWidget"
$startMenu = [Environment]::GetFolderPath("Programs")
$startup = [Environment]::GetFolderPath("Startup")
$ws = New-Object -ComObject WScript.Shell

if ($Build) {
    Write-Host "Building GlassDeskWidget for Windows x64..." -ForegroundColor Cyan
    dotnet publish (Join-Path $projectRoot "GlassDeskWidget.csproj") -c Release -r win-x64 --self-contained true `
      -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
      -p:EnableCompressionInSingleFile=true -o $publishDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed. Check the build output above." }
}
if (!(Test-Path $exe)) {
    throw "Не найден $exe. Сначала выполните: dotnet publish .\GlassDeskWidget.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish"
}
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item (Join-Path $publishDir "*") $installDir -Recurse -Force
$installedExe = Join-Path $installDir "GlassDeskWidget.exe"

# Start Menu shortcut
$menuLink = $ws.CreateShortcut((Join-Path $startMenu "Glass Desk Widget.lnk"))
$menuLink.TargetPath = $installedExe
$menuLink.WorkingDirectory = $installDir
$menuLink.Save()

# Desktop shortcut
$desktop = [Environment]::GetFolderPath("Desktop")
$desktopLink = $ws.CreateShortcut((Join-Path $desktop "Glass Desk Widget.lnk"))
$desktopLink.TargetPath = $installedExe
$desktopLink.WorkingDirectory = $installDir
$desktopLink.Save()

# Optional current-user autostart
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (!$NoAutostart) {
    Set-ItemProperty -Path $runKey -Name "GlassDeskWidget" -Value "`"$installedExe`""
} else {
    Remove-ItemProperty -Path $runKey -Name "GlassDeskWidget" -ErrorAction SilentlyContinue
}

# Write uninstaller
$uninstallScript = Join-Path $installDir "Uninstall-GlassDeskWidget.ps1"
@'
$ErrorActionPreference = "SilentlyContinue"
$installDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$startMenu = [Environment]::GetFolderPath("Programs")
$desktop = [Environment]::GetFolderPath("Desktop")
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GlassDeskWidget"
Remove-Item (Join-Path $startMenu "Glass Desk Widget.lnk") -Force
Remove-Item (Join-Path $desktop "Glass Desk Widget.lnk") -Force
Start-Sleep -Milliseconds 500
Remove-Item $installDir -Recurse -Force
'@ | Set-Content -Path $uninstallScript -Encoding UTF8

Write-Host ""
Write-Host "Glass Desk Widget installed successfully." -ForegroundColor Green
Write-Host "Installed to: $installDir"
Write-Host "Start Menu and Desktop shortcuts created."
if (!$NoAutostart) { Write-Host "Autostart enabled for the current Windows user." }
Write-Host "To uninstall, run: $uninstallScript"
Start-Process $installedExe
