using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.AspNetCore.SignalR.Client;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using SharedContracts;

namespace WpfSignalRBridge;

public partial class MainWindow : Window
{
    private readonly HubConnection _hubConnection;
    private readonly ObservableCollection<StockRowDisplay> _stockRows = new();
    private readonly Dictionary<string, List<StockCandle>> _candlesByStock = new(StringComparer.OrdinalIgnoreCase);
    private readonly CandleStickSeries _candleSeries;
    private string _selectedChartStock = StockSampleSettings.StockNames[0];
    private bool _autoStockStreamRequested;

    public MainWindow()
    {
        InitializeComponent();

        CandlePlotModel = BuildPlotModel(out _candleSeries);
        DataContext = this;

        foreach (var stockName in StockSampleSettings.StockNames)
        {
            _stockRows.Add(new StockRowDisplay(stockName));
            _candlesByStock[stockName] = new List<StockCandle>();
        }

        StocksDataGrid.ItemsSource = _stockRows;
        ChartStockComboBox.ItemsSource = StockSampleSettings.StockNames;
        ChartStockComboBox.SelectedItem = _selectedChartStock;

        _hubConnection = new HubConnectionBuilder()
            .WithUrl("http://localhost:5056/bridgeHub")
            .WithAutomaticReconnect()
            .Build();

        _hubConnection.On<string>("ServerLog", message => AddEvent(message));
        _hubConnection.On<string>("RegularResult", message => AddEvent(message));
        _hubConnection.On<string>("CallbackEvent", message => AddEvent(message));
        _hubConnection.On<StockMarketUpdate>("StockMarketUpdate", HandleStockMarketUpdate);
        _hubConnection.Reconnected += async _ =>
        {
            _autoStockStreamRequested = false;
            await EnsureAutoStockStreamingAsync();
        };

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    public PlotModel CandlePlotModel { get; }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _hubConnection.StartAsync();
            AddEvent("SignalR client connected to local hub.");
            await EnsureAutoStockStreamingAsync();
        }
        catch (Exception ex)
        {
            AddEvent("Failed to connect SignalR client: " + ex.Message);
        }
    }

    private async void MainWindow_Closed(object? sender, EventArgs e)
    {
        try
        {
            if (_hubConnection.State == HubConnectionState.Connected)
            {
                await _hubConnection.InvokeCoreAsync("StopStockStream", Array.Empty<object?>());
            }

            await _hubConnection.DisposeAsync();
        }
        catch
        {
        }
    }

    private async void InvokeRegular_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInt(LeftNumberTextBox.Text, out var left) || !TryParseInt(RightNumberTextBox.Text, out var right))
        {
            AddEvent("Invalid number input for regular call.");
            return;
        }

        await InvokeHubMethodAsync("InvokeRegular", MessageTextBox.Text, left, right);
    }

    private async void StartCallback_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInt(StepsTextBox.Text, out var steps) || !TryParseInt(DelayTextBox.Text, out var delayMilliseconds))
        {
            AddEvent("Invalid callback step/delay input.");
            return;
        }

        await InvokeHubMethodAsync("StartDuplexDemo", ClientNameTextBox.Text, steps, delayMilliseconds);
    }

    private async void StopCallback_Click(object sender, RoutedEventArgs e)
    {
        await InvokeHubMethodAsync("StopDuplexDemo");
    }

    private void ChartStockComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ChartStockComboBox.SelectedItem is string stockName)
        {
            _selectedChartStock = stockName;
            RefreshCandles();
        }
    }

    private void HandleStockMarketUpdate(StockMarketUpdate update)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            foreach (var quote in update.Quotes)
            {
                var row = _stockRows.FirstOrDefault(x => x.StockName == quote.StockName);
                row?.SetValues(quote.PreviousValue, quote.CurrentValue, quote.ChangePercent);
            }

            foreach (var candle in update.Candles)
            {
                if (!_candlesByStock.TryGetValue(candle.StockName, out var list))
                {
                    continue;
                }

                if (list.Count > 0 && list[^1].TimestampUtc == candle.TimestampUtc)
                {
                    list[^1] = candle;
                }
                else
                {
                    list.Add(candle);
                }

                if (list.Count > 120)
                {
                    list.RemoveAt(0);
                }
            }

            RefreshCandles();
        });
    }

    private void RefreshCandles()
    {
        _candleSeries.Items.Clear();
        CandlePlotModel.Title = _selectedChartStock + " Candlestick (1 second interval)";

        if (_candlesByStock.TryGetValue(_selectedChartStock, out var candles))
        {
            foreach (var candle in candles.OrderBy(x => x.TimestampUtc).TakeLast(60))
            {
                _candleSeries.Items.Add(new HighLowItem(
                    DateTimeAxis.ToDouble(candle.TimestampUtc.ToLocalTime()),
                    (double)candle.High,
                    (double)candle.Low,
                    (double)candle.Open,
                    (double)candle.Close));
            }
        }

        CandlePlotModel.InvalidatePlot(true);
    }

    private async Task InvokeHubMethodAsync(string methodName, params object?[] args)
    {
        if (_hubConnection.State != HubConnectionState.Connected)
        {
            AddEvent("SignalR connection is not ready.");
            return;
        }

        try
        {
            await _hubConnection.InvokeCoreAsync(methodName, args);
        }
        catch (Exception ex)
        {
            AddEvent("Hub call failed (" + methodName + "): " + ex.Message);
        }
    }

    private async Task EnsureAutoStockStreamingAsync()
    {
        if (_autoStockStreamRequested || _hubConnection.State != HubConnectionState.Connected)
        {
            return;
        }

        try
        {
            await _hubConnection.InvokeCoreAsync("StartStockStream", new object?[] { ClientNameTextBox.Text });
            _autoStockStreamRequested = true;
            AddEvent("Auto stock stream started.");
        }
        catch (Exception ex)
        {
            AddEvent("Auto stock stream start failed: " + ex.Message);
        }
    }

    private void AddEvent(string message)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            EventsListBox.Items.Insert(0, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message);
        });
    }

    private static PlotModel BuildPlotModel(out CandleStickSeries candleSeries)
    {
        var model = new PlotModel
        {
            Title = "Candlestick"
        };

        model.Axes.Add(new DateTimeAxis
        {
            Position = AxisPosition.Bottom,
            StringFormat = "HH:mm:ss",
            IntervalType = DateTimeIntervalType.Seconds,
            MinorIntervalType = DateTimeIntervalType.Seconds
        });

        model.Axes.Add(new LinearAxis
        {
            Position = AxisPosition.Left,
            StringFormat = "0.0000"
        });

        candleSeries = new CandleStickSeries();

        model.Series.Add(candleSeries);
        return model;
    }

    private static bool TryParseInt(string input, out int value)
    {
        return int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}

public sealed class StockRowDisplay : INotifyPropertyChanged
{
    private decimal _previousValue;
    private decimal _currentValue;
    private decimal _changePercent;

    public StockRowDisplay(string stockName)
    {
        StockName = stockName;
    }

    public string StockName { get; }

    public string PreviousValueText => _previousValue.ToString("0.0000", CultureInfo.InvariantCulture);

    public string CurrentValueText => _currentValue.ToString("0.0000", CultureInfo.InvariantCulture);

    public string ChangePercentText => _changePercent.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture) + "%";

    public decimal ChangePercent => _changePercent;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetValues(decimal previousValue, decimal currentValue, decimal changePercent)
    {
        _previousValue = previousValue;
        _currentValue = currentValue;
        _changePercent = changePercent;
        OnPropertyChanged(nameof(PreviousValueText));
        OnPropertyChanged(nameof(CurrentValueText));
        OnPropertyChanged(nameof(ChangePercent));
        OnPropertyChanged(nameof(ChangePercentText));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
