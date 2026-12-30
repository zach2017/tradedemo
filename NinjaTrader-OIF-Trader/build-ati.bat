@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "NT_BIN=%~1"
if not defined NT_BIN set "NT_BIN=C:\Program Files\NinjaTrader 8\bin"
for %%I in ("%NT_BIN%\.") do set "NT_BIN=%%~fI"
if not exist "%NT_BIN%\NinjaTrader.Client.dll" (
  echo NinjaTrader.Client.dll not found in "%NT_BIN%". 1>&2
  exit /b 1
)
dotnet build "%~dp0AtiStatusReader\AtiStatusReader.csproj" -c Release "-p:NinjaTraderBin=%NT_BIN%"
exit /b %ERRORLEVEL%
