@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
set "ROOT="
if exist game_path.txt set /p "ROOT=" < game_path.txt
if defined ROOT echo Saved Sunshine path: "%ROOT%"
set "NEWROOT="
set /p "NEWROOT=Enter Koikatsu Sunshine game root (Enter to reuse): "
if defined NEWROOT set "ROOT=%NEWROOT%"
if not defined ROOT goto wrongfolder
set "ROOT=%ROOT:"=%"
if not exist "%ROOT%\KoikatsuSunshine.exe" goto wrongfolder
if not exist "%ROOT%\CharaStudio.exe" goto wrongfolder
if not exist "%ROOT%\CharaStudio_Data\Managed\UnityEngine.CoreModule.dll" goto wrongfolder
if not exist "%ROOT%\BepInEx\core\BepInEx.dll" goto dependencies
if not exist "%ROOT%\BepInEx\core\0Harmony.dll" goto dependencies
where /r "%ROOT%\BepInEx\plugins" KKSAPI.dll >nul 2>&1
if errorlevel 1 goto dependencies
call :checkstudio
if errorlevel 1 goto running
call BUILD.cmd
if errorlevel 1 goto failed
call :checkstudio
if errorlevel 1 goto running
set "DEST=%ROOT%\BepInEx\plugins\KKSVirtualTailor"
if not exist "%DEST%" mkdir "%DEST%"
if errorlevel 1 goto failed
if exist "%DEST%\KKSVirtualTailor.dll" (
  copy /Y "%DEST%\KKSVirtualTailor.dll" "%DEST%\KKSVirtualTailor.dll.bak" >> build.log 2>&1
  if errorlevel 1 goto failed
)
copy /Y "Source\bin\Release\net46\KKSVirtualTailor.dll" "%DEST%\KKSVirtualTailor.dll" >> build.log 2>&1
if errorlevel 1 goto failed
> game_path.txt <nul set /p "=%ROOT%"
echo.>> game_path.txt
echo SUCCESS: Installed KKSVirtualTailor.dll. This port is experimental and untested.
echo Start Sunshine CharaStudio, select one character and press Ctrl+NumPad3.
pause
exit /b 0
:checkstudio
tasklist /FI "IMAGENAME eq CharaStudio.exe" /NH 2>nul | find /I "CharaStudio.exe" >nul
if not errorlevel 1 exit /b 1
exit /b 0
:wrongfolder
echo ERROR: Select the Sunshine game root, not original Koikatsu.
goto stop
:dependencies
echo ERROR: BepInEx 5, Harmony or KKSAPI is missing.
goto stop
:running
echo ERROR: Close CharaStudio before building or replacing the plugin.
goto stop
:failed
echo ERROR: Build or install failed. See build.log.
:stop
pause
exit /b 1
