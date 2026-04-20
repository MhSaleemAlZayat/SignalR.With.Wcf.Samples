using System;
using System.ServiceModel;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using SharedContracts;
using WpfSignalRBridge.SignalR;

namespace WpfSignalRBridge.Wcf;

public sealed class WcfSignalRCoordinator : IDisposable
{
    private const string RegularAddress = "net.tcp://localhost:8086/wcf/regular";
    private const string DuplexAddress = "net.tcp://localhost:8090/wcf/duplex";

    private readonly IHubContext<SignalRBridgeHub> _hubContext;
    private readonly object _gate = new();

    private readonly WcfCallbackReceiver _callbackReceiver;
    private readonly InstanceContext _callbackContext;

    private ChannelFactory<IRegularOperationsService>? _regularFactory;
    private IRegularOperationsService? _regularClient;

    private DuplexChannelFactory<IDuplexServerEventsService>? _duplexFactory;
    private IDuplexServerEventsService? _duplexClient;
    private Guid _subscriptionId;
    private bool _stockStreamingStarted;

    public WcfSignalRCoordinator(IHubContext<SignalRBridgeHub> hubContext)
    {
        _hubContext = hubContext;
        _callbackReceiver = new WcfCallbackReceiver(
            info => _ = BroadcastAsync("CallbackEvent", "WCF callback info: " + info),
            (progress, detail) => _ = BroadcastAsync("CallbackEvent", "WCF callback progress " + progress + "%: " + detail),
            update => _ = BroadcastStockUpdateAsync(update));

        _callbackContext = new InstanceContext(_callbackReceiver);
    }

    public async Task ExecuteRegularAsync(string message, int left, int right)
    {
        try
        {
            var client = EnsureRegularClient();
            var response = await Task.Run(() => client.ExecuteRegularOperations(message, left, right));

            await BroadcastAsync(
                "RegularResult",
                "Regular call result => Echo: '" + response.Echo + "', Sum: " + response.Sum + ", Utc: " + response.ServerUtcTime.ToString("u"));
        }
        catch (Exception ex)
        {
            await BroadcastAsync("ServerLog", "Regular WCF call failed: " + ex.Message);
        }
    }

    public async Task StartDuplexAsync(string clientName, int steps, int delayMilliseconds)
    {
        try
        {
            var client = EnsureDuplexClient();
            await EnsureSubscriptionAsync(client, clientName);

            await Task.Run(() => client.StartServerJob(_subscriptionId, steps, delayMilliseconds));
            await BroadcastAsync("ServerLog", "Requested WCF server callback job.");
        }
        catch (Exception ex)
        {
            await BroadcastAsync("ServerLog", "Duplex WCF call failed: " + ex.Message);
        }
    }

    public async Task StartStockStreamingAsync(string clientName)
    {
        try
        {
            var client = EnsureDuplexClient();
            await EnsureSubscriptionAsync(client, clientName);

            await Task.Run(() => client.StartStockStreaming(_subscriptionId));
            _stockStreamingStarted = true;
            await BroadcastAsync("ServerLog", "Requested WCF stock streaming.");
        }
        catch (Exception ex)
        {
            await BroadcastAsync("ServerLog", "Start stock stream failed: " + ex.Message);
        }
    }

    public async Task StopStockStreamingAsync()
    {
        if (_subscriptionId == Guid.Empty || _duplexClient == null || !_stockStreamingStarted)
        {
            return;
        }

        try
        {
            var id = _subscriptionId;
            await Task.Run(() => _duplexClient.StopStockStreaming(id));
            _stockStreamingStarted = false;
            await BroadcastAsync("ServerLog", "Stopped WCF stock streaming.");
        }
        catch (Exception ex)
        {
            await BroadcastAsync("ServerLog", "Stop stock stream failed: " + ex.Message);
        }
    }

    public async Task StopDuplexAsync()
    {
        if (_subscriptionId == Guid.Empty || _duplexClient == null)
        {
            return;
        }

        try
        {
            var id = _subscriptionId;
            if (_stockStreamingStarted)
            {
                await Task.Run(() => _duplexClient.StopStockStreaming(id));
                _stockStreamingStarted = false;
            }

            await Task.Run(() => _duplexClient.Unsubscribe(id));
            _subscriptionId = Guid.Empty;
            await BroadcastAsync("ServerLog", "Unsubscribed from WCF callbacks.");
        }
        catch (Exception ex)
        {
            await BroadcastAsync("ServerLog", "Failed to unsubscribe from WCF callbacks: " + ex.Message);
        }
    }

    public void Dispose()
    {
        try
        {
            StopDuplexAsync().GetAwaiter().GetResult();
        }
        catch
        {
        }

        CloseClient(_regularClient as ICommunicationObject);
        CloseClient(_duplexClient as ICommunicationObject);
        CloseClient(_regularFactory);
        CloseClient(_duplexFactory);
    }

    private async Task EnsureSubscriptionAsync(IDuplexServerEventsService client, string clientName)
    {
        if (_subscriptionId == Guid.Empty)
        {
            _subscriptionId = await Task.Run(() => client.Subscribe(clientName));
            await BroadcastAsync("ServerLog", "Subscribed to WCF callback channel: " + _subscriptionId);
        }
    }

    private IRegularOperationsService EnsureRegularClient()
    {
        lock (_gate)
        {
            if (_regularClient != null)
            {
                return _regularClient;
            }

            var binding = new NetTcpBinding(SecurityMode.None);
            _regularFactory = new ChannelFactory<IRegularOperationsService>(binding, new EndpointAddress(RegularAddress));
            _regularClient = _regularFactory.CreateChannel();
            (_regularClient as ICommunicationObject)?.Open();
            return _regularClient;
        }
    }

    private IDuplexServerEventsService EnsureDuplexClient()
    {
        lock (_gate)
        {
            if (_duplexClient != null)
            {
                return _duplexClient;
            }

            var binding = new NetTcpBinding(SecurityMode.None)
            {
                ReliableSession = { Enabled = true }
            };

            _duplexFactory = new DuplexChannelFactory<IDuplexServerEventsService>(
                _callbackContext,
                binding,
                new EndpointAddress(DuplexAddress));

            _duplexClient = _duplexFactory.CreateChannel();
            (_duplexClient as ICommunicationObject)?.Open();
            return _duplexClient;
        }
    }

    private Task BroadcastAsync(string method, string message)
    {
        return _hubContext.Clients.All.SendAsync(method, message);
    }

    private Task BroadcastStockUpdateAsync(StockMarketUpdate update)
    {
        return _hubContext.Clients.All.SendAsync("StockMarketUpdate", update);
    }

    private static void CloseClient(ICommunicationObject? obj)
    {
        if (obj == null)
        {
            return;
        }

        try
        {
            if (obj.State == CommunicationState.Faulted)
            {
                obj.Abort();
            }
            else
            {
                obj.Close();
            }
        }
        catch
        {
            obj.Abort();
        }
    }
}
