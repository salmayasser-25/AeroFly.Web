using AeroFly.Web.Application.Common;
using AeroFly.Web.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Infrastructure.Services;

public sealed class CurrencyService : ICurrencyService
{
    private static readonly HashSet<string> ZeroDecimalCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "JPY", "KRW", "VND", "CLP"
    };

    private readonly ApplicationDbContext _db;
    private readonly IRedisCacheService _cache;

    public CurrencyService(ApplicationDbContext db, IRedisCacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<bool> IsSupportedCurrencyAsync(string currencyCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3)
            return false;

        var rates = await GetRatesMapAsync(ct);
        return rates.ContainsKey(currencyCode.ToUpperInvariant());
    }

    public async Task<(decimal ConvertedAmount, decimal ExchangeRate)> ConvertFromUsdAsync(
        decimal usdAmount,
        string targetCurrency,
        CancellationToken ct = default)
    {
        var normalized = targetCurrency.Trim().ToUpperInvariant();
        if (normalized == "USD")
        {
            return (decimal.Round(usdAmount, 2, MidpointRounding.AwayFromZero), 1.000000m);
        }

        var rates = await GetRatesMapAsync(ct);
        if (!rates.TryGetValue(normalized, out var rate))
        {
            throw new ValidationFailedException($"Unsupported currency '{normalized}'.");
        }

        var decimals = ZeroDecimalCurrencies.Contains(normalized) ? 0 : 2;
        var converted = decimal.Round(usdAmount * rate, decimals, MidpointRounding.AwayFromZero);
        return (converted, rate);
    }

    public long ToStripeMinorUnits(decimal amount, string currency)
    {
        if (ZeroDecimalCurrencies.Contains(currency))
            return (long)decimal.Round(amount, 0, MidpointRounding.AwayFromZero);

        return (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
    }

    public decimal FromStripeMinorUnits(long minorUnits, string currency)
    {
        if (ZeroDecimalCurrencies.Contains(currency))
            return minorUnits;

        return decimal.Round(minorUnits / 100m, 2, MidpointRounding.AwayFromZero);
    }

    private async Task<Dictionary<string, decimal>> GetRatesMapAsync(CancellationToken ct)
    {
        return await _cache.GetOrCreateAsync(
            "currency:rates",
            async () =>
            {
                var list = await _db.CurrencyRates.AsNoTracking().ToListAsync(ct);
                return list.ToDictionary(r => r.CurrencyCode.ToUpperInvariant(), r => r.RateFromUsd);
            },
            TimeSpan.FromMinutes(30),
            ct);
    }
}
