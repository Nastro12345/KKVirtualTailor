@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
set "ROOT="
if exist "%~dp0game_path.txt" set /p "ROOT=" < "%~dp0game_path.txt"
:askpath
if defined ROOT echo Saved path: "%ROOT%"
echo Enter game root path containing CharaStudio.exe (Enter to reuse saved path).
set "NEWROOT="
set /p "NEWROOT=Path: "
if defined NEWROOT set "ROOT=%NEWROOT%"
if not defined ROOT goto wrongfolder
set "ROOT=%ROOT:"=%"
if not exist "%ROOT%\CharaStudio.exe" goto wrongfolder
tasklist /FI "IMAGENAME eq CharaStudio.exe" /NH 2>nul | find /I "CharaStudio.exe" >nul
if not errorlevel 1 goto running
set "MAN=%ROOT%\CharaStudio_Data\Managed"
set "CORE=%ROOT%\BepInEx\core"
set "DEST=%ROOT%\BepInEx\plugins\KKVirtualTailor"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocompiler
if not exist "%CORE%\BepInEx.dll" goto nocore
if not exist "%MAN%\UnityEngine.dll" goto nomanaged
if not exist "%CORE%\0Harmony.dll" goto nocore
if not exist "%~dp0Source\KKVirtualTailor.cs" goto nosource
if not exist "%~dp0build" mkdir "%~dp0build"
echo Compiling for installed CharaStudio...
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /optimize+ /codepage:65001 /out:"%~dp0build\KKVirtualTailor.dll" /reference:"%MAN%\mscorlib.dll" /reference:"%MAN%\System.dll" /reference:"%MAN%\System.Core.dll" /reference:"%MAN%\UnityEngine.dll" /reference:"%CORE%\BepInEx.dll" /reference:"%CORE%\0Harmony.dll" "%~dp0Source\KKVirtualTailor.cs" > "%~dp0build.log" 2>&1
if errorlevel 1 goto failed
tasklist /FI "IMAGENAME eq CharaStudio.exe" /NH 2>nul | find /I "CharaStudio.exe" >nul
if not errorlevel 1 goto running
if not exist "%DEST%" mkdir "%DEST%"
if exist "%DEST%\KKVirtualTailor.dll" (
  copy /Y "%DEST%\KKVirtualTailor.dll" "%DEST%\KKVirtualTailor.dll.bak" >> "%~dp0build.log" 2>&1
  if errorlevel 1 goto failed
)
copy /Y "%~dp0build\KKVirtualTailor.dll" "%DEST%\KKVirtualTailor.dll" >> "%~dp0build.log" 2>&1
if errorlevel 1 goto failed
> "%~dp0game_path.txt" <nul set /p "=%ROOT%"
echo.>> "%~dp0game_path.txt"
echo SUCCESS. Installed to BepInEx\plugins\KKVirtualTailor.
echo Start CharaStudio, select ONE character, press Ctrl+NumPad3.
pause
exit /b 0
:running
echo ERROR: CharaStudio is running. Close it completely and rerun this installer.
goto stop
:wrongfolder
echo ERROR: CharaStudio.exe not found. Enter the correct folder.
set "ROOT="
goto askpath
:nosource
echo ERROR: Source\KKVirtualTailor.cs not found. Extract the entire archive.
goto stop
:nocompiler
echo ERROR: .NET Framework v4 C# compiler was not found.
goto stop
:nocore
echo ERROR: BepInEx.dll or 0Harmony.dll not found in BepInEx\core.
goto stop
:nomanaged
echo ERROR: CharaStudio_Data\Managed\UnityEngine.dll not found.
goto stop
:failed
echo ERROR: Build or install failed. See build.log. Close Studio before replacing the DLL.
type "%~dp0build.log"
:stop
pause
exit /b 1
