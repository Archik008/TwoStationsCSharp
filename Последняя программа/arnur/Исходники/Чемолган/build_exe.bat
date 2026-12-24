@echo off
chcp 65001 >nul
rem [ДОБАВЛЕНО 22.12.2026] собирает в arnur\готовая_программа\Станции\Чемолган
rem Запуск с любым параметром (build_exe.bat x) - без паузы в конце (так вызывает собрать_всё.bat)
set "OUT=%~dp0..\..\готовая_программа\Станции\Чемолган"
cd /d "%~dp0Chemolgan"
echo ===== Сборка Chemolgan.exe (win-x64, всё внутри, один файл) =====
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj
dotnet publish Chemolgan.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishProfile= -o "%OUT%"
if errorlevel 1 (
  echo.
  echo ===== ОШИБКА. Сфотографируйте/скопируйте текст выше и пришлите Claude =====
  if "%~1"=="" pause
  exit /b 1
)
del /q "%OUT%\*.pdb" 2>nul
echo ===== ГОТОВО: %OUT%\Chemolgan.exe =====
if "%~1"=="" pause
exit /b 0
