@echo off
chcp 65001 >nul
rem [ДОБАВЛЕНО 24.12.2026] собирает в arnur\готовая_программа\Станции\Копа
rem Запуск с любым параметром (build_exe.bat x) - без паузы в конце (так вызывает собрать_всё.bat)
set "OUT=%~dp0..\..\готовая_программа\Станции\Копа"
cd /d "%~dp0Kopa"
echo ===== Сборка Kopa.exe (win-x64, всё внутри, один файл) =====
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj
dotnet publish Kopa.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishProfile= -o "%OUT%"
if errorlevel 1 (
  echo.
  echo ===== ОШИБКА. Сфотографируйте/скопируйте текст выше и пришлите Claude =====
  if "%~1"=="" pause
  exit /b 1
)
del /q "%OUT%\*.pdb" 2>nul
rem схема и настройка: правленные рядом с exe не затираются (/xo - только если здесь новее)
rem схема - та, что правится в конструкторе (Редактор_05_11\Станции), копии здесь нет; новее там - берётся оттуда
robocopy "%~dp0..\..\готовая_программа\Редактор_05_11\Станции" "%OUT%" "Станция Копа.station.json" /xo /njh /njs /nfl /ndl >nul
robocopy "%~dp0." "%OUT%" *.settings.json /xo /njh /njs /nfl /ndl >nul
echo ===== ГОТОВО: %OUT%\Kopa.exe =====
if "%~1"=="" pause
exit /b 0
