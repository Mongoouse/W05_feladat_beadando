namespace MeetingNotesAPI.Statistics;

/// <summary>Az időszakos bontás lehetséges értékei.</summary>
public enum StatsGroupBy { Day, Week, Month }

/// <summary>Státuszonkénti darabszámok egy időszakra vagy a teljes szűrt tartományra.</summary>
public class StatusCounts
{
    /// <summary>Összes megbeszélés.</summary>
    public int All { get; set; }
    /// <summary>Sikeresen elkészült feldolgozások (completed).</summary>
    public int Completed { get; set; }
    /// <summary>Hibával zárult feldolgozások (failed).</summary>
    public int Failed { get; set; }
    /// <summary>Még sorban álló vagy futó feldolgozások (queued, running).</summary>
    public int InProgress { get; set; }
    /// <summary>Megszakított feldolgozások (cancelled / canceled).</summary>
    public int Cancelled { get; set; }
    /// <summary>Ismeretlen státusz – nem tüntetjük el csendben, külön számoljuk.</summary>
    public int Other { get; set; }
}

/// <summary>Egy időszak (nap, ISO-hét vagy hónap) összesítése.</summary>
public sealed class StatsBucket : StatusCounts
{
    /// <summary>Az időszak első napja helyi idő szerint (hétnél hétfő, hónapnál 1-je).</summary>
    public DateOnly Start { get; init; }
}

/// <summary>A GET /api/stats/meetings válaszának teljes tartalma.</summary>
public sealed class MeetingStatsResult
{
    /// <summary>A lekérdezett időszak első napja (helyi idő, beleértve).</summary>
    public DateOnly From { get; init; }
    /// <summary>A lekérdezett időszak utolsó napja (helyi idő, beleértve).</summary>
    public DateOnly To { get; init; }
    /// <summary>"day", "week" vagy "month".</summary>
    public string GroupBy { get; init; } = "";
    /// <summary>Az időszakok képzéséhez használt időzóna IANA-azonosítója.</summary>
    public string TimeZone { get; init; } = "";
    /// <summary>A teljes időszak összesítése (számkártyák).</summary>
    public StatusCounts Totals { get; init; } = new();
    /// <summary>
    /// completed / (completed + failed + cancelled) * 100, egy tizedesre kerekítve.
    /// null, ha még egyetlen lezárt feldolgozás sincs (nem 0%, mert az félrevezető lenne).
    /// </summary>
    public double? SuccessRatePercent { get; init; }
    /// <summary>Időszakonkénti bontás a diagramhoz, időrendben, üres időszakokkal együtt.</summary>
    public IReadOnlyList<StatsBucket> Buckets { get; init; } = [];
    /// <summary>
    /// true, ha legalább egy megbeszélés státuszát nem sikerült megállapítani
    /// (pl. az OmegaAI nem érhető el). Ezek az "other" számlálóba kerülnek,
    /// a felület pedig figyelmeztetést mutat.
    /// </summary>
    public bool StatusIncomplete { get; set; }
}
