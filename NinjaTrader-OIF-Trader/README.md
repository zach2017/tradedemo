# NinjaTrader OIF Trader — MNQ price entry, stop, target

A separate C# .NET 8 console tool for NinjaTrader 8 Desktop on Windows. Uses the **Order Instruction File (OIF)** interface, not the earlier NinjaTrader.Client DLL or TCP port 7911. It supports one MNQ contract, default **Sim101** simulation mode, and explicit **live account** mode with a native local ATM template. The direct fill-then-exits mode remains simulation-only. Both modes are preview-only unless you request and type confirmation. After confirmation, status is appended to a per-trade JSONL log every 30 seconds by default. No orders are transmitted in dry-run mode. All prices below are fictional syntax examples, not recommendations or live quotes.

## 1. Prepare NinjaTrader

1. Start NinjaTrader Desktop, Control Center > Tools > Settings > Automated trading interface.
2. Enable AT Interface and Ignore duplicate OIF files. For testing, use Sim101; live trading must explicitly name the real account. The port number is immaterial to OIF order submission, but the optional read-only ATI helper can use the configured port (e.g. 7911).
3. Connect the appropriate market data feed and check the exact MNQ expiry. The sample/default is MNQ 03-27; change it as needed.
4. Confirm your selected account is flat for this exact instrument, with no working orders. Do not run competing strategies or other OIF tools on this account/instrument. For live use, verify the account Name (not Display Name), connection, data entitlement, order settings, and local ATM template.
5. Locate **Documents\NinjaTrader 8\incoming** and **outgoing** folders. If Documents has been redirected, use the actual path with --root. The app checks both directories exist; it never creates a fake incoming folder.

## 2. Build and run on Windows CMD

Install .NET 8 SDK from https://dotnet.microsoft.com/en-us/download/dotnet/8.0

Extract the ZIP, open CMD in the extracted folder and run:

    build.bat

This compiles the .NET 8 console app and invokes the offline self-test (no OIF files written).

    run.bat --help

The run script forwards all arguments to the app. Running without --confirm (or the older --submit alias) only previews the exact OIF content and displays the resolved destination folders. No files are written.

## Where the OIF goes / confirm before writing

To show the actual resolved Documents location and whether the folders exist:

    run.bat --paths

For a redirected Documents folder:

    run.bat --paths --root "D:\My Documents\NinjaTrader 8"

Each preview and confirmation screen also prints the complete paths:

- incoming: watched directory for the entry, cancellation and exit OIF files.
- outgoing: NinjaTrader's order-status text files.
- oif-cli-journal: staged instructions, intent records, duplicate-ID lock, saved trade manifest and logs.

No file or journal is created by a trade command unless you supply --confirm (or the older --submit alias) AND type the exact requested confirmation in the interactive console. Simulation confirmation is SUBMIT ID; live confirmation is LIVE SUBMIT ACCOUNT ID. The read-only --watch-id command separately appends to an existing trade log without submitting OIF instructions. Press Enter, type anything else, or close the app at the prompt to cancel without writing. Input redirected from a pipe/file is rejected. This approval is for the entire displayed plan: in direct mode the exit and cancellation instructions may later be sent automatically if necessary; they do not need a second prompt.

NinjaTrader can consume incoming files quickly; an empty incoming folder does not prove a submission failed. Check the order status in NinjaTrader and the outgoing and journal folders. Never copy a journal instruction back into incoming.

## 3. Entry order type

The app does not poll prices. NinjaTrader receives a resting price-based order immediately and handles its activation/fill. Choose the order type deliberately using the current market; this program has no quote feed.

| Direction | STOP entry | LIMIT entry |
|---|---|---|
| BUY | Enter on upward move to a price above the market | Buy at limit price or lower, normally below market |
| SELL | Enter on downward move to a price below the market | Sell at limit price or higher, normally above market |

A limit order can fill immediately if marketable, and may not fill even when the price touches the limit. A stop-market order can fill at a different price than its trigger, or may be rejected if its trigger is invalid relative to the market. Exact requested exit prices or realized loss/profit are not guaranteed. All MNQ prices must be aligned to 0.25 points. BUY requires stop < entry < target; SELL requires target < entry < stop.

## 4. Native ATM mode (default) — entry with attached bracket

This is the simpler architecture: after a fill NinjaTrader's local ATM engine creates the exits, instead of having the app independently send them. OIF's PLACE line has an ATM template name field, not separate exit prices. Therefore the executable validates the requested price geometry and requires the template to already exist. **You must configure the exact prices in NinjaTrader.** The tool does not modify undocumented ATM XML or verify its contents.

### Preview

    run.bat --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id demoatm

The output specifies required template name OIF_MNQ_BUY_22245_00_22260_00. You can override the name using --atm "Your Local Template".

### Create template in NinjaTrader

1. Open an order-entry window (e.g. Chart Trader or SuperDOM) for the simulated account.
2. Select ATM Strategy > Custom. Use a **local ATM**, not a server-side ATM. The local ATM parameters support Price mode; server-side ATMs use distance-based parameters instead.
3. Set Parameter type to **Price** (not Ticks), order/target quantity to 1, stop loss to 22245.00 and profit to 22260.00.
4. Set Stop Strategy to None. Disable simulated stop, stop-limit-for-stop-loss, MIT target, trailing/auto-breakeven, auto-chase, shadow and auto-reverse settings if present.
5. Save as Template with the exact name shown in preview.
6. Confirm the saved local template's settings are correct before submitting. The app checks that the file exists in templates\AtmStrategy, but does NOT confirm its actual price fields.

### Submit for simulation

    run.bat --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id demoatm --confirm

Type the prompted confirmation:

    SUBMIT demoatm

Example OIF (line has 13 semicolon-delimited fields):

    PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;22250.00;DAY;;OIF_demoatm_E;OIF_MNQ_BUY_22245_00_22260_00;OIF_demoatm_ATM

Monitor Control Center Orders, Positions and Log. Confirm the order and ATM are actually attached. NinjaTrader should activate its local ATM after fill and create the target and stop as OCO orders. Verify quantity and actual absolute prices. An order may be rejected, or the ATM may fail to activate; the app records entry and position-file updates every 30 seconds by default. ATM-generated child order IDs are not the direct-mode IDs; use the optional read-only ATI helper (see below) and verify working prices in NinjaTrader. Exiting the app or pressing Ctrl+C in ATM mode does NOT cancel the pending order. Manage cancellation and position in NinjaTrader. If the Price parameter is unavailable, do not use this mode with a tick-offset template and expect exact prices.

## Live account mode

**Live mode can place real futures orders and lose money.** Validate the exact same setup on Sim101 first. Do not leave this prototype unattended. The application does not access your brokerage credentials, identify your true brokerage account automatically, verify that a template has the requested prices, verify account flatness, or guarantee a stop will execute. It never submits without interactive confirmation.

1. In NinjaTrader choose your live account and verify its exact internal **Name** (not a display label). The app rejects Sim/Playback account names in live mode. It cannot independently validate an account name or ensure a current connection.
2. Create/select a **local ATM template** with parameter type **Price**, target quantity 1, your exact stop and target prices, and no automated reversing or trailing. Save it under a name such as My_MNQ_Bracket. Verify it before every order because OIF references the template name, not its price fields. The app requires this file to exist but does not inspect its undocumented XML structure.
3. Preview a live order. Replace YOUR_LIVE_ACCOUNT and all illustrative prices with your actual settings; do not submit this example blindly.

       run.bat --account-mode live --account "YOUR_LIVE_ACCOUNT" --mode atm --atm "My_MNQ_Bracket" --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id live001 --tif DAY

4. If the preview is correct and you intend to submit, add --confirm, then type the exact account-specific confirmation shown. For example, replacing the account placeholder:

       run.bat --account-mode live --account "YOUR_LIVE_ACCOUNT" --mode atm --atm "My_MNQ_Bracket" --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id live001 --tif DAY --log-interval 30 --confirm

       LIVE SUBMIT YOUR_LIVE_ACCOUNT live001

   The actual prompt uses your configured account and trade ID. The placeholder is rejected for real submission. Do not confuse the user-facing confirmation with broker order acceptance. Check Orders/Positions/Log and verify the ATM bracket actually activated.

5. Order type stop means STOPMARKET; limit means LIMIT. Live mode supports only native ATM; direct mode is deliberately blocked on real accounts. Quantity remains one. DAY is the default; GTC is available using --tif GTC, subject to the broker/ATM's actual order TIF handling. Check actual working orders and expirations.

## Trade status logging (both modes)

After confirmation and before sending the first OIF, a per-trade log is opened. If opening or writing the initial log fails, the new order is not dispatched. Status records are appended approximately every 30 seconds by default, plus initial and final snapshots and key execution events. A log failure after dispatch reports an error but does not imply orders are canceled. A local manifest captures the selected account, plan and IDs for read-only monitoring later.

    Documents\NinjaTrader 8\oif-cli-journal\logs\live001.jsonl
    Documents\NinjaTrader 8\oif-cli-journal\live001.trade.json

JSON Lines format: each line is an independent JSON record, suitable for streaming or parsing. Fields include observation time, account mode/name, instrument, entry/stop/target planned prices and order IDs, actual OIF entry state/fill quantity/average price (when available), direct OCO exit states, account/instrument position-file updates, source timestamps, and optional ATI data. Missing/ambiguous updates are explicitly marked unknown or unavailable; they are not assumed to mean flat, closed, or zero risk. Account-level position is not isolated P&L for this trade.

For example, watch a local log in a second PowerShell window:

    Get-Content "$([Environment]::GetFolderPath('MyDocuments'))\NinjaTrader 8\oif-cli-journal\logs\live001.jsonl" -Wait

Or from CMD:

    type "%USERPROFILE%\Documents\NinjaTrader 8\oif-cli-journal\logs\live001.jsonl"

Use --paths or the printed path for redirected Documents. Log files contain account identifiers and trade details; keep private.

The monitor stays active until Ctrl+C by default. --monitor-seconds 600 stops read-only monitoring after ten minutes (after the entry/exit execution phase in direct mode). Ctrl+C during direct pending entry still requests cancellation and reconciles the result; after that phase or in ATM mode it stops monitoring only, not orders. A monitor cannot guarantee protection.

Resume an existing trade after closing the CLI without resending an entry:

    run.bat --watch-id live001 --log-interval 30

This reads the saved manifest and appends to the same log. Only one writer per trade is allowed; close the old monitor first. It never sends an OIF or reconstructs missing historical fills. Trade IDs created by older versions lack a manifest and cannot be resumed through this command. Do not resubmit them.

By default the app discovers outgoing MNQ account position files by matching instrument/expiry and account suffix. If it finds none or multiple, it logs that uncertainty. For a known actual filename in outgoing:

    run.bat --watch-id live001 --position-file "MNQ 0327 CME_YOUR_LIVE_ACCOUNT_Position.txt"

Use the actual matching filename, not this illustrative exchange/account spelling.

### Optional detailed ATI monitoring on port 7911

The OIF entry and direct child updates are sufficient for file-based monitoring, but native ATM child order IDs come from NinjaTrader. To look up actual native ATM child IDs and their state/fill details, build the read-only helper using the installed NinjaTrader 8 SDK:

    build-ati.bat

Or, if the DLL is in a custom location:

    build-ati.bat "D:\NinjaTrader 8\bin"

The helper targets .NET Framework 4.8 x64, requiring the .NET Framework 4.8 Developer Pack and your installed NinjaTrader.Client.dll. It uses SetUp, Connected, Strategies, StopOrders, TargetOrders, OrderStatus, Filled, AvgFillPrice, StrategyPosition, MarketPosition and AvgEntryPrice only. It cannot modify orders or set confirmations. TearDown disconnects the probe. The main tool remains .NET 8 and needs no NinjaTrader DLL.

Enable the ATI connection at localhost:7911 in NinjaTrader, then add --ati-port 7911 to the trade preview/submission, or attach to an existing monitor:

    run.bat --watch-id live001 --ati-port 7911 --log-interval 30

The app samples the helper at each periodic log interval (bounded to approximately eight seconds), records the actual returned state including errors/timeouts and remembers child IDs during the monitor process so they can be queried even when a strategy stops appearing. If strategy IDs are missing, orders complete between samples, or NinjaTrader restarts, child history can be incomplete. Monitoring cannot prove the current stop/target price or effectiveness. Check the native Orders tab for actual prices. OIF works even with ATI helper disabled; do not assume that a socket connection proves live market data or valid account.

## 5. Direct OIF mode (Sim101 only, no ATM template)

This mode is specifically for testing all three prices from CLI without creating an ATM template. It sends an entry, listens to NinjaTrader's OIF outgoing update file, and after a confirmed one-contract fill sends two exit instructions with the same OCO ID. It is not an atomic bracket: the position may be unprotected between fill and exit acceptance; orders may be rejected or race. Do not use it with live accounts. Keep the app running until it reports the exit status and verify everything in NinjaTrader.

### Preview

    run.bat --mode direct --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id demodirect

### Submit in Sim101

    run.bat --mode direct --side buy --entry-type stop --entry 22250 --stop 22245 --target 22260 --id demodirect --confirm

Type SUBMIT demodirect. Only the first line is sent initially:

    PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;22250.00;DAY;;OIF_demodirect_E;;

Once the entry update reports one fill and a valid average price inside the proposed bracket, the following two lines are sent in a new OIF:

    PLACE;Sim101;MNQ 03-27;SELL;1;STOPMARKET;;22245.00;DAY;OIF_demodirect_OCO;OIF_demodirect_S;;
    PLACE;Sim101;MNQ 03-27;SELL;1;LIMIT;22260.00;;DAY;OIF_demodirect_OCO;OIF_demodirect_T;;

The matching OCO ID means the pair is linked in NinjaTrader, subject to its actual acceptance and OCO behavior. A matching OCO ID on the exits is NOT a condition linking them to the entry. That's why they are sent only after a fill. If the fill price has slipped outside the intended bracket, the program reports an urgent warning and sends no exits: manually manage the Sim101 position in NinjaTrader. On any uncertain or rejected exit, the tool reports the issue instead of silently retrying. It observes exit statuses for up to 30 seconds; after both report active or a terminal/error condition the order-management phase ends. The separate read-only log monitor continues until stopped, but does not manage exits afterward.

Direct entry wait defaults to 300 seconds. On timeout or Ctrl+C before fill, the tool sends a CANCEL for the entry ID and waits up to 30 more seconds to reconcile a fill or confirmed cancellation. A cancellation is not guaranteed. If a fill is observed during the cancel race and the fill is within the bracket, the program sends the exits. If no result is known, the order-management phase ends with a warning (read-only logging continues): check NinjaTrader immediately; do not rerun. Crash, shutdown or loss of OIF updates can leave orders or positions active. Never assume the tool exiting means an order was canceled.

### Example short entry preview

    run.bat --mode direct --side sell --entry-type limit --entry 22250 --stop 22255 --target 22240 --id demoshort

## 6. Options

| Flag | Meaning |
|---|---|
| --side buy / sell | Direction |
| --entry-type stop / limit | Pending entry order type |
| --entry PRICE | Entry trigger or limit |
| --stop PRICE | Absolute stop-loss trigger price |
| --target PRICE | Absolute take-profit limit price |
| --instrument "MNQ MM-YY" | Exact futures expiry |
| --account-mode sim / live | Simulation default; explicit live mode only with native ATM |
| --account NAME | Exact NinjaTrader account Name (Sim101 default) |
| --tif DAY / GTC | Time in force (DAY default) |
| --log-interval SECONDS | Status interval (30 default, minimum 5) |
| --monitor-seconds SECONDS | Duration of read-only monitor; 0 = until Ctrl+C |
| --ati-port PORT | Optional read-only helper, e.g. 7911 |
| --position-file FILENAME | Exact outgoing account position file override |
| --watch-id ID | Resume read-only status logging using saved manifest |
| --mode atm / direct | Local ATM (default) or simulated OCO after fill |
| --atm NAME | Existing local ATM template name (ATM only) |
| --id UNIQUE | Unique 1-40 character ID required to submit |
| --root PATH | Path containing NinjaTrader incoming/outgoing dirs |
| --wait SECONDS | Direct entry wait, then request cancellation (10-86400) |
| --confirm | Request interactive approval before creating any files |
| --submit | Backward-compatible alias for --confirm |
| --paths | Show resolved paths and folder existence; no writes |
| --self-test | Run offline checks |

Example custom Documents path:

    run.bat --mode direct --side buy --entry-type limit --entry 22250 --stop 22245 --target 22260 --id example2 --root "D:\My Documents\NinjaTrader 8"

## 7. Safety features and limitations

- One contract; Sim101 is default and required for direct mode. Explicit live account and native ATM template required for live mode. A distinct typed confirmation includes the exact account and trade ID.
- No orders or journal files unless --confirm (or --submit) and interactive confirmation match. Example prices are not financial guidance.
- Unique trade ID, entry/exit IDs and OCO IDs. The app reserves a persistent ID in NinjaTrader 8\oif-cli-journal before dispatch. Each phase has an intent file. It will not auto-resend or reuse an ID.
- Stages a complete uniquely named file in the journal folder and moves it to the incoming folder. Keep both on the same local volume; don't use sync services. A successful file move is NOT confirmation of order acceptance.
- The app cannot verify the account is flat, check quotes, guarantee stop execution, recover on restart, or independently verify ATM template content. Manually verify prior to submission and monitor NT; it is a simulation prototype, not a production execution engine.
- DAY time in force by default; GTC configurable. DAY orders can expire; do not assume positions remain protected beyond session expiration. Inspect actual TIF and orders before leaving the session.
- OIF requires no real-time quote request, port or NinjaTrader DLL; use the separate MNQ Reader for quotes. The optional read-only ATI status helper needs the DLL and configured port.
- If an issue occurs, inspect Control Center Orders/Positions/Log and journal, and outgoing order ID files. Do not blindly retry or delete journal locks to force a duplicate submission.
- NinjaTrader deletes outgoing update files on restart. A missing file is not proof that an order never existed.

## 8. Official references

- OIF file format: https://static.ninjatrader.com/support/helpGuides/nt8/order_instruction_files_oif.htm
- Commands: https://static.ninjatrader.com/support/helpGuides/nt8/commands_and_valid_parameters.htm
- Update file format: https://static.ninjatrader.com/support/helpGuides/nt8/information_update_files.htm
- DLL read-only methods: https://static.ninjatrader.com/support/helpGuides/nt8/functions.htm
- Local ATM Price parameter: https://static.ninjatrader.com/support/helpGuides/nt8/atm_strategy_parameters.htm
- ATM templates: https://static.ninjatrader.com/support/helpGuides/nt8/manage_atm_strategy_templates.htm
- MNQ contract: https://www.cmegroup.com/markets/equities/nasdaq/micro-e-mini-nasdaq-100/specs

## 9. Validation status

Project source, documented command field positions, live confirmation and monitor wiring, batch script line endings and ZIP contents statically checked. No .NET SDK or NinjaTrader installation was present in the creation environment. The included self-test runs after your local build; actual execution, order processing, ATM behavior and OCO behavior are not yet verified on your installation. No OIF file was sent or written to a NinjaTrader incoming folder during creation.
