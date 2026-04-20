using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using WpfSignalRBridge.Wcf;

namespace WpfSignalRBridge.SignalR;

public sealed class SignalRBridgeHub : Hub
{
    private readonly WcfSignalRCoordinator _coordinator;

    public SignalRBridgeHub(WcfSignalRCoordinator coordinator)
    {
        _coordinator = coordinator;
    }

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync("ServerLog", "SignalR connected: " + Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public Task InvokeRegular(string message, int left, int right)
    {
        return _coordinator.ExecuteRegularAsync(message, left, right);
    }

    public Task StartDuplexDemo(string clientName, int steps, int delayMilliseconds)
    {
        return _coordinator.StartDuplexAsync(clientName, steps, delayMilliseconds);
    }

    public Task StopDuplexDemo()
    {
        return _coordinator.StopDuplexAsync();
    }

    public Task StartStockStream(string clientName)
    {
        return _coordinator.StartStockStreamingAsync(clientName);
    }

    public Task StopStockStream()
    {
        return _coordinator.StopStockStreamingAsync();
    }
}
