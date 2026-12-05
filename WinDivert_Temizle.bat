@ECHO OFF
:: Discord Smart Bypass - WinDivert surucu temizleyici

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

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\windivert_cleanup.ps1"
SET "CLEANUP_EXIT=%ERRORLEVEL%"
IF NOT "%CLEANUP_EXIT%"=="0" (
    echo.
    echo HATA: Temizlik tamamlanamadi. Yukaridaki mesaji kontrol edin.
)
echo.
echo Pencereyi kapatmak icin herhangi bir tusa basin.
pause >nul
exit /b %CLEANUP_EXIT%
