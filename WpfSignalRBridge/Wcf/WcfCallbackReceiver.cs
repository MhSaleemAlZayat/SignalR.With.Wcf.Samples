using System;
using System.ServiceModel;
using SharedContracts;

namespace WpfSignalRBridge.Wcf;

[CallbackBehavior(UseSynchronizationContext = false, ConcurrencyMode = ConcurrencyMode.Multiple)]
public sealed class WcfCallbackReceiver : IServerEventsCallback
{
    private readonly Action<string> _onInfo;
    private readonly Action<int, string> _onProgress;
    private readonly Action<StockMarketUpdate> _onStockMarketUpdate;

    public WcfCallbackReceiver(
        Action<string> onInfo,
        Action<int, string> onProgress,
        Action<StockMarketUpdate> onStockMarketUpdate)
    {
        _onInfo = onInfo;
        _onProgress = onProgress;
        _onStockMarketUpdate = onStockMarketUpdate;
    }

    public void OnInfo(string text)
    {
        _onInfo(text);
    }

    public void OnProgress(int percentage, string detail)
    {
        _onProgress(percentage, detail);
    }

    public void OnStockMarketUpdate(StockMarketUpdate update)
    {
        _onStockMarketUpdate(update);
    }
}
