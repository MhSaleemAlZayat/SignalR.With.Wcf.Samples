using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.ServiceModel.Description;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;
using SharedContracts;

namespace WcfServer;

internal static class Program
{
    private static void Main()
    {
        var regularAddress = new Uri("net.tcp://localhost:8086/wcf/regular");
        var duplexAddress = new Uri("net.tcp://localhost:8090/wcf/duplex");
        var databasePath = StockSampleSettings.ResolveDatabasePath();
        var stockDataReader = new StockDataReader(databasePath);
        var duplexService = new DuplexServerEventsService(stockDataReader);

        using (var regularHost = BuildRegularHost(regularAddress))
        using (var duplexHost = BuildDuplexHost(duplexService, duplexAddress))
        {
            regularHost.Open();
            duplexHost.Open();

            Console.WriteLine("WCF server is running.");
            Console.WriteLine("Regular endpoint: " + regularAddress);
            Console.WriteLine("Duplex endpoint : " + duplexAddress);
            Console.WriteLine("Stock DB path   : " + databasePath);
            Console.WriteLine("Press ENTER to stop.");
            Console.ReadLine();
        }

        duplexService.Dispose();
    }

    private static ServiceHost BuildRegularHost(Uri baseAddress)
    {
        var host = new ServiceHost(typeof(RegularOperationsService), baseAddress);
        host.AddServiceEndpoint(typeof(IRegularOperationsService), new NetTcpBinding(SecurityMode.None), string.Empty);

        var metadata = host.Description.Behaviors.Find<ServiceMetadataBehavior>();
        if (metadata == null)
        {
            metadata = new ServiceMetadataBehavior();
            host.Description.Behaviors.Add(metadata);
        }

        host.AddServiceEndpoint(typeof(IMetadataExchange), MetadataExchangeBindings.CreateMexTcpBinding(), "mex");
        return host;
    }

    private static ServiceHost BuildDuplexHost(DuplexServerEventsService service, Uri baseAddress)
    {
        var host = new ServiceHost(service, baseAddress);
        var binding = new NetTcpBinding(SecurityMode.None)
        {
            ReliableSession = { Enabled = true }
        };

        host.AddServiceEndpoint(typeof(IDuplexServerEventsService), binding, string.Empty);

        var metadata = host.Description.Behaviors.Find<ServiceMetadataBehavior>();
        if (metadata == null)
        {
            metadata = new ServiceMetadataBehavior();
            host.Description.Behaviors.Add(metadata);
        }

        host.AddServiceEndpoint(typeof(IMetadataExchange), MetadataExchangeBindings.CreateMexTcpBinding(), "mex");
        return host;
    }
}

internal sealed class RegularOperationsService : IRegularOperationsService
{
    public RegularCallResult ExecuteRegularOperations(string message, int left, int right)
    {
        return new RegularCallResult
        {
            Echo = "Echo from WCF server: " + message,
            Sum = left + right,
            ServerUtcTime = DateTime.UtcNow
        };
    }
}

[ServiceBehavior(InstanceContextMode = InstanceContextMode.Single, ConcurrencyMode = ConcurrencyMode.Multiple)]
internal sealed class DuplexServerEventsService : IDuplexServerEventsService, IDisposable
{
    private readonly ConcurrentDictionary<Guid, IServerEventsCallback> _subscribers = new ConcurrentDictionary<Guid, IServerEventsCallback>();
    private readonly ConcurrentDictionary<Guid, byte> _stockStreamingSubscribers = new ConcurrentDictionary<Guid, byte>();
    private readonly StockDataReader _stockDataReader;
    private readonly Timer _stockTimer;
    private int _isStockTickRunning;

    public DuplexServerEventsService(StockDataReader stockDataReader)
    {
        _stockDataReader = stockDataReader;
        _stockTimer = new Timer(_ => PublishStockUpdate(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public Guid Subscribe(string clientName)
    {
        var callback = OperationContext.Current.GetCallbackChannel<IServerEventsCallback>();
        var id = Guid.NewGuid();
        _subscribers[id] = callback;

        callback.OnInfo("Connected to callback channel as '" + clientName + "'.");
        callback.OnInfo("Use StartServerJob or StartStockStreaming to receive callbacks.");

        return id;
    }

    public void StartServerJob(Guid subscriptionId, int steps, int delayMilliseconds)
    {
        if (!_subscribers.TryGetValue(subscriptionId, out var callback))
        {
            return;
        }

        if (steps <= 0)
        {
            steps = 5;
        }

        if (delayMilliseconds < 100)
        {
            delayMilliseconds = 300;
        }

        Task.Run(async () =>
        {
            try
            {
                callback.OnInfo("Server job started. Steps: " + steps + ", Delay: " + delayMilliseconds + "ms");

                for (var step = 1; step <= steps; step++)
                {
                    await Task.Delay(delayMilliseconds).ConfigureAwait(false);
                    var progress = (int)Math.Round((double)step / steps * 100);
                    callback.OnProgress(progress, "Processing step " + step + " of " + steps + ".");
                }

                callback.OnInfo("Server job completed successfully.");
            }
            catch (Exception ex)
            {
                callback.OnInfo("Callback channel faulted: " + ex.Message);
                RemoveSubscriber(subscriptionId);
            }
        });
    }

    public void StartStockStreaming(Guid subscriptionId)
    {
        if (_subscribers.TryGetValue(subscriptionId, out var callback))
        {
            _stockStreamingSubscribers[subscriptionId] = 0;
            callback.OnInfo("Stock streaming enabled.");
        }
    }

    public void StopStockStreaming(Guid subscriptionId)
    {
        _stockStreamingSubscribers.TryRemove(subscriptionId, out _);
    }

    public void Unsubscribe(Guid subscriptionId)
    {
        RemoveSubscriber(subscriptionId);
    }

    public void Dispose()
    {
        _stockTimer.Dispose();
    }

    private void PublishStockUpdate()
    {
        if (_stockStreamingSubscribers.IsEmpty)
        {
            return;
        }

        if (Interlocked.Exchange(ref _isStockTickRunning, 1) == 1)
        {
            return;
        }

        try
        {
            var update = _stockDataReader.ReadMarketUpdate();
            if (update.Quotes.Count == 0)
            {
                return;
            }

            foreach (var subscriptionId in _stockStreamingSubscribers.Keys)
            {
                if (!_subscribers.TryGetValue(subscriptionId, out var callback))
                {
                    _stockStreamingSubscribers.TryRemove(subscriptionId, out _);
                    continue;
                }

                try
                {
                    callback.OnStockMarketUpdate(update);
                }
                catch
                {
                    RemoveSubscriber(subscriptionId);
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isStockTickRunning, 0);
        }
    }

    private void RemoveSubscriber(Guid subscriptionId)
    {
        _stockStreamingSubscribers.TryRemove(subscriptionId, out _);
        _subscribers.TryRemove(subscriptionId, out _);
    }
}

internal sealed class StockDataReader
{
    private readonly string _databaseConnectionString;

    public StockDataReader(string databasePath)
    {
        _databaseConnectionString = StockSampleSettings.BuildLiteDbSharedConnectionString(databasePath);
    }

    public StockMarketUpdate ReadMarketUpdate()
    {
        var now = DateTime.UtcNow;
        var update = new StockMarketUpdate
        {
            GeneratedUtc = now
        };

        using (var database = new LiteDatabase(_databaseConnectionString))
        {
            var ticks = database.GetCollection<StockTickRecord>("stock_ticks");
            foreach (var stockName in StockSampleSettings.StockNames)
            {
                var latest = ticks.Query()
                    .Where(x => x.StockName == stockName)
                    .OrderByDescending(x => x.TimestampUtc)
                    .Limit(2)
                    .ToList();

                if (latest.Count == 0)
                {
                    continue;
                }

                var current = latest[0];
                var previous = latest.Count > 1 ? latest[1] : latest[0];
                var changePercent = previous.Price == 0
                    ? 0
                    : Math.Round((current.Price - previous.Price) / previous.Price * 100m, 4);

                update.Quotes.Add(new StockQuoteSnapshot
                {
                    StockName = stockName,
                    PreviousValue = previous.Price,
                    CurrentValue = current.Price,
                    ChangePercent = changePercent
                });

                var oneSecondWindowStart = now.AddSeconds(-1);
                var ticksInWindow = ticks.Query()
                    .Where(x => x.StockName == stockName && x.TimestampUtc >= oneSecondWindowStart && x.TimestampUtc <= now)
                    .OrderBy(x => x.TimestampUtc)
                    .ToList();

                if (ticksInWindow.Count == 0)
                {
                    ticksInWindow = new List<StockTickRecord> { previous, current };
                }

                var candleTimestamp = new DateTime(
                    now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond),
                    DateTimeKind.Utc);

                update.Candles.Add(new StockCandle
                {
                    StockName = stockName,
                    TimestampUtc = candleTimestamp,
                    Open = ticksInWindow.First().Price,
                    High = ticksInWindow.Max(x => x.Price),
                    Low = ticksInWindow.Min(x => x.Price),
                    Close = ticksInWindow.Last().Price
                });
            }
        }

        return update;
    }
}

internal sealed class StockTickRecord
{
    [BsonId]
    public int Id { get; set; }

    public string StockName { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public DateTime TimestampUtc { get; set; }
}
