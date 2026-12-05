@ECHO OFF
:: Discord Smart Bypass - Recalibrate

NET SESSION >nul 2>&1
IF %ERRORLEVEL% NEQ 0 (
    SET "DISCORD_SMART_ELEVATE=%~f0"
    powershell -NoProfile -Command "Start-Process -FilePath $env:DISCORD_SMART_ELEVATE -Verb RunAs"
    IF ERRORLEVEL 1 (
        echo.
        echo HATA: Yonetici izni alinamadi. Yukaridaki hata mesajini kontrol edin.
        pause
        exit /b 1
    )
    exit /b 0
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\discord_smart.ps1" -ForceRecalibrate
IF ERRORLEVEL 1 (
    echo.
    echo HATA: Discord yeniden kalibrasyonu baslatilamadi.
    echo Ayrintilar yukarida ve lib\discord_log.txt dosyasinda gorulebilir.
    pause
    exit /b 1
)

echo.
echo Islem tamamlandi. Pencereyi kapatmak icin herhangi bir tusa basin.
pause >nul
