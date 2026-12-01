@echo off
setlocal
cd /d "%~dp0"
echo [GDE MeetingNotes] W05 statisztika - mesterseges tesztadat
echo  1 = tesztadat betoltese (A: 10 rekord, B: 3 rekord)
echo  2 = tesztadat torlese
set /p "W05CHOICE=Valasztas (1/2): "
if "%W05CHOICE%"=="2" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\11_W05_TESZTADAT.ps1" -Remove
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\11_W05_TESZTADAT.ps1"
)
set "RET=%ERRORLEVEL%"
if not "%RET%"=="0" echo [HIBA] Hibakod: %RET%
pause
exit /b %RET%
