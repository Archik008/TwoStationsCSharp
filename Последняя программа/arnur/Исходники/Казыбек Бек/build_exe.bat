@echo off
chcp 65001 >nul
rem [ДОБАВЛЕНО 22.12.2026] собирает в arnur\готовая_программа\Станции\Казыбек Бек
rem Запуск с любым параметром (build_exe.bat x) - без паузы в конце (так вызывает собрать_всё.bat)
set "OUT=%~dp0..\..\готовая_программа\Станции\Казыбек Бек"
cd /d "%~dp0KazybekBek"
echo ===== Сборка KazybekBek.exe (win-x64, всё внутри, один файл) =====
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj
dotnet publish KazybekBek.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishProfile= -o "%OUT%"
if errorlevel 1 (
  echo.
  echo ===== ОШИБКА. Сфотографируйте/скопируйте текст выше и пришлите Claude =====
  if "%~1"=="" pause
  exit /b 1
)
del /q "%OUT%\*.pdb" 2>nul
rem схема и настройка: правленные рядом с exe не затираются (/xo - только если здесь новее)
rem схема — та же, что у «Станции по схеме» (её пишет Инструменты\SchemeGen), копии здесь нет
robocopy "%~dp0..\Станция по схеме\Станции" "%OUT%" "Станция Казыбек Бек.station.json" /xo /njh /njs /nfl /ndl >nul
robocopy "%~dp0." "%OUT%" *.settings.json /xo /njh /njs /nfl /ndl >nul
echo ===== ГОТОВО: %OUT%\KazybekBek.exe =====
if "%~1"=="" pause
exit /b 0
