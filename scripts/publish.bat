@echo off
setlocal
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish.ps1" %*
if errorlevel 1 (
    echo.
    echo [ОШИБКА] Сборка завершилась неудачно. Проверьте установку .NET 10 SDK.
    pause
    exit /b 1
)
echo.
pause
