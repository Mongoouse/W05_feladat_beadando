using System.Globalization;

namespace MeetingNotesAPI.Statistics;

/// <summary>
/// W05 – a megbeszélés-statisztika aggregálása.
/// Tiszta, állapotmentes logika: adatbázis és HTTP nélkül unit-tesztelhető.
///
/// Aggregációs szabályok (a README is ezt dokumentálja):
///  1. Csak az <c>ownerId</c>-hoz tartozó rekordok számítanak (a controller már az
///     adatbázisban is szűr, ez itt második védelmi vonal).
///  2. A rekord időpontját UTC-ből a megadott időzónára (alapból Europe/Budapest)
///     váltjuk, és a HELYI naptári nap dönti el, melyik időszakba kerül.
///  3. A <c>from</c> és a <c>to</c> is beleszámít (zárt intervallum, helyi napok).
///  4. A hét hétfőn kezdődik (ISO 8601), a hónap 1-jén.
///  5. Üres időszakok is szerepelnek 0 értékekkel, hogy a diagram tengelye folytonos legyen.
/// </summary>
public sealed class MeetingStatsService
{
    /// <summary>A leghosszabb lekérdezhető időszak napokban.</summary>
    public const int MaxRangeDays = 366;

    /// <summary>Az alapértelmezett időzóna (Windows és Linux alatt is működik .NET 6+ / ICU mellett).</summary>
    public const string DefaultTimeZoneId = "Europe/Budapest";

    /// <summary>
    /// Szöveges groupBy paraméter értelmezése ("day", "week", "month"; kis- és nagybetű mindegy).
    /// </summary>
    public static bool TryParseGroupBy(string? value, out StatsGroupBy groupBy)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "day": groupBy = StatsGroupBy.Day; return true;
            case "week": groupBy = StatsGroupBy.Week; return true;
            case "month": groupBy = StatsGroupBy.Month; return true;
            default: groupBy = default; return false;
        }
    }

    /// <summary>
    /// A lekérdezési paraméterek ellenőrzése. null = rendben, egyébként a magyar hibaüzenet,
    /// amelyet a controller HTTP 400 ProblemDetails válaszba tesz.
    /// </summary>
    public static string? Validate(DateOnly from, DateOnly to)
    {
        if (from > to)
            return "A kezdő dátum nem lehet későbbi a záró dátumnál.";
        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            return $"Legfeljebb {MaxRangeDays} napos időszak kérhető le.";
        return null;
    }

    /// <summary>
    /// Az ownerId felhasználó megbeszéléseinek összesítése a [from, to] helyi napokra.
    /// </summary>
    /// <exception cref="ArgumentException">Érvénytelen időszak esetén (lásd <see cref="Validate"/>).</exception>
    public MeetingStatsResult Aggregate(
        IEnumerable<MeetingStatRecord> records,
        string ownerId,
        DateOnly from,
        DateOnly to,
        StatsGroupBy groupBy,
        TimeZoneInfo? timeZone = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        var error = Validate(from, to);
        if (error is not null) throw new ArgumentException(error);

        var tz = timeZone ?? TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);

        // 1) Az összes időszak előre, nullákkal – így az üres napok/hetek is látszanak.
        var buckets = new SortedDictionary<DateOnly, StatsBucket>();
        for (var start = BucketStart(from, groupBy); start <= to; start = NextBucket(start, groupBy))
            buckets[start] = new StatsBucket { Start = start };

        var totals = new StatusCounts();

        // 2) Rekordonként: tulajdonos-szűrés, helyi napra váltás, időszakba sorolás.
        foreach (var r in records)
        {
            if (!string.Equals(r.OwnerId, ownerId, StringComparison.Ordinal))
                continue;

            var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(r.CreatedAtUtc, tz).DateTime);
            if (localDay < from || localDay > to)
                continue;

            var bucket = buckets[BucketStart(localDay, groupBy)];
            Count(bucket, r.Status);
            Count(totals, r.Status);
        }

        var finished = totals.Completed + totals.Failed + totals.Cancelled;
        return new MeetingStatsResult
        {
            From = from,
            To = to,
            GroupBy = groupBy.ToString().ToLowerInvariant(),
            TimeZone = tz.Id,
            Totals = totals,
            SuccessRatePercent = finished == 0 ? null : Math.Round(100.0 * totals.Completed / finished, 1),
            Buckets = buckets.Values.ToList(),
        };
    }

    /// <summary>Annak az időszaknak az első napja, amelybe a nap esik.</summary>
    public static DateOnly BucketStart(DateOnly day, StatsGroupBy groupBy) => groupBy switch
    {
        StatsGroupBy.Day => day,
        // ISO-hét: hétfő az első nap. DayOfWeek: vasárnap = 0, ezért (x + 6) % 7 = hétfőtől eltelt napok.
        StatsGroupBy.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        StatsGroupBy.Month => new DateOnly(day.Year, day.Month, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(groupBy)),
    };

    private static DateOnly NextBucket(DateOnly start, StatsGroupBy groupBy) => groupBy switch
    {
        StatsGroupBy.Day => start.AddDays(1),
        StatsGroupBy.Week => start.AddDays(7),
        StatsGroupBy.Month => start.AddMonths(1),
        _ => throw new ArgumentOutOfRangeException(nameof(groupBy)),
    };

    /// <summary>Egy rekord hozzáadása a megfelelő státuszszámlálóhoz.</summary>
    private static void Count(StatusCounts c, string? status)
    {
        c.All++;
        switch (status?.Trim().ToLower(CultureInfo.InvariantCulture))
        {
            case "completed": c.Completed++; break;
            case "failed": c.Failed++; break;
            case "queued":
            case "running": c.InProgress++; break;
            case "cancelled":
            case "canceled": c.Cancelled++; break;
            default: c.Other++; break;
        }
    }
}
