using LiteDB;
using SharedContracts;

var databasePath = StockSampleSettings.ResolveDatabasePath();
var databaseConnectionString = StockSampleSettings.BuildLiteDbSharedConnectionString(databasePath);
Console.WriteLine("StockDataFeeder started.");
Console.WriteLine("Database: " + databasePath);
Console.WriteLine("Writing stock ticks every 400ms. Press Ctrl+C to stop.");

var random = new Random();
var prices = StockSampleSettings.StockNames.ToDictionary(
    stockName => stockName,
    _ => Math.Round(50m + (decimal)random.NextDouble() * 350m, 4));

using var database = new LiteDatabase(databaseConnectionString);
var ticks = database.GetCollection<StockTickRecord>("stock_ticks");
ticks.EnsureIndex(x => x.StockName);
ticks.EnsureIndex(x => x.TimestampUtc);

while (true)
{
    var now = DateTime.UtcNow;
    foreach (var stockName in StockSampleSettings.StockNames)
    {
        var currentPrice = prices[stockName];
        var volatility = (decimal)(random.NextDouble() * 0.04 - 0.02); // -2% to +2%
        var nextPrice = Math.Round(currentPrice * (1.0m + volatility), 4);
        if (nextPrice <= 0.1m)
        {
            nextPrice = 0.1m;
        }

        prices[stockName] = nextPrice;
        ticks.Insert(new StockTickRecord
        {
            StockName = stockName,
            Price = nextPrice,
            TimestampUtc = now
        });
    }

    await Task.Delay(400);
}

internal sealed class StockTickRecord
{
    public int Id { get; set; }

    public string StockName { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public DateTime TimestampUtc { get; set; }
}
