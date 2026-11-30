@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
  echo Install the .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0
  exit /b 1
)
if not exist dist mkdir dist
if exist "dist\KKS_VirtualTailor_v1.0.0_EXPERIMENTAL.zip" del /q "dist\KKS_VirtualTailor_v1.0.0_EXPERIMENTAL.zip"
echo Restoring public compile-time packages and building KKS Virtual Tailor...
dotnet restore "Source\KKSVirtualTailor.csproj" --configfile "NuGet.Config" > "build.log" 2>&1
if errorlevel 1 goto failed
dotnet build "Source\KKSVirtualTailor.csproj" -c Release --no-restore >> "build.log" 2>&1
if errorlevel 1 goto failed
if not exist "Source\bin\Release\net46\KKSVirtualTailor.dll" goto failed
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.IO.Compression; Add-Type -AssemblyName System.IO.Compression.FileSystem; $zip=[IO.Compression.ZipFile]::Open((Join-Path (Get-Location) 'dist\KKS_VirtualTailor_v1.0.0_EXPERIMENTAL.zip'),[IO.Compression.ZipArchiveMode]::Create); try { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path (Get-Location) 'Source\bin\Release\net46\KKSVirtualTailor.dll'),'BepInEx/plugins/KKSVirtualTailor/KKSVirtualTailor.dll') | Out-Null } finally { $zip.Dispose() }" >> "build.log" 2>&1
if errorlevel 1 goto failed
echo SUCCESS: dist\KKS_VirtualTailor_v1.0.0_EXPERIMENTAL.zip
echo Build success does not establish in-game compatibility.
exit /b 0
:failed
echo ERROR: Build or packaging failed. See build.log.
type build.log
exit /b 1
