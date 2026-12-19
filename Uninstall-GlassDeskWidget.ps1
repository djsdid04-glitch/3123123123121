$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\GlassDeskWidget"
$startMenu = [Environment]::GetFolderPath("Programs")
$desktop = [Environment]::GetFolderPath("Desktop")
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GlassDeskWidget" -ErrorAction SilentlyContinue
Remove-Item (Join-Path $startMenu "Glass Desk Widget.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $desktop "Glass Desk Widget.lnk") -Force -ErrorAction SilentlyContinue
Get-Process GlassDeskWidget -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Glass Desk Widget removed."
