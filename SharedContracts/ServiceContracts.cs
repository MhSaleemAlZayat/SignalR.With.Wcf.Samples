using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.ServiceModel;

namespace SharedContracts;

[DataContract]
public class RegularCallResult
{
    [DataMember(Order = 1)]
    public string Echo { get; set; } = string.Empty;

    [DataMember(Order = 2)]
    public int Sum { get; set; }

    [DataMember(Order = 3)]
    public DateTime ServerUtcTime { get; set; }
}

[ServiceContract]
public interface IRegularOperationsService
{
    [OperationContract]
    RegularCallResult ExecuteRegularOperations(string message, int left, int right);
}

public interface IServerEventsCallback
{
    [OperationContract(IsOneWay = true)]
    void OnInfo(string text);

    [OperationContract(IsOneWay = true)]
    void OnProgress(int percentage, string detail);

    [OperationContract(IsOneWay = true)]
    void OnStockMarketUpdate(StockMarketUpdate update);
}

[ServiceContract(CallbackContract = typeof(IServerEventsCallback))]
public interface IDuplexServerEventsService
{
    [OperationContract]
    Guid Subscribe(string clientName);

    [OperationContract(IsOneWay = true)]
    void StartServerJob(Guid subscriptionId, int steps, int delayMilliseconds);

    [OperationContract(IsOneWay = true)]
    void StartStockStreaming(Guid subscriptionId);

    [OperationContract(IsOneWay = true)]
    void StopStockStreaming(Guid subscriptionId);

    [OperationContract(IsOneWay = true)]
    void Unsubscribe(Guid subscriptionId);
}

[DataContract]
public class StockQuoteSnapshot
{
    [DataMember(Order = 1)]
    public string StockName { get; set; } = string.Empty;

    [DataMember(Order = 2)]
    public decimal PreviousValue { get; set; }

    [DataMember(Order = 3)]
    public decimal CurrentValue { get; set; }

    [DataMember(Order = 4)]
    public decimal ChangePercent { get; set; }
}

[DataContract]
public class StockCandle
{
    [DataMember(Order = 1)]
    public string StockName { get; set; } = string.Empty;

    [DataMember(Order = 2)]
    public DateTime TimestampUtc { get; set; }

    [DataMember(Order = 3)]
    public decimal Open { get; set; }

    [DataMember(Order = 4)]
    public decimal High { get; set; }

    [DataMember(Order = 5)]
    public decimal Low { get; set; }

    [DataMember(Order = 6)]
    public decimal Close { get; set; }
}

[DataContract]
public class StockMarketUpdate
{
    [DataMember(Order = 1)]
    public DateTime GeneratedUtc { get; set; }

    [DataMember(Order = 2)]
    public List<StockQuoteSnapshot> Quotes { get; set; } = new List<StockQuoteSnapshot>();

    [DataMember(Order = 3)]
    public List<StockCandle> Candles { get; set; } = new List<StockCandle>();
}

public static class StockSampleSettings
{
    public static readonly string[] StockNames =
    {
        "EGX01", "EGX02", "EGX03", "EGX04", "EGX05", "EGX06", "EGX07", "EGX08", "EGX09", "EGX10",
        "EGX11", "EGX12", "EGX13", "EGX14", "EGX15", "EGX16", "EGX17", "EGX18", "EGX19", "EGX20",
        "EGX21", "EGX22", "EGX23", "EGX24", "EGX25", "EGX26", "EGX27", "EGX28", "EGX29", "EGX30"
    };

    public static string ResolveDatabasePath()
    {
        var envPath = Environment.GetEnvironmentVariable("STOCK_DB_PATH");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            return envPath;
        }

        var solutionDirectory = TryFindSolutionDirectory();
        var baseDirectory = solutionDirectory == null
            ? Path.Combine(Environment.CurrentDirectory, "stock-data")
            : Path.Combine(solutionDirectory, "stock-data");

        Directory.CreateDirectory(baseDirectory);
        return Path.Combine(baseDirectory, "stocks.db");
    }

    public static string BuildLiteDbSharedConnectionString(string databasePath)
    {
        return "Filename=" + databasePath + ";Connection=shared";
    }

    private static string? TryFindSolutionDirectory()
    {
        var directory = new DirectoryInfo(Environment.CurrentDirectory);
        while (directory != null)
        {
            var solutionPath = Path.Combine(directory.FullName, "SignalRWithWcfSamples.sln");
            if (File.Exists(solutionPath))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
