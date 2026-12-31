# ProximityTrader - Usage and Examples

## Direct mode without an ATM template

### Live direct mode

Preview first. Replace YOUR_ACCOUNT_NAME with the account Name shown in NinjaTrader. Verify the contract expiry and prices. These sample values came from the earlier example.

    run.bat --mode direct --account-mode live --account "YOUR_ACCOUNT_NAME" --port 7911 --instrument "MNQ 03-27" --side buy --entry-type stop --entry 27750 --stop-loss 27748 --target 27760 --near-ticks 30 --log-interval 30

For real submission append --id live27750a --confirm and type LIVE ARM YOUR_ACCOUNT_NAME live27750a with the same account name. Use an unused ID for each new plan. Keep the console running. The entry and both exits use that account, one contract and DAY duration.

Live direct checks ATI connectivity and the reported position immediately before entry. A nonzero position blocks submission. A zero reading cannot establish account validity, feed freshness or absence of other orders. Verify these in NinjaTrader. Do not run competing orders on the same contract.

The entry is submitted separately from its exits. After an entry fill, the position is unprotected until the stop is accepted. A fill outside or at either exit price causes an alert and no exits. Check Orders and Positions immediately on any alert. Verify both exit orders and OCO behavior with your connection. Keep independent access to the broker. The app has no automatic flatten or restart recovery.

If the entry update is missing or unknown for five seconds, live direct attempts cancellation. It also attempts cancellation at --wait expiry or Ctrl+C during the fill wait. It watches another 30 seconds for a fill or confirmed cancellation. A stale Working update may outlast a disconnection. A late fill can remain unprotected. Never assume cancellation succeeded. After exit submission, monitor duration defaults to unlimited for live direct. Ctrl+C during monitoring leaves orders working.

### Simulation examples

Use Sim101. The examples assume one MNQ 03-27 contract. Verify the expiry in your platform.
Run build.bat first, then use this preview in CMD.

    run.bat --mode direct --port 7911 --side buy --entry 27750 --stop-loss 27748 --target 27760 --near-ticks 30

To arm this simulated buy stop, use the following command and type ARM sim27750 at the prompt.

    run.bat --mode direct --port 7911 --side buy --entry 27750 --stop-loss 27748 --target 27760 --near-ticks 30 --id sim27750 --confirm

Sell stop preview with illustrative prices

    run.bat --mode direct --side sell --entry 27750 --stop-loss 27752 --target 27740

Use --entry-type limit for a limit entry. In this project --stop means target.
Use --stop-loss for the protective stop. Direct mode rejects --atm.
ATM remains the default for all commands that omit --mode.

1. Start with a flat Sim101 position and no conflicting orders. Keep the application running.
2. The existing quote checks apply. For this buy stop, Last must reach 27742.50 or higher while both Last and Ask remain below 27750. The app waits up to --timeout seconds for proximity (default 300).
3. The app sends one entry OIF and reads outgoing/PROX_sim27750_E.txt every 100 ms. A Filled update with quantity 1 and an average price strictly inside the bracket triggers a separate OIF with two exits sharing an OCO ID. Verify both in Orders. This leaves an unprotected interval after entry. A missing update, rejected exit, crash or fill outside the bracket can leave the position unprotected. Check Sim101 immediately if any warning appears.
4. --wait sets the pending entry wait in seconds (10 to 86400, default 300). Timeout or Ctrl+C during that wait requests cancellation and watches 30 seconds for cancellation or a fill. A cancellation request can fail. A qualifying fill during cancellation still triggers exits.
5. Exit checks run for up to 30 seconds, then regular status monitoring includes entry, stop and target updates. --monitor-seconds 0 keeps it running. Ctrl+C during status monitoring leaves working orders in place. Reconcile uncertain orders manually before starting a new plan. Never reuse an ID.

The sections below describe the default ATM workflow unless explicitly marked direct.


This is a command-line application for NinjaTrader 8 on Windows. All prices
below are illustrative inputs, not current quotes or trading recommendations.
The samples do not execute anything merely by opening this document.

## 1. Build and see help

Open CMD in the extracted NinjaTrader-Proximity-Trader folder:

```bat
build.bat
run.bat --help
run.bat --examples
run.bat --usage
```

--examples and --usage print documentation even before the program is built.
The build script runs the offline tests. To rerun them manually:

```bat
run.bat --self-test
```

If your NinjaTrader installation is elsewhere, pass its bin directory:

```bat
build.bat "D:\NinjaTrader 8\bin"
```

Check that the ATI listener is running on the port you configured:

```bat
netstat -ano | findstr :7911
powershell -NoProfile -Command "Test-NetConnection 127.0.0.1 -Port 7911"
```

A successful TCP test confirms only that the port is reachable, not that ATI
market-data subscription is functional. NinjaTrader must be running, ATI
enabled, and the appropriate instrument and market data connected.

## 2. Syntax

```bat
run.bat --side buy --start 26600 --stop 27700 --stop-loss 26599 [options]
```

The brackets above mean optional arguments. Do not type the literal brackets.
Use --side sell instead of --side buy for sell entries. The program accepts
absolute prices with a 0.25 increment, not a number of ticks for those prices.

| Parameter | Default | Description |
| --- | --- | --- |
| --mode | atm | atm or direct (sim or live) |
| --wait | 300 | Direct fill wait in seconds, 10-86400 |
| --side | Required | buy or sell |
| --start / --entry | Required | Pending entry price |
| --stop / --target | Required | Take-profit price (not the protective stop) |
| --stop-loss | Required | Protective stop price |
| --entry-type | stop | stop (STOPMARKET) or limit (LIMIT) |
| --instrument | MNQ 03-27 | Exact MNQ MM-YY instrument in NinjaTrader |
| --port / --ati-port | 7911 | Local ATI port; 1-65535 |
| --near-ticks | 30 | Entry proximity, in MNQ ticks; 1-400 |
| --poll-ms | 500 | Pre-entry reader polling milliseconds; 100-2000 |
| --timeout | 300 | Maximum seconds from subscription until a trigger; 5-3600 |
| --fresh-seconds | 10 | Maximum seconds since an observed change in Last; 2-60 |
| --log-interval | 30 | Quote/status snapshot interval in seconds; 5-3600 |
| --monitor-seconds | 300 | Post-submission status monitoring; 0 = until Ctrl+C, max 86400 |
| --account-mode | sim | sim or live |
| --account | Sim101 in sim | Name of account (not Display Name); explicitly required for live |
| --atm | My_MNQ_Bracket | Name of existing local ATM template, without .xml |
| --id | Generated in preview | Unique trade ID; required with --confirm |
| --root | Documents\NinjaTrader 8 | NinjaTrader user data directory, not installation bin |
| --confirm | Off | Enables submission only after interactive arming token |
| --help / -h | | Shows application help |
| --self-test | | Runs offline tests; no orders |
| --examples | | Prints copy-and-paste examples; no orders |
| --usage | | Prints this guide; no orders |

--entry, --target and --ati-port are aliases. Do not pass both an alias and its
primary option in the same command. Only Sim101 is accepted in sim mode.
The app enforces a fixed quantity of one and DAY time-in-force. There are no
quantity, market-entry or GTC flags.

Price validation:
- Buy: stop-loss < entry < target.
- Sell: target < entry < stop-loss.
- For stops, the entry is still ahead of the direction of movement.
- For limits, the entry is on the opposite side, as shown below.

## 3. Preview the four entry combinations

These examples have no --confirm flag. They monitor quotes, print a proposed
OIF, and stop at a qualifying trigger, without creating an OIF. A missing
or mismatched ATM is reported in preview but does not block the quote reader.

### Example A: buy stop (default)

```bat
run.bat --port 7911 --side buy --entry-type stop --start 26600 --stop 27700 --stop-loss 26599 --near-ticks 30
```

Last-price zone: 26592.50 through 26599.75. The ask must remain below 26600.

### Example B: sell stop

```bat
run.bat --port 7911 --side sell --entry-type stop --start 26600 --stop 25500 --stop-loss 26601 --near-ticks 30 --atm "SellBracket"
```

Last-price zone: 26600.25 through 26607.50. The bid must remain above 26600.

### Example C: buy limit

```bat
run.bat --port 7911 --side buy --entry-type limit --start 26600 --stop 27700 --stop-loss 26599 --near-ticks 30
```

Last-price zone: 26600.25 through 26607.50. The bid must remain above 26600.

### Example D: sell limit

```bat
run.bat --port 7911 --side sell --entry-type limit --start 26600 --stop 25500 --stop-loss 26601 --near-ticks 30 --atm "SellBracket"
```

Last-price zone: 26592.50 through 26599.75. The ask must remain below 26600.

| Entry type | Approach as Last moves toward 26600 | 30-tick boundary |
| --- | --- | --- |
| Buy stop | From below | 26592.50 |
| Sell stop | From above | 26607.50 |
| Buy limit | From above | 26607.50 |
| Sell limit | From below | 26592.50 |

A 30-tick entry proximity for MNQ equals 7.50 price points. It is NOT the
stop-loss distance, and does not set the eventual fill price. All examples
also require valid quotes and an observed change in Last. If price/spread
has reached the entry, the application disarms instead of chasing it.

## 4. Simulation: one pending entry with a local ATM

Before confirmed submission, save matching native ATM templates in NinjaTrader.
See README.md for the strict one-contract, one-bracket, Price-mode, DAY template
requirements. Enter absolute prices, not tick distances, in the template.

| Template name | Stop loss | Take profit |
| --- | ---: | ---: |
| My_MNQ_Bracket (buy example) | 26599.00 | 27700.00 |
| SellBracket (sell example) | 26601.00 | 25500.00 |

The script does not generate or modify these templates. If you change prices,
you must save a matching template. Checking the XML does not prove that
protective orders will be accepted.

### Example E: simulated long entry

```bat
run.bat --port 7911 --instrument "MNQ 03-27" --side buy --entry-type stop --start 26600 --stop 27700 --stop-loss 26599 --near-ticks 30 --account-mode sim --account Sim101 --atm "My_MNQ_Bracket" --id sim_buy_001 --confirm
```

Type the exact token only if you intend to arm the simulated order:

```text
ARM sim_buy_001
```

### Example F: simulated short entry

```bat
run.bat --port 7911 --instrument "MNQ 03-27" --side sell --entry-type stop --start 26600 --stop 25500 --stop-loss 26601 --near-ticks 30 --account-mode sim --account Sim101 --atm "SellBracket" --id sim_sell_001 --confirm
```

Confirmation token: ARM sim_sell_001.

### Example G: simulated buy limit with a 20-tick proximity

```bat
run.bat --port 7911 --side buy --entry-type limit --entry 26600 --target 27700 --stop-loss 26599 --near-ticks 20 --account-mode sim --account Sim101 --atm "My_MNQ_Bracket" --id sim_limit_001 --confirm
```

Confirmation token: ARM sim_limit_001. 20 ticks = 5.00 points, so Last must
approach 26600 from above, starting at 26605.00, with the bid still above
26600.

After testing one scenario, check NinjaTrader Orders, Positions, Strategies
and Log before starting another. Use a new unique ID for a genuinely new
plan, not to retry an uncertain submission.

## 5. Longer reader window and status monitoring

### Example H: preview for up to 15 minutes

```bat
run.bat --port 7911 --side buy --start 26600 --stop 27700 --stop-loss 26599 --timeout 900 --poll-ms 250 --log-interval 30
```

Before submission, read and print prices every 250 ms and log every 30 s
(approximately, plus ATI call latency). End when a valid trigger occurs,
when price crosses the entry, on connection failure, on Ctrl+C, or at timeout.

### Example I: simulation, keep reading entry status until Ctrl+C

```bat
run.bat --port 7911 --side buy --start 26600 --stop 27700 --stop-loss 26599 --account-mode sim --account Sim101 --atm "My_MNQ_Bracket" --id sim_monitor_001 --timeout 900 --log-interval 30 --monitor-seconds 0 --confirm
```

Confirmation token: ARM sim_monitor_001. After OIF submission, the app reads
and prints the entry status approximately every 30 seconds until Ctrl+C.
It does not send another OIF or automatically cancel the pending order.

### Example J: other data directory and ATI port

```bat
run.bat --port 7777 --root "D:\NinjaTraderData\NinjaTrader 8" --instrument "MNQ 03-27" --side buy --start 26600 --stop 27700 --stop-loss 26599
```

Port and path must match your actual configured values. Use --root only if
the default Documents-based directory is wrong. This example is preview only.

## 6. Live-account syntax (not an instruction to trade)

First preview using the desired live-account name. This is a read-only order
preview: it cannot prove ownership, account validity, or an account's
positions and working orders.

```bat
run.bat --port 7911 --side buy --start 26600 --stop 27700 --stop-loss 26599 --account-mode live --account "YOUR_ACCOUNT_NAME" --atm "My_MNQ_Bracket"
```

Confirmed live mode syntax (illustration, with a placeholder account):

```bat
run.bat --port 7911 --side buy --start 26600 --stop 27700 --stop-loss 26599 --account-mode live --account "YOUR_ACCOUNT_NAME" --atm "My_MNQ_Bracket" --id live_example_001 --log-interval 30 --confirm
```

This command requires a valid ATM, a unique ID, --confirm, and a typed token
of the form LIVE ARM YOUR_ACCOUNT_NAME live_example_001 (with the actual
account Name substituted). This can place a real futures order once the
trigger is satisfied. Replace the
placeholder with your actual account Name; do not use a Display Name.
Do not use live execution until you've independently verified simulation,
real-time data, account, position/working orders and ATM behavior. The
account and prices are your decision.

## 7. What the console and files look like

Illustrative preview console lines (not live market data):

```text
MODE: PREVIEW ONLY | Sim101 | MNQ 03-27 | ATI port 7911
Side: BUY | Entry type: stop | Entry: 26600.00 | Stop loss: 26599.00 | Target: 27700.00
Near: 30 ticks = 7.50 points | Approach: from below
Reading quotes. Waiting for a change in last price before considering any trigger.
10:00:00 | MNQ 03-27 | Last: 26590.00 Bid: 26589.75 Ask: 26590.25 | BUY entry: 26600.00 | Target: 27700.00 SL: 26599.00 | Distance: 40 ticks | Stale
10:00:01 | MNQ 03-27 | Last: 26591.00 Bid: 26590.75 Ask: 26591.25 | BUY entry: 26600.00 | Target: 27700.00 SL: 26599.00 | Distance: 36 ticks | Waiting
10:00:02 | MNQ 03-27 | Last: 26592.50 Bid: 26592.25 Ask: 26592.75 | BUY entry: 26600.00 | Target: 27700.00 SL: 26599.00 | Distance: 30 ticks | Near
PREVIEW: would create this OIF; no order file written.
```

| Reader state | Meaning |
| --- | --- |
| Stale | Awaiting a change in Last, or the change-age limit expired |
| Invalid | Missing, off-tick, invalid or inconsistent Last/bid/ask |
| Waiting | Valid fresh quote, not within the proximity yet |
| Near | Valid fresh quote within the allowed directional zone |
| Crossed | Last or relevant spread side at/past entry; app disarms |

Only confirmed mode attempts the OIF move. For Example E the intended name is:

```text
Documents\NinjaTrader 8\incoming\oif_prox_sim_buy_001.txt
```

Contents (one line):

```text
PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;26600.00;DAY;;PROX_sim_buy_001_E;My_MNQ_Bracket;PROX_sim_buy_001_ATM
```

For Example G (limit), the entry is in the limit-price field:

```text
PLACE;Sim101;MNQ 03-27;BUY;1;LIMIT;26600.00;;DAY;;PROX_sim_limit_001_E;My_MNQ_Bracket;PROX_sim_limit_001_ATM
```

Do not manually copy these illustrative OIF lines into the real incoming
directory; it is a watched order interface. The ATM provides the stop loss
and target. Successful file movement is not an acceptance or a fill.

Logs and the duplicate-prevention reservation are stored in:

```text
Documents\NinjaTrader 8\proximity-trader\sim_buy_001.log
Documents\NinjaTrader 8\proximity-trader\sim_buy_001.reserved
```

The reservation is written on submission attempt, so it may exist even if
the OIF move failed. The log exists once monitoring starts, even in preview.
The app prints absolute paths; use those if your Documents is redirected.

From CMD, use the actual printed log path to watch updates; for example:

```bat
powershell -NoProfile -Command "Get-Content -LiteralPath (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\proximity-trader\sim_buy_001.log') -Tail 20 -Wait"
```

Ctrl+C stops the log viewer only. Ctrl+C in the trader before submission
disarms it; after submission it stops monitoring, not a working order or position.

## 8. Troubleshooting

| Symptom | Check |
| --- | --- |
| ERROR: Run build.bat first | Build using installed SDK, .NET Framework 4.8 Developer Pack and NinjaTrader bin |
| ATI not accepting connection | NinjaTrader running, ATI enabled, actual port and listening PID; no other service on the port |
| Market data subscription failed | Correct MNQ expiry and active data connection/permissions |
| Invalid / N/A | Verify last, bid and ask data for that exact instrument |
| Stale | Wait for an observed price change; verify market session and feed. An observed change does not prove a real-time exchange timestamp |
| Crossed | Last/spread has reached or passed the entry; no OIF created. Do not assume the app will chase |
| Timed out | No qualifying trigger before --timeout; examine logs, verify intended plan |
| ATM mismatch / unsupported XML | Save matching native local ATM with the expected flags and one fixed bracket; do not edit the OIF to bypass validation |
| Log already exists or trade ID used | Check NinjaTrader and journal; no automatic retry. New ID only for a new intentional plan |
| OIF disappeared | NinjaTrader may have consumed it. Check Orders/Log, not just folder contents |
| Unknown entry status | ATI has no readable state; confirm independently in NinjaTrader before any action |
| Stop/target not visible | Check actual ATM orders in NinjaTrader, not just the local XML; the program does not verify exit orders |

Possible exit codes: 0 for help/self-test success, preview trigger, or normal
post-submit monitoring completion; 1 for an exception/error; 2 for no-arm,
timeout, cancellation before dispatch, or crossed entry. Exit code alone
does not tell you whether a live order exists. Inspect the journal and
NinjaTrader itself.

## 9. Important limits

- This is a foreground reader loop, not a Windows background service.
- It places at most one entry OIF per unique instance. It does not chase or
  automatically resubmit.
- A limit order may not fill; a stop-market order may fill at a different
  price than requested. ATM orders depend on NinjaTrader/broker acceptance.
- The reader's freshness guard uses observed value changes, not exchange
  timestamps, and does not verify that market data is live or synchronized.
- The app cannot verify all existing positions or working orders and
  does not verify the protective stop or target's actual working state.
- No automatic order cancellation or flattening is performed at exit.

See README.md for setup, native ATM requirements and official references.
