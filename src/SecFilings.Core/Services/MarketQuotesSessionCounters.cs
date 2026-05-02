namespace SecFilings.Core.Services;

/// <summary>
/// Contadores en memoria desde el arranque de la aplicación (peticiones de cotización FX y cripto sin clave, y acciones Finnhub).
/// </summary>
public static class MarketQuotesSessionCounters
{
    private static int _frankfurterOk;
    private static int _coinGeckoOk;
    private static int _finnhubEquityOk;

    public static int FrankfurterSuccessfulCalls => Volatile.Read(ref _frankfurterOk);

    public static int CoinGeckoSuccessfulCalls => Volatile.Read(ref _coinGeckoOk);

    public static int FinnhubEquitySuccessfulCalls => Volatile.Read(ref _finnhubEquityOk);

    public static void RecordFrankfurterSuccess() => Interlocked.Increment(ref _frankfurterOk);

    public static void RecordCoinGeckoSuccess() => Interlocked.Increment(ref _coinGeckoOk);

    public static void RecordFinnhubEquitySuccess() => Interlocked.Increment(ref _finnhubEquityOk);
}
