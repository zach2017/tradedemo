# NinjaTrader MNQ Reader

Windows x64 console application for NinjaTrader 8 Desktop using its installed managed SDK, `NinjaTrader.Client.dll`. No broker order APIs are called.

## 1. Prepare NinjaTrader

1. Launch NinjaTrader 8 on the Windows computer where you will run this app.
2. Control Center > Tools > Settings (called Options in some older releases) > Automated trading interface.
3. Turn on AT Interface and set Server port to **7777**.
4. Connect your market data provider. Open an MNQ chart or Market Analyzer and confirm its last price is updating. A simulated trading account alone is not a live market data subscription.
5. Check the contract symbol in NinjaTrader. Default is **MNQ 03-27**, an example for December 2026. Override whenever your selected contract rolls over. There is no automatic expiry detection.

Verify the local listener with PowerShell:

    Test-NetConnection localhost -Port 7777

A successful TCP probe means a port is reachable, not that market data is connected. Keep the ATI on a trusted local computer; do not port-forward it or expose it publicly.

## 2. Build

Install the .NET SDK or Visual Studio with .NET desktop development, plus the .NET Framework 4.8 Developer Pack if needed. NinjaTrader recommends .NET Framework 4.8 for this client.

Open Windows Command Prompt (cmd.exe) inside the extracted project folder. Build using:

    build.bat

Or pass a different NinjaTrader installation bin directory:

    build.bat "D:\NinjaTrader 8\bin"

The batch script checks for the .NET SDK and SDK DLL, builds in Release mode, and returns a nonzero exit code on failure. Use `build.bat --help` to see its usage.

PowerShell is also supported. Open PowerShell inside the extracted NinjaTrader-MNQ-Reader folder:

    .\build.ps1

If the NinjaTrader DLL is installed at another location:

    .\build.ps1 -NinjaTraderBin "D:\NinjaTrader 8\bin"

Or build without the script:

    dotnet build -c Release

Visual Studio users can open MnqReader.csproj directly and build Release. The DLL is referenced from the actual local installation and copied into the build output. It is deliberately not bundled in this ZIP.

## 3. Read the current quote once

From Windows Command Prompt:

    run.bat 7777
    run.bat 7777 "MNQ 03-27"

The first positional argument is the ATI port (defaults to 7777). The second is the contract (defaults to MNQ 03-27). Change either when needed, and make sure the port matches the NinjaTrader ATI settings. The script works from any current directory if called using its full path. It passes the application's exit code back to cmd.exe.

Optional single-quote JSON:

    run.bat 7777 "MNQ 03-27" "" json

Or run the executable directly:

    .\bin\Release\net48\MnqReader.exe --instrument "MNQ 03-27"

This exits after getting a valid last-traded price. It waits up to 30 seconds for connection, then up to 30 seconds for the first valid last price (not including any blocking time inside a DLL call).

## 4. Poll continuously

From Windows Command Prompt, supply the third positional argument in seconds:

    run.bat 7777 "MNQ 03-27" 1
    run.bat 7777 "MNQ 03-27" 30
    run.bat 7777 "MNQ 03-27" 30 json

The fourth argument, `json`, enables JSON output. Use `run.bat --help` to display usage.

Or run the executable directly:

    .\bin\Release\net48\MnqReader.exe --instrument "MNQ 03-27" --watch --interval 1

To poll every 30 seconds and return JSON (one object per successful poll):

    .\bin\Release\net48\MnqReader.exe --instrument "MNQ 03-27" --watch --interval 30 --json

Press Ctrl+C for a normal unsubscribe/disconnect. If ATI disconnects, the app exits instead of emitting more quotes. Restart it once the connection is restored.

Example ONLY (not an actual market price):

    2026-12-30T10:00:00.0000000-06:00 | MNQ 03-27 | Last: 22250.25 | Bid: 22250.00 | Ask: 22250.50

Example JSON ONLY:

    {"instrument":"MNQ 03-27","observedAt":"2026-12-30T10:00:00.0000000-06:00","last":22250.25,"bid":22250.00,"ask":22250.50}

The observation time is the app's clock, not an exchange timestamp. Prices are independent cached reads, not an atomic snapshot. ATI does not provide quote timestamps via MarketData(), so a nonzero price does not prove it is fresh or real-time; data may be delayed, unchanged, simulated or from playback depending on the feed. Bid or ask may be absent (N/A or JSON null). The app emits no fabricated fallback prices and does not subscribe to any account.

## 5. How it works

| Method | Purpose |
|---|---|
| SetUp("localhost", 7777) | Specify host and custom port before any other DLL method. |
| Connected(0) | Check the ATI connection without opening a popup. Zero means connected. |
| SubscribeMarketData("MNQ 03-27") | Request quotes for this futures expiry. |
| MarketData(instrument, 0) | Latest traded price. |
| MarketData(instrument, 1) | Latest bid. |
| MarketData(instrument, 2) | Latest ask. |
| UnsubscribeMarketData(instrument) | Close the subscription. |
| TearDown() | Disconnect this client. |

Do not use Last(), Bid(), or Ask() to fetch prices; they send price data to NinjaTrader.

## Troubleshooting

| Problem | What to check |
|---|---|
| TCP test fails | NinjaTrader running, ATI enabled, port saved as 7777, localhost. |
| .NET Framework reference assemblies missing / MSB3644 | Install .NET Framework 4.8 Developer Pack. |
| Missing NinjaTrader.Client.dll | Check actual installation path and build with -NinjaTraderBin. |
| BadImageFormatException or DLL loading error | Use x64 Windows and matching NinjaTrader version; verify DLL/dependencies from the installed bin folder. |
| Connected() returns -1 | Confirm ATI enabled, correct port and only one NinjaTrader version running. |
| Subscription fails or zero last price | Match exact contract spelling/expiry; check provider and CME data permission, market session and chart. |
| Quote doesn't update | Check chart against quote, whether market is open and actively trading, and whether the provider is delayed or playback. |
| ATI disconnects | Reconnect NinjaTrader, then restart the reader. |

## Official documentation

- https://static.ninjatrader.com/support/helpGuides/nt8/functions.htm
- https://static.ninjatrader.com/support/helpGuides/nt8/dll_interface.htm
- https://static.ninjatrader.com/support/helpGuides/nt8/options_ati.htm
- https://support.ninjatrader.com/s/article/Developer-Guide-Using-the-API-DLL-with-an-external-application?language=en_US
- https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48

## Validation

Project XML, source, batch scripts, PowerShell script and ZIP packaging were inspected. Windows Command Prompt execution was not tested in the Linux creation environment. Live build and connection testing require Windows, the installed NinjaTrader client DLL, data feed and .NET Framework tooling. These were unavailable in the creation environment.
"# tradedemo" 
