# NinjaTrader MNQ Proximity Trader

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


Windows CLI + continuous reader loop for NinjaTrader 8. It uses the NinjaTrader
ATI DLL to read quotes and the OIF file interface to submit at most one entry.
It is a separate project from your earlier MNQ reader and OIF trader.

IMPORTANT: Default is PREVIEW (no OIF). Confirmed execution may place a live
futures order. Test all behavior using Sim101 first. This is not a trading
recommendation, and it does not guarantee order acceptance, execution, or
protective order placement.

## Quick usage guide

See [USAGE.md](USAGE.md) for all flags, buy and sell scenarios, example output,
file paths and troubleshooting. Run `run.bat --examples` for copy-and-paste
commands or `run.bat --usage` to print the full guide. Both are documentation
only and work before compilation.

## 1. Requirements

- NinjaTrader 8 Desktop running on the same Windows PC.
- Automated Trading Interface (ATI) enabled in the Control Center; use the
  actual ATI port configured for your installation. Your earlier port was 7911.
- Connected market data for the exact MNQ contract specified below. ATI
  acceptance alone does not prove that quotes are live.
- .NET SDK and the .NET Framework 4.8 Developer Pack. This application is
  x64 and references the NinjaTrader.Client.dll installed by NinjaTrader.
- A native local ATM template for confirmed ATM trading. See below.

Check your previously observed port from CMD:

    netstat -ano | findstr :7911

Enable ATI/AT in NinjaTrader's Tools menu / Options as appropriate for your
installed version. Verify the port and data feed. This program uses localhost.

## 2. Build from CMD

    build.bat

For a different install folder:

    build.bat "D:\NinjaTrader 8\bin"

The script builds Release and runs offline self-tests. If the SDK or vendor DLL
is missing, the build stops with an error. Then run:

    run.bat --help

## 3. Read prices without making a trade

    run.bat --port 7911 --instrument "MNQ 03-27" --side buy --start 26600 --stop 27700 --stop-loss 26599

The example prices are the user's earlier supplied values, not recommended
levels or a current market quote. Replace the contract and prices with your
intended values.

Arguments:
- start = desired entry price.
- stop (or target) = take-profit price; stop-loss = protective stop price.
- side = buy or sell.
- entry-type = stop (default) or limit. A stop entry uses STOPMARKET.
- near-ticks = 30 by default. MNQ tick = 0.25 points.
- poll-ms = 500 by default.
- timeout = 300 seconds from successful subscription.
- fresh-seconds = 10; require at least one observed change in Last since
  subscription and no more than this many seconds since a change.
- log-interval = 30 seconds.
- monitor-seconds = 300 seconds after submission; 0 = until Ctrl+C.
- root = NinjaTrader user data directory; defaults to the actual Windows
  Documents folder plus NinjaTrader 8 (handles redirected Documents).
- account-mode = sim by default. The built-in simulation account is Sim101.
- account = NinjaTrader account Name (not Display Name).
- atm = My_MNQ_Bracket by default, name only (no extension).
- id = unique order instance identifier. A preview can generate its own ID.
- confirm = allow OIF creation after typing an exact interactive arming token.

The screen displays last/bid/ask, buy or sell entry, stop loss, take profit,
distance in ticks and state (Waiting, Near, Stale, Invalid or Crossed).
The preview stops at a qualifying trigger without placing an order.

## 4. Trigger rules

30 ticks x 0.25 = 7.50 MNQ index points. The program does not submit a market
order just because price is near: it creates a pending order at the requested
entry price. Entry type controls the side of approach, and the bid/ask must
also be on the safe side of the entry.

| Side | Entry type | Eligible approach |
|---|---|---|
| BUY | stop | from below |
| SELL | stop | from above |
| BUY | limit | from above |
| SELL | limit | from below |

For a BUY stop at 26600, the last-price zone begins at 26592.50. At the
entry or beyond, the app disarms instead of chasing. If the ask is already
at the buy stop, the app also disarms. A qualifying SELL stop at 26600 has
a last-price zone beginning at 26607.50 from above. Pending stop market
orders can slip; limit orders can remain unfilled.

The DLL returns cached price values without a per-quote exchange timestamp.
The observed-change freshness guard is conservative, may miss trades during
unchanged prices, and cannot independently establish that quotes are
real-time, replay-free or synchronized. NinjaTrader must be connected to the
intended real-time feed for live trading. Polling can miss brief movements.

## 5. Prepare the ATM bracket in NinjaTrader

Create and save a **local** ATM template in NinjaTrader named
My_MNQ_Bracket, with one contract, one bracket, Price calculation mode,
Day TIF, stop loss 26599 and profit target 27700 for the buy example.
Disable chase, reverse and other stop strategies; use the ordinary protective
stop-market and profit-target limit orders. Use a new template with matching
prices when changing the plan, including for a sell.

The program checks the exact file in:

    <NinjaTrader user data root>\templates\AtmStrategy\My_MNQ_Bracket.xml

It validates prices, basic native template flags and quantity before arming,
then checks the file hash and the current quote just before submitting.
The checker is deliberately strict and may reject other valid NinjaTrader
template layouts; it will not edit them or silently place a naked entry.
A matching XML file is not proof that NinjaTrader has loaded that template
or that protective orders will be accepted. Confirm in the ATM editor and
test by using Sim101. The earlier draft XML is not a verified platform export.

## 6. Simulation submission

    run.bat --port 7911 --side buy --start 26600 --stop 27700 --stop-loss 26599 --account-mode sim --account Sim101 --atm "My_MNQ_Bracket" --id sim001 --confirm

At the prompt enter:

    ARM sim001

This arms one pending order, not an order at every tick.
A sell example (illustrative prices; use a separately verified SellBracket):

    run.bat --port 7911 --side sell --start 26600 --stop 25500 --stop-loss 26601 --account-mode sim --account Sim101 --atm "SellBracket" --id sim002 --confirm

## 7. Live settings

The command accepts --account-mode live --account YOUR_ACCOUNT_NAME.
It will require the matching ATM, a unique ID, --confirm, and typing
LIVE ARM YOUR_ACCOUNT_NAME YOUR_ID. Never use the live mode until you have
verified the exact contract, account, data, and stop/target behavior in
simulation. The code cannot verify account ownership or whether the account
is already holding a position or working orders. One new entry can add to
an existing position; check before arming.

## 8. Files and status

Default location is Documents\NinjaTrader 8\incoming. The program writes a
completed ASCII (no BOM) OIF to a sibling staging directory and moves it to
incoming with a unique name, per the documented file API. Example:

    oif_prox_sim001.txt

One line:

    PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;26600.00;DAY;;PROX_sim001_E;My_MNQ_Bracket;PROX_sim001_ATM

The stop-loss and target are linked by the local ATM template (not
additional independent sell orders). NinjaTrader normally consumes OIF files
quickly and may remove them. File movement does not mean the entry is accepted
or filled. Check Control Center Orders, Strategies, Positions and Log.

Application journal:
    <NinjaTrader user data root>\proximity-trader\sim001.log
    <NinjaTrader user data root>\proximity-trader\sim001.reserved

Before submission the log includes quote snapshots every 30 seconds by default.
After submission, it includes read-only entry order state, fill quantity and
average fill (when exposed by ATI), plus the observed Last price. It does not
independently verify the ATM exit orders or their prices. Check them directly
in NinjaTrader. An absent ATI status is UNKNOWN, not a failed or filled order.

A persistent reservation and no-overwrite file move prevent duplicate
submission with the same ID. If an attempt fails after reservation, there is
no automatic retry. Do not remove the reservation to retry; reconcile
orders in NinjaTrader first. A given ID can be used only once (the log also
uses exclusive creation). Use a unique ID for a genuinely new plan.
Ctrl+C or the end of monitoring does NOT cancel any working order or flatten
a position. Market data disconnection before submission aborts; status
monitoring after submission may report unknown. No automatic flatten,
stop adjustment, or resubmission is sent.

The reader is a foreground service class/loop, not an installed Windows service.

## References

- NinjaTrader order files: https://static.ninjatrader.com/support/helpGuides/nt8/order_instruction_files_oif.htm
- Valid commands: https://static.ninjatrader.com/support/helpGuides/nt8/commands_and_valid_parameters.htm
- MNQ specifications: https://www.cmegroup.com/markets/equities/nasdaq/micro-e-mini-nasdaq-100/specs

Build and end-to-end execution require Windows, .NET Framework 4.8 and the
installed NinjaTrader DLL. These were unavailable in the creation environment.
No real OIF was sent.
