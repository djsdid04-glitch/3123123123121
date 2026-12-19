АЛЬТЕРНАТИВНАЯ УСТАНОВКА GLASS DESK WIDGET (БЕЗ INNO SETUP)

Этот вариант не использует Inno Setup. Установка выполняется PowerShell-скриптом
в профиль текущего пользователя, права администратора не нужны.

1. Убедитесь, что рядом с Install-GlassDeskWidget.ps1 находится папка publish,
   а в ней GlassDeskWidget.exe.
2. Если publish ещё нет, откройте PowerShell в папке проекта и выполните:

   dotnet publish .\GlassDeskWidget.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\publish

3. Установите приложение:

   powershell -ExecutionPolicy Bypass -File .\Install-GlassDeskWidget.ps1

   Скрипт копирует приложение в:
   %LOCALAPPDATA%\Programs\GlassDeskWidget

   Создаёт ярлыки на рабочем столе и в меню Пуск, включает автозапуск
   для текущего пользователя и запускает приложение.

4. Чтобы установить без автозапуска:

   powershell -ExecutionPolicy Bypass -File .\Install-GlassDeskWidget.ps1 -NoAutostart

5. Удаление:

   powershell -ExecutionPolicy Bypass -File .\Uninstall-GlassDeskWidget.ps1

Важно: это установщик-скрипт, а не скомпилированный Setup.exe.
Сборка Windows EXE требует .NET SDK на Windows. В этом архиве нет готового
бинарника GlassDeskWidget.exe, если он ещё не собран в папке publish.
