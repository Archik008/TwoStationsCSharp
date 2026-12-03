@echo off
chcp 65001 >nul
cd /d "%~dp0"
python -c "import serial" 2>nul || pip install pyserial
python "%~dp0python\akzht_servo_panel.py"
pause
