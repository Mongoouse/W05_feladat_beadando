using System.Text.Json;
using MeetingNotesAPI.Identity;
using MeetingNotesAPI.Infrastructure;
using MeetingNotesAPI.Models;

namespace MeetingNotesAPI.Statistics;

/// <summary>
/// W05 – a megbeszélések feldolgozási státuszának frissítése az OmegaAI-ból.
///
/// Miért kell? A MeetingJobs tábla eredetileg csak az azonosítót, a tulajdonost,
/// a címet és az időpontot tárolta; a státusz kizárólag az OmegaAI-ban élt.
/// Ezért a W05 egy LastStatus oszlopot vezetett be gyorsítótárként:
///  - a lezárt státusz (completed / failed / canceled) már nem változik, ezt nem kérdezzük újra;
///  - a nyitott vagy ismeretlen státuszt korlátozott számban és párhuzamossággal lekérdezzük;
///  - ha az OmegaAI nem válaszol, a rekord ismeretlen marad, a statisztika ettől még elkészül.
/// </summary>
public sealed class MeetingStatusRefresher(OmegaAiGateway omega, ILogger<MeetingStatusRefresher> logger)
{
    /// <summary>Egy statisztika-kérés legfeljebb ennyi rekordot frissít (a válaszidő korlátozására).</summary>
    public const int MaxRefreshPerRequest = 50;
    /// <summary>Egyszerre legfeljebb ennyi hívás megy az OmegaAI felé.</summary>
    public const int MaxParallel = 4;
    /// <summary>Egy OmegaAI-hívás időkorlátja.</summary>
    public static readonly TimeSpan PerCallTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Lezárt (végleges) státusz-e – ilyenkor nem kérdezzük újra az OmegaAI-t.</summary>
    public static bool IsFinal(string? status) =>
        status is "completed" or "failed" or "canceled" or "cancelled";

    /// <summary>
    /// A nem lezárt rekordok státuszának frissítése. A <paramref name="jobs"/> elemei
    /// helyben módosulnak (LastStatus); a mentést a hívó végzi egyetlen SaveChanges-szel,
    /// mert a DbContext nem szálbiztos.
    /// </summary>
    /// <returns>Azoknak a rekordoknak a száma, amelyek státusza ismeretlen maradt.</returns>
    public async Task<int> RefreshAsync(IReadOnlyList<MeetingJob> jobs, ClientOptions client, CancellationToken ct)
    {
        var open = jobs.Where(j => !IsFinal(j.LastStatus))
            .OrderByDescending(j => j.CreatedAtUtc)
            .ToList();
        var toQuery = open.Take(MaxRefreshPerRequest).ToList();

        // Párhuzamos lekérdezés; az eredményt szálbiztos tömbbe gyűjtjük, a DbContext-hez nem nyúlunk.
        var results = new string?[toQuery.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, toQuery.Count),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallel, CancellationToken = ct },
            async (i, token) => results[i] = await FetchStatusAsync(toQuery[i].Id, client, token));

        for (var i = 0; i < toQuery.Count; i++)
            if (results[i] is { } status)
                toQuery[i].LastStatus = status;

        // Ismeretlen marad: ami nem lett lekérdezve (limit felett), vagy amire nem jött válasz.
        return open.Count(j => !IsKnown(j.LastStatus));
    }

    private static bool IsKnown(string? status) =>
        status is "queued" or "running" or "completed" or "failed" or "canceled" or "cancelled";

    /// <summary>Egy feladat státusza az OmegaAI GET /v1/jobs/{id} válaszából; hiba esetén null.</summary>
    private async Task<string?> FetchStatusAsync(string id, ClientOptions client, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(PerCallTimeout);
        try
        {
            using var response = await omega.SendRawAsync(HttpMethod.Get,
                $"/v1/jobs/{OmegaAiGateway.Encode(id)}", client, null, timeout.Token);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String)
            {
                var value = s.GetString()!.Trim().ToLowerInvariant();
                return IsKnown(value) ? value : null;
            }
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            // Nem dobunk tovább: az OmegaAI elérhetetlensége nem akadályozhatja a statisztikát.
            if (!ct.IsCancellationRequested)
                logger.LogWarning("W05: a(z) {JobId} státusza nem kérdezhető le ({Error}).", id, ex.GetType().Name);
            return null;
        }
    }
}
