using System.Globalization;
using MeetingNotesAPI.Identity;
using MeetingNotesAPI.Infrastructure;
using MeetingNotesAPI.Statistics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MeetingNotesAPI.Controllers;

/// <summary>
/// W05 – megbeszélés-statisztika. ÚJ vezérlő, a meglévő végpontokat nem módosítja.
///
/// Hitelesítés: a ClientKeyMiddleware minden /api/* kérésnél bejelentkezett felhasználót követel
/// (különben 401), és a RequestClient.Get(...) adja a felhasználó belső azonosítóját.
/// Adatvédelem: a tulajdonos SOHA nem a kérésből jön; nincs olyan paraméter, amellyel
/// más felhasználó adatai lekérhetők. A szűrés már az adatbázis-lekérdezésben megtörténik.
/// </summary>
[ApiController]
[Route("api/stats")]
public sealed class StatsController(MeetingNotesAuthDbContext db, MeetingStatsService stats,
    MeetingStatusRefresher refresher) : ControllerBase
{
    /// <summary>
    /// A bejelentkezett felhasználó megbeszéléseinek összesítése egy időszakra.
    /// </summary>
    /// <param name="from">Kezdő nap (ÉÉÉÉ-HH-NN), budapesti idő szerint, beleértve.</param>
    /// <param name="to">Záró nap (ÉÉÉÉ-HH-NN), budapesti idő szerint, beleértve.</param>
    /// <param name="groupBy">Bontás: day, week (hétfőtől) vagy month. Alapértelmezés: day.</param>
    /// <response code="200">Összesítés; üres időszakra is 200, nullás értékekkel.</response>
    /// <response code="400">Hiányzó vagy hibás dátum, fordított időszak, 366 napnál hosszabb időszak, ismeretlen bontás.</response>
    /// <response code="401">Nincs bejelentkezve.</response>
    [HttpGet("meetings")]
    [ProducesResponseType<MeetingStatsResult>(StatusCodes.Status200OK)]
    public async Task<IResult> Meetings([FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? groupBy)
    {
        // 1) Bemenet ellenőrzése – a hibaüzenet formája ({ error }) megegyezik a meglévő végpontokéval.
        if (!TryParseDay(from, out var fromDay) || !TryParseDay(to, out var toDay))
            return Results.BadRequest(new { error = "A from és a to kötelező, ÉÉÉÉ-HH-NN formátumú dátum." });
        if (!MeetingStatsService.TryParseGroupBy(string.IsNullOrWhiteSpace(groupBy) ? "day" : groupBy, out var g))
            return Results.BadRequest(new { error = "A groupBy értéke day, week vagy month lehet." });
        if (MeetingStatsService.Validate(fromDay, toDay) is { } validationError)
            return Results.BadRequest(new { error = validationError });

        var client = RequestClient.Get(HttpContext);
        var ct = HttpContext.RequestAborted;

        // 2) Csak a saját rekordok, az időszakra szűkítve. ±1-2 nap ráhagyás az időzóna miatt;
        //    a pontos, helyi nap szerinti vágást a MeetingStatsService végzi.
        var fromUtc = fromDay.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtcExclusive = toDay.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var jobs = await db.MeetingJobs
            .Where(j => j.OwnerId == client.OwnerId && j.CreatedAtUtc >= fromUtc && j.CreatedAtUtc < toUtcExclusive)
            .ToListAsync(ct);

        // 3) A nem lezárt státuszok frissítése az OmegaAI-ból, majd mentés a gyorsítótárba.
        var unknown = await refresher.RefreshAsync(jobs, client, ct);
        if (db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(ct);

        // 4) Aggregálás. A SQLite DateTime-ot Kind nélkül adja vissza, ezért UTC-nek jelöljük.
        var records = jobs.Select(j => new MeetingStatRecord(
            j.OwnerId,
            new DateTimeOffset(DateTime.SpecifyKind(j.CreatedAtUtc, DateTimeKind.Utc)),
            j.LastStatus ?? "unknown"));
        var result = stats.Aggregate(records, client.OwnerId, fromDay, toDay, g);
        result.StatusIncomplete = unknown > 0;
        return Results.Ok(result);
    }

    private static bool TryParseDay(string? value, out DateOnly day) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
}
