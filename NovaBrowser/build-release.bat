@echo off
setlocal EnableExtensions
cd /d "%~dp0"

rem NOVA Browser single-click Windows x64 release builder.
rem Installs the .NET 10 SDK locally for this Windows user if it is missing.
set "DOTNET_DIR=%LOCALAPPDATA%\NOVA-Browser-BuildTools\dotnet"
set "DOTNET_EXE=dotnet"

where dotnet >nul 2>&1
if errorlevel 1 goto install_sdk

dotnet --list-sdks 2>nul | findstr /B "10." >nul
if errorlevel 1 goto install_sdk
goto build

:install_sdk
echo.
echo [1/3] .NET 10 SDK bulunamadi. Kullanici klasorune kuruluyor...
echo Internet baglantisi gereklidir. Visual Studio kurulmasi gerekmez.
if not exist "%DOTNET_DIR%\dotnet.exe" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $p=Join-Path $env:TEMP 'dotnet-install-nova.ps1'; Invoke-WebRequest -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $p; & $p -Channel 10.0 -InstallDir '%DOTNET_DIR%' -NoPath"
  if errorlevel 1 goto fail
)
if not exist "%DOTNET_DIR%\dotnet.exe" goto fail
set "DOTNET_ROOT=%DOTNET_DIR%"
set "PATH=%DOTNET_DIR%;%PATH%"
"%DOTNET_DIR%\dotnet.exe" --list-sdks | findstr /B "10." >nul
if errorlevel 1 goto fail
set "DOTNET_EXE=%DOTNET_DIR%\dotnet.exe"

goto build

:build
echo.
echo [2/3] NOVA Browser bagimliliklari yukleniyor...
"%DOTNET_EXE%" restore NovaBrowser.csproj
if errorlevel 1 goto fail

echo.
echo [3/3] Windows x64 icin tek dosya EXE hazirlaniyor...
"%DOTNET_EXE%" publish NovaBrowser.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false
if errorlevel 1 goto fail

set "OUT=%~dp0bin\Release\net10.0-windows\win-x64\publish"
echo.
echo BASARILI! NOVA Browser hazir:
echo %OUT%\NOVA Browser.exe
echo.
echo Not: Tarayiciyi calistirmak icin Microsoft Edge WebView2 Runtime gerekir.
if exist "%OUT%\NOVA Browser.exe" start "" "%OUT%"
pause
exit /b 0

:fail
echo.
echo DERLEME TAMAMLANAMADI.
echo Internet baglantisini ve ekrandaki hata mesajini kontrol et.
echo Bu bilgisayarda Windows 10/11 64-bit gereklidir.
pause
exit /b 1
