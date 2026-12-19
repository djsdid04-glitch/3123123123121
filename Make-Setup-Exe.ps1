$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Join-Path $Root "GlassDeskWidget.csproj"
$Publish = Join-Path $Root "publish"
$DotnetHome = Join-Path $env:LOCALAPPDATA "GlassDeskWidget\dotnet"
$Dotnet = Join-Path $DotnetHome "dotnet.exe"
$InnoCandidates = @(
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
  "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

function Stop-Build([string]$Message) {
  Write-Host "`nОШИБКА: $Message" -ForegroundColor Red
  Read-Host "Нажмите Enter для закрытия"
  exit 1
}
function Find-ISCC {
  foreach ($candidate in $InnoCandidates) {
    if ($candidate -and (Test-Path $candidate)) { return $candidate }
  }
  $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
  if ($cmd) { return $cmd.Source }
  return $null
}

Write-Host "GLASS DESK WIDGET — ЛОКАЛЬНАЯ СБОРКА УСТАНОВЩИКА" -ForegroundColor Cyan
if (!(Test-Path $Project)) {
  Stop-Build "В папке не найден GlassDeskWidget.csproj. Распакуйте ВЕСЬ архив в одну папку."
}

# Install .NET 8 SDK for current user if needed
$sysDotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
if ($sysDotnet) { $Dotnet = $sysDotnet.Source }
if (!(Test-Path $Dotnet)) {
  Write-Host "`nСкачиваю и устанавливаю .NET 8 SDK для текущего пользователя..." -ForegroundColor Yellow
  New-Item -ItemType Directory -Force -Path $DotnetHome | Out-Null
  $dotnetInstaller = Join-Path $env:TEMP "dotnet-install-glassdesk.ps1"
  try {
    Invoke-WebRequest "https://dot.net/v1/dotnet-install.ps1" -OutFile $dotnetInstaller -UseBasicParsing
  } catch { Stop-Build "Не удалось загрузить .NET SDK installer. Проверьте подключение к интернету." }
  & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $dotnetInstaller -Channel 8.0 -Architecture x64 -InstallDir $DotnetHome
  if ($LASTEXITCODE -ne 0 -or !(Test-Path $Dotnet)) { Stop-Build "Не удалось установить .NET 8 SDK." }
}
$env:DOTNET_ROOT = Split-Path $Dotnet
$env:PATH = "$(Split-Path $Dotnet);$env:PATH"

# Find or install Inno Setup locally
$ISCC = Find-ISCC
if (!$ISCC) {
  Write-Host "`nInno Setup 6 не найден. Загружаю официальный установщик..." -ForegroundColor Yellow
  $innoInstaller = Join-Path $env:TEMP "innosetup-glassdesk.exe"
  try {
    Invoke-WebRequest "https://jrsoftware.org/download.php/is.exe" -OutFile $innoInstaller -UseBasicParsing
  } catch { Stop-Build "Не удалось загрузить Inno Setup с официального сайта." }
  $proc = Start-Process -FilePath $innoInstaller -ArgumentList "/VERYSILENT /CURRENTUSER /SUPPRESSMSGBOXES /NORESTART" -Wait -PassThru
  if ($proc.ExitCode -ne 0) { Stop-Build "Установка Inno Setup завершилась с кодом $($proc.ExitCode)." }
  $ISCC = Find-ISCC
}
if (!$ISCC) { Stop-Build "Не удалось найти ISCC.exe после установки Inno Setup." }

Push-Location $Root
try {
  Write-Host "`nВосстановление NuGet-пакетов..." -ForegroundColor Cyan
  & $Dotnet restore $Project
  if ($LASTEXITCODE -ne 0) { Stop-Build "dotnet restore завершился с ошибкой." }

  Write-Host "`nКомпиляция автономного приложения..." -ForegroundColor Cyan
  & $Dotnet publish $Project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $Publish
  if ($LASTEXITCODE -ne 0) { Stop-Build "Не удалось собрать приложение. Пришлите текст первой ошибки компилятора." }

  if (!(Test-Path (Join-Path $Publish "GlassDeskWidget.exe"))) {
    Stop-Build "После публикации не найден publish\GlassDeskWidget.exe."
  }

  Write-Host "`nСоздаю единый установщик Setup.exe..." -ForegroundColor Cyan
  & $ISCC (Join-Path $Root "GlassDeskWidget.iss")
  if ($LASTEXITCODE -ne 0) { Stop-Build "Inno Setup не смог скомпилировать установщик." }
} finally { Pop-Location }

$Setup = Join-Path $Root "installer\GlassDeskWidget-Setup.exe"
if (!(Test-Path $Setup)) { Stop-Build "Компиляция завершилась, но Setup.exe не найден." }
Write-Host "`nГОТОВО! УСТАНОВЩИК СОЗДАН:" -ForegroundColor Green
Write-Host $Setup -ForegroundColor Green
$launch = Read-Host "Открыть папку с установщиком? (Д/Н)"
if ($launch -match '^(Д|д|Y|y)$') { Start-Process explorer.exe -ArgumentList (Split-Path $Setup) }
Read-Host "Нажмите Enter для выхода"
