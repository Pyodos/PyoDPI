@ECHO OFF
:: Discord Smart Bypass - Guvenli Kaldirici

NET SESSION >nul 2>&1
IF %ERRORLEVEL% NEQ 0 (
    SET "DISCORD_SMART_ELEVATE=%~f0"
    powershell -NoProfile -Command "Start-Process -FilePath $env:DISCORD_SMART_ELEVATE -Verb RunAs"
    IF ERRORLEVEL 1 (
        echo.
        echo HATA: Yonetici izni alinamadi.
        pause
        exit /b 1
    )
    exit /b 0
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\uninstall.ps1"
SET "UNINSTALL_EXIT=%ERRORLEVEL%"
IF NOT "%UNINSTALL_EXIT%"=="0" (
    echo.
    echo HATA: Kaldirma tamamlanamadi. Yukaridaki mesaji kontrol edin.
    pause
)
exit /b %UNINSTALL_EXIT%
