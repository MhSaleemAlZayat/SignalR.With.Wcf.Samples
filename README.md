# SignalR + WCF + WPF Stock Market Simulator

This repository is a complete sample that demonstrates how to bridge classic WCF services into a modern real-time UI experience using SignalR and WPF.

It includes:
- A background stock data generator (`StockDataFeeder`) writing ticks to a local database.
- A WCF server (`WcfServer`) exposing regular operations and duplex callbacks.
- A WPF desktop app (`WpfSignalRBridge`) hosting a local SignalR hub and rendering live stock data in both a grid and a candlestick chart.

## What This Sample Demonstrates

1. **Regular WCF request/response**
- Call a normal WCF method and display the response.

2. **WCF duplex callbacks**
- Subscribe from client side and receive server-pushed callback events.

3. **Live stock market simulation (auto mode)**
- 30 simulated EGX-style symbols (`EGX01` to `EGX30`).
- New ticks generated every ~400ms.
- WCF polls database every 1 second and pushes aggregated updates.
- WPF receives updates through SignalR automatically on startup.

## Solution Architecture

**Data Flow**

`StockDataFeeder` -> writes ticks to LiteDB -> `WcfServer` reads and aggregates -> WCF duplex callback -> `WpfSignalRBridge` coordinator -> SignalR hub -> WPF SignalR client -> UI grid + chart

**Why SignalR here?**

The WPF app contains both:
- a local SignalR server endpoint (hub), and
- a local SignalR client connection.

This pattern makes message distribution and UI broadcasting simple while still integrating WCF contracts and callback channels.

## Projects

### `SharedContracts`
Shared models and contracts for:
- WCF regular service operations.
- WCF duplex callback operations.
- Stock update DTOs (quotes + candles).
- Shared stock symbol list and LiteDB connection helpers.

### `StockDataFeeder` (`net8.0`)
Generates pseudo-market ticks continuously:
- Uses 30 symbols from `StockSampleSettings.StockNames`.
- Applies random volatility per symbol per cycle.
- Stores ticks in `stock_ticks` collection (LiteDB).

### `WcfServer` (`net48`)
Self-hosted WCF server with:
- `IRegularOperationsService` (regular function calls).
- `IDuplexServerEventsService` (callbacks).
- Stock streaming callbacks (`OnStockMarketUpdate`).
- 1-second polling timer to publish quote snapshots + 1-second candles.

### `WpfSignalRBridge` (`net8.0-windows`)
Desktop UI and SignalR bridge:
- Hosts local SignalR hub: `http://localhost:5056/bridgeHub`.
- Connects local SignalR client on app load.
- Auto-starts stock stream without button clicks.
- Displays:
- Stock DataGrid (`Stock Name`, `Previous Value`, `Current Value`, `Change %`).
- Dynamic candlestick chart for selected symbol.
- Change column color rules:
- Green when value is positive.
- Red when value is negative.

## Requirements

- .NET SDK installed (tested with modern SDKs, mixed framework solution).
- Windows environment (WPF + .NET Framework WCF host).

## Build

```powershell
$env:DOTNET_CLI_HOME = (Join-Path $PWD '.dotnet')
dotnet restore .\SignalRWithWcfSamples.sln
dotnet build .\SignalRWithWcfSamples.sln -c Release --no-restore -m:1
```

`-m:1` is intentionally used to avoid intermittent parallel-build cancellation in mixed-target environments.

## Run Sequence

Run in this exact order:

1. Start feeder:

```powershell
dotnet run --project .\StockDataFeeder\StockDataFeeder.csproj
```

2. Start WCF server:

```powershell
dotnet run --project .\WcfServer\WcfServer.csproj
```

3. Start WPF app:

```powershell
dotnet run --project .\WpfSignalRBridge\WpfSignalRBridge.csproj
```

## UI Behavior

### Automatic stock mode
- Stock streaming starts automatically after WPF connects to SignalR.
- No manual button click is required for live market updates.

### Grid view
- Shows all 30 symbols.
- `Change %` cell background is:
- Green for positive values.
- Red for negative values.

### Chart view
- Candlestick chart updates continuously.
- Use `Chart Stock` selector to switch the displayed symbol.

### Other WCF scenarios
- `Invoke Regular Function` tests regular WCF calls.
- `Start Callback Job` / `Stop Callback` test duplex callback messages.

## Data Storage and Configuration

- Default DB path: `<solution-root>\stock-data\stocks.db`
- Override DB path with environment variable:

```powershell
$env:STOCK_DB_PATH = "D:\my-path\stocks.db"
```

Both feeder and server use LiteDB shared mode (`Connection=shared`) so concurrent read/write is supported.

## Endpoints

- Regular WCF endpoint: `net.tcp://localhost:8086/wcf/regular`
- Duplex WCF endpoint: `net.tcp://localhost:8090/wcf/duplex`
- SignalR hub endpoint: `http://localhost:5056/bridgeHub`

## Troubleshooting

### "File is being used by another process" for `stocks.db`
- Ensure you are using the latest code (shared LiteDB mode is already configured).
- Stop old feeder/server processes and restart in the run sequence above.

### WPF opens but no stock updates
- Confirm feeder and WCF server are running first.
- Check WPF live output panel for `Auto stock stream started.` and callback logs.

### Hub call failed due to server error
- Keep `WcfServer` running and reachable on configured endpoints.
- Verify ports `8086`, `8090`, and `5056` are available.
