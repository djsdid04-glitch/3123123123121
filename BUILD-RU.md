# Сборка EXE и установщика

Требуется Windows 11 x64, .NET 8 SDK; для инсталлятора дополнительно Inno Setup 6.

Автономный EXE:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\publish-and-installer.ps1 -SkipInstaller
```
Результат: `publish\GlassDeskWidget.exe`.

Установщик:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\publish-and-installer.ps1
```
Результат: `installer\GlassDeskWidget-Setup.exe`.

Публикация self-contained single-file под win-x64. В установщике доступны ярлык на рабочем столе и необязательный автозапуск. Скрипт сборки выполняется на Windows.
