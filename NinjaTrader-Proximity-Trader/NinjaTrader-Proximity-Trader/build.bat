@echo off
setlocal EnableExtensions DisableDelayedExpansion
if /i "%~1"=="--help" goto help
if /i "%~1"=="-h" goto help
if /i "%~1"=="/?" goto help
if not "%~2"=="" goto usageError

set "NT_BIN=%~1"
if not defined NT_BIN set "NT_BIN=C:\Program Files\NinjaTrader 8\bin"
for %%I in ("%NT_BIN%\.") do set "NT_BIN=%%~fI"

where dotnet.exe >nul 2>&1
if errorlevel 1 (
    echo ERROR: Install a .NET SDK and .NET Framework 4.8 Developer Pack. 1>&2
    exit /b 1
)
if not exist "%NT_BIN%\NinjaTrader.Client.dll" (
    echo ERROR: NinjaTrader.Client.dll was not found in "%NT_BIN%". 1>&2
    echo Usage: build.bat "D:\NinjaTrader 8\bin" 1>&2
    exit /b 1
)

dotnet build "%~dp0ProximityTrader.csproj" -c Release "-p:NinjaTraderBin=%NT_BIN%"
set "RESULT=%ERRORLEVEL%"
if not "%RESULT%"=="0" (
    echo ERROR: Build failed, exit code %RESULT%. 1>&2
    exit /b %RESULT%
)
if not exist "%~dp0bin\Release\net48\ProximityTrader.exe" (
    echo ERROR: Expected executable was not found. 1>&2
    exit /b 1
)
"%~dp0bin\Release\net48\ProximityTrader.exe" --self-test
if errorlevel 1 exit /b 1
echo Build successful: "%~dp0bin\Release\net48\ProximityTrader.exe"
exit /b 0

:help
echo Usage: build.bat ["NinjaTrader bin directory"]
echo Example: build.bat "D:\NinjaTrader 8\bin"
exit /b 0

:usageError
echo ERROR: Expected zero or one path argument. 1>&2
echo Usage: build.bat ["NinjaTrader bin directory"] 1>&2
exit /b 2
