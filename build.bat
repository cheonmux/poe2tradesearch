@echo off
chcp 65001 >nul
setlocal EnableExtensions
cd /d "%~dp0"

echo ============================================
echo   Poe2TradeSearch Release Build
echo ============================================
echo.

REM 1. Check and close running Poe2TradeSearch.exe to avoid file lock
tasklist /FI "IMAGENAME eq Poe2TradeSearch.exe" 2>nul | find /I "Poe2TradeSearch.exe" >nul
if not errorlevel 1 (
    echo [1/3] Closing running Poe2TradeSearch.exe...
    taskkill /F /IM Poe2TradeSearch.exe >nul 2>&1
    if errorlevel 1 (
        echo [WARN] Failed to close Poe2TradeSearch.exe.
        echo        If it is running as Administrator, please close it manually
        echo        or run build.bat as Administrator.
        echo.
    ) else (
        timeout /t 1 /nobreak >nul
    )
) else (
    echo [1/3] No running Poe2TradeSearch.exe detected.
)

REM 2. Locate MSBuild.exe
echo [2/3] Locating MSBuild.exe...
set "MSBUILD="

for /f "delims=" %%I in ('where msbuild.exe 2^>nul') do (
    if not defined MSBUILD set "MSBUILD=%%I"
)

if not defined MSBUILD set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not defined MSBUILD if exist "%VSWHERE%" call :FindViaVsWhere

if not defined MSBUILD call :FindMSBuild "18"
if not defined MSBUILD call :FindMSBuild "2022"
if not defined MSBUILD call :FindMSBuild "2019"
if not defined MSBUILD call :FindMSBuild "2017"

if not defined MSBUILD (
    echo.
    echo [ERROR] MSBuild.exe was not found.
    echo         Please install Visual Studio or Build Tools with .NET desktop build tools.
    echo.
    pause
    exit /b 1
)

echo       Found: %MSBUILD%
echo.

REM 3. Build Release
echo [3/3] Building Poe2TradeSearch.sln ^(Release / Any CPU^)...
echo.
"%MSBUILD%" "Poe2TradeSearch.sln" /p:Configuration=Release /p:Platform="Any CPU" /t:Build /v:minimal
set "BUILD_RESULT=%ERRORLEVEL%"

echo.
if not "%BUILD_RESULT%"=="0" (
    echo ============================================
    echo   [FAILED] Build failed. ^(Exit code: %BUILD_RESULT%^)
    echo ============================================
    echo.
    pause
    exit /b %BUILD_RESULT%
)

echo ============================================
echo   [SUCCESS] Build completed!
echo   Output: %~dp0bin\Release\Poe2TradeSearch.exe
echo ============================================
echo.
pause
exit /b 0

:FindViaVsWhere
for /f "usebackq delims=" %%I in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" 2^>nul`) do if not defined MSBUILD set "MSBUILD=%%I"
exit /b 0

:FindMSBuild
set "VSVER=%~1"
for %%E in (Community Professional Enterprise BuildTools) do call :CheckEdition "%%E"
exit /b 0

:CheckEdition
if defined MSBUILD exit /b 0
set "CANDIDATE=%ProgramFiles%\Microsoft Visual Studio\%VSVER%\%~1\MSBuild\Current\Bin\MSBuild.exe"
if exist "%CANDIDATE%" set "MSBUILD=%CANDIDATE%"
if defined MSBUILD exit /b 0
set "CANDIDATE=%ProgramFiles(x86)%\Microsoft Visual Studio\%VSVER%\%~1\MSBuild\Current\Bin\MSBuild.exe"
if exist "%CANDIDATE%" set "MSBUILD=%CANDIDATE%"
if defined MSBUILD exit /b 0
set "CANDIDATE=%ProgramFiles(x86)%\Microsoft Visual Studio\%VSVER%\%~1\MSBuild\15.0\Bin\MSBuild.exe"
if exist "%CANDIDATE%" set "MSBUILD=%CANDIDATE%"
exit /b 0
