@echo off
chcp 65001 >nul
rem [ДОБАВЛЕНО 14.12.2026] собирает в arnur\готовая_программа\Станции\Перегон Жирен-Айгыр
rem Запуск с любым параметром (build_exe.bat x) - без паузы в конце (так вызывает собрать_всё.bat)
set "OUT=%~dp0..\..\готовая_программа\Станции\Перегон Жирен-Айгыр"
cd /d "%~dp0ZhirenAigyr"
echo ===== Сборка ZhirenAigyr.exe (win-x64, всё внутри, один файл) =====
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj
dotnet publish ZhirenAigyr.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishProfile= -o "%OUT%"
if errorlevel 1 (
  echo.
  echo ===== ОШИБКА. Сфотографируйте/скопируйте текст выше и пришлите Claude =====
  if "%~1"=="" pause
  exit /b 1
)
del /q "%OUT%\*.pdb" 2>nul
rem схема и настройка: правленные рядом с exe не затираются (/xo - только если здесь новее)
robocopy "%~dp0." "%OUT%" *.station.json *.settings.json /xo /njh /njs /nfl /ndl >nul
echo ===== ГОТОВО: %OUT%\ZhirenAigyr.exe =====
if "%~1"=="" pause
exit /b 0
