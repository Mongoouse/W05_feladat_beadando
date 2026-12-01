namespace MeetingNotesAPI.Statistics;

/// <summary>
/// Egy megbeszélés statisztikához szükséges minimális adatai.
/// A valódi API-ban a MeetingJobs táblából képezzük (Select), így az aggregáló
/// nem függ az EF Core entitás pontos szerkezetétől.
/// </summary>
/// <param name="OwnerId">A tulajdonos felhasználó belső azonosítója.</param>
/// <param name="CreatedAtUtc">A megbeszélés időpontja (feltöltés vagy StartedAt), UTC-ben.</param>
/// <param name="Status">Az OmegaAI feldolgozási státusza (queued, running, completed, failed, cancelled).</param>
public sealed record MeetingStatRecord(string OwnerId, DateTimeOffset CreatedAtUtc, string Status);
