@echo off
chcp 65001 >nul
rem Собирает все программы в папку готовая_программа (АКЖТ, Алгабас, Сервер, Преподаватель, ДНЦ, Машинист, Редактор станций, Станция по схеме, Бурундай, Жингильды, Казыбек Бек, Аксенгер, Перегон Жирен-Айгыр, Чемолган, Жирен-Айгыр, Перегон Чемолган-Аксенгир, Сортировочная, Студент)
call "%~dp0Исходники\АКЖТ\build_exe.bat" x || goto fail
call "%~dp0Исходники\Алгабас\build_exe.bat" x || goto fail
call "%~dp0Исходники\Сервер\build_exe.bat" x || goto fail
call "%~dp0Исходники\Преподаватель\build_exe.bat" x || goto fail
call "%~dp0Исходники\ДНЦ\build_exe.bat" x || goto fail
call "%~dp0Исходники\Машинист\build_exe.bat" x || goto fail
call "%~dp0Исходники\Редактор станций CSharp\build_exe.bat" x || goto fail
call "%~dp0Исходники\Станция по схеме\build_exe.bat" x || goto fail
call "%~dp0Исходники\Бурундай\build_exe.bat" x || goto fail
call "%~dp0Исходники\Жингильды\build_exe.bat" x || goto fail
call "%~dp0Исходники\Казыбек Бек\build_exe.bat" x || goto fail
call "%~dp0Исходники\Аксенгер\build_exe.bat" x || goto fail
call "%~dp0Исходники\Перегон Жирен-Айгыр\build_exe.bat" x || goto fail
call "%~dp0Исходники\Чемолган\build_exe.bat" x || goto fail
call "%~dp0Исходники\Жирен-Айгыр\build_exe.bat" x || goto fail
call "%~dp0Исходники\Чильбастау\build_exe.bat" x || goto fail
call "%~dp0Исходники\Перегон Чильбастау-Копа\build_exe.bat" x || goto fail
call "%~dp0Исходники\Копа\build_exe.bat" x || goto fail
call "%~dp0Исходники\Перегон Чемолган-Аксенгир\build_exe.bat" x || goto fail
call "%~dp0Исходники\Сортировочная\build_exe.bat" x || goto fail
call "%~dp0Исходники\Студент\build_exe.bat" x || goto fail
echo.
echo ===== ВСЁ СОБРАНО: папка готовая_программа =====
pause
exit /b 0
:fail
echo ===== ОШИБКА сборки, см. текст выше =====
pause
exit /b 1
