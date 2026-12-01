using MeetingNotesAPI.Identity;
using Microsoft.EntityFrameworkCore;

namespace MeetingNotesAPI.Statistics;

/// <summary>
/// W05 – a bemutatáshoz és a tesztekhez használt, MESTERSÉGES tesztadat.
/// Nem valódi megbeszélés, nincs mögötte hangfájl vagy OmegaAI-feladat.
/// Az azonosítók "e05e" előtaggal kezdődnek, így egyértelműen felismerhetők és törölhetők.
///
/// Elvárt eredmény (A felhasználó, 2026-10-01 – 2026-12-31, havi bontás):
///   október: 2 (1 kész, 1 hibás) • november: 5 (3 kész, 1 hibás, 1 megszakított)
///   december: 3 (1 kész, 2 folyamatban) • összesen 10, sikerességi arány 62,5%.
/// B felhasználó ugyanerre az időszakra: 3 (2 kész, 1 hibás).
/// </summary>
public static class W05TestData
{
    /// <summary>A tesztrekordok azonosítójának közös előtagja.</summary>
    public const string IdPrefix = "e05e";

    /// <summary>Egy tesztrekord: melyik tesztfelhasználóé (A/B), mikor (UTC), milyen státusszal.</summary>
    public sealed record Item(int Nr, char User, string Title, DateTime CreatedAtUtc, string Status)
    {
        /// <summary>32 hexadecimális karakteres azonosító, ahogy az OmegaAI is adja.</summary>
        public string Id => $"{IdPrefix}{Nr:D28}";
    }

    private static DateTime Utc(int y, int mo, int d, int h, int mi) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    /// <summary>13 rekord: 10 az A, 3 a B tesztfelhasználóé.</summary>
    public static readonly IReadOnlyList<Item> Items =
    [
        new(1,  'A', "TESZT 01 – októberi tervezés",  Utc(2026, 10, 5, 8, 0),    "completed"),
        new(2,  'A', "TESZT 02 – hibás feltöltés",     Utc(2026, 10, 20, 13, 0),  "failed"),
        new(3,  'A', "TESZT 03 – heti egyeztetés",     Utc(2026, 11, 2, 9, 0),    "completed"),
        new(4,  'A', "TESZT 04 – projektindító",       Utc(2026, 11, 4, 15, 30),  "completed"),
        new(5,  'A', "TESZT 05 – vasárnap este",       Utc(2026, 11, 8, 22, 30),  "completed"), // Budapesten vasárnap 23:30
        new(6,  'A', "TESZT 06 – éjfél után (hétfő)",  Utc(2026, 11, 8, 23, 30),  "failed"),    // Budapesten hétfő 00:30
        new(7,  'A', "TESZT 07 – megszakított",        Utc(2026, 11, 18, 10, 0),  "canceled"),
        new(8,  'A', "TESZT 08 – hónapforduló",        Utc(2026, 11, 30, 23, 30), "completed"), // Budapesten már dec. 1.
        new(9,  'A', "TESZT 09 – feldolgozás alatt",   Utc(2026, 12, 3, 12, 0),   "running"),
        new(10, 'A', "TESZT 10 – sorban áll",          Utc(2026, 12, 10, 7, 0),   "queued"),
        new(11, 'B', "TESZT B1",                       Utc(2026, 11, 4, 10, 0),   "completed"),
        new(12, 'B', "TESZT B2",                       Utc(2026, 11, 20, 10, 0),  "failed"),
        new(13, 'B', "TESZT B3",                       Utc(2026, 12, 2, 10, 0),   "completed"),
    ];

    /// <summary>
    /// A tesztrekordok beírása a két megadott felhasználóhoz. Idempotens: a korábbi
    /// e05e… rekordokat előbb törli. A futó (queued/running) tesztrekordok státusza
    /// rögzített, hogy a bemutató számai ne változzanak.
    /// </summary>
    public static async Task<int> SeedAsync(MeetingNotesAuthDbContext db, string ownerA, string ownerB, CancellationToken ct = default)
    {
        await RemoveAsync(db, ct);
        db.MeetingJobs.AddRange(Items.Select(i => new MeetingJob
        {
            Id = i.Id,
            OwnerId = i.User == 'A' ? ownerA : ownerB,
            Title = i.Title,
            CreatedAtUtc = i.CreatedAtUtc,
            LastStatus = i.Status,
        }));
        return await db.SaveChangesAsync(ct);
    }

    /// <summary>Az összes e05e… tesztrekord törlése.</summary>
    public static Task<int> RemoveAsync(MeetingNotesAuthDbContext db, CancellationToken ct = default) =>
        db.MeetingJobs.Where(j => j.Id.StartsWith(IdPrefix)).ExecuteDeleteAsync(ct);
}
