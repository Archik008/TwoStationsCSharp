@echo off
chcp 65001 >nul
rem [ДОБАВЛЕНО 01.12.2026] Сборка программы «Машинист» в общую папку arnur\готовая_программа\Машинист
rem Запуск с любым параметром (build_exe.bat x) - без паузы в конце (так вызывает собрать_всё.bat)
set "OUT=%~dp0..\..\готовая_программа\Машинист"
cd /d "%~dp0"
echo ===== Сборка Driver.exe (win-x64, всё внутри, один файл) =====
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj
dotnet publish Driver.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "%OUT%"
if errorlevel 1 (
  echo.
  echo ===== ОШИБКА. Сфотографируйте/скопируйте текст выше и пришлите Claude =====
  if "%~1"=="" pause
  exit /b 1
)
del /q "%OUT%\*.pdb" 2>nul
echo ===== ГОТОВО: %OUT%\Driver.exe =====
if "%~1"=="" pause
exit /b 0
