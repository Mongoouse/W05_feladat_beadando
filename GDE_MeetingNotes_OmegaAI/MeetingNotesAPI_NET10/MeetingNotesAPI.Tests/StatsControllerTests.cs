using System.Net;
using System.Text;
using MeetingNotesAPI.Controllers;
using MeetingNotesAPI.Identity;
using MeetingNotesAPI.Infrastructure;
using MeetingNotesAPI.Models;
using MeetingNotesAPI.Statistics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MeetingNotesAPI.Tests;

/// <summary>
/// A GET /api/stats/meetings végpont tesztjei valódi (memóriabeli) SQLite adatbázissal
/// és egy hamis OmegaAI-val. A ClientKeyMiddleware szerepét a HttpContext.Items
/// beállítása veszi át: ugyanúgy, ahogy a middleware a bejelentkezett felhasználót adja át.
/// </summary>
public sealed class StatsControllerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly MeetingNotesAuthDbContext _db;
    private readonly FakeOmegaHandler _omega = new();

    public StatsControllerTests()
    {
        _connection.Open();
        _db = new MeetingNotesAuthDbContext(new DbContextOptionsBuilder<MeetingNotesAuthDbContext>()
            .UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private StatsController ControllerFor(string ownerId)
    {
        var gateway = new OmegaAiGateway(new HttpClient(_omega), Options.Create(new MeetingOptions()),
            NullLogger<OmegaAiGateway>.Instance);
        var refresher = new MeetingStatusRefresher(gateway, NullLogger<MeetingStatusRefresher>.Instance);
        var http = new DefaultHttpContext();
        http.Items[ClientKeyMiddleware.ContextName] = new ClientOptions { Name = ownerId, OwnerId = ownerId };
        return new StatsController(_db, new MeetingStatsService(), refresher)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private async Task SeedAsync() =>
        await W05TestData.SeedAsync(_db, TestData.UserA, TestData.UserB);

    private static MeetingStatsResult Ok(IResult result) =>
        Assert.IsType<Ok<MeetingStatsResult>>(result).Value!;

    private static int StatusCode(IResult result) =>
        Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode ?? 200;

    // ---------- T1 a végponton keresztül ----------

    [Fact]
    public async Task T1_Vegpont_IsmertAdathalmazonHelyesSzamokatAd()
    {
        await SeedAsync();
        var r = Ok(await ControllerFor(TestData.UserA).Meetings("2026-10-01", "2026-12-31", "month"));

        Assert.Equal(10, r.Totals.All);
        Assert.Equal(5, r.Totals.Completed);
        Assert.Equal(2, r.Totals.Failed);
        Assert.Equal(2, r.Totals.InProgress);
        Assert.Equal(1, r.Totals.Cancelled);
        Assert.Equal(62.5, r.SuccessRatePercent);
        Assert.Equal(new[] { 2, 5, 3 }, r.Buckets.Select(b => b.All));
        Assert.False(r.StatusIncomplete);
    }

    // ---------- T3: más felhasználó adata ----------

    [Fact]
    public async Task T3_Vegpont_MindenFelhasznaloCsakASajatRekordjaitLatja()
    {
        await SeedAsync();
        var a = Ok(await ControllerFor(TestData.UserA).Meetings("2026-10-01", "2026-12-31", "month"));
        var b = Ok(await ControllerFor(TestData.UserB).Meetings("2026-10-01", "2026-12-31", "month"));
        var idegen = Ok(await ControllerFor("harmadik-felhasznalo").Meetings("2026-10-01", "2026-12-31", "month"));

        Assert.Equal(10, a.Totals.All);
        Assert.Equal(3, b.Totals.All);
        Assert.Equal(2, b.Totals.Completed);
        Assert.Equal(1, b.Totals.Failed);
        Assert.Equal(0, idegen.Totals.All);
    }

    [Fact]
    public async Task T3_AzOmegaAITCsakASajatTulajdonosAzonositovalHivja()
    {
        _db.MeetingJobs.Add(new MeetingJob { Id = "aa01", OwnerId = TestData.UserB, CreatedAtUtc = new DateTime(2026, 11, 5, 10, 0, 0, DateTimeKind.Utc) });
        await _db.SaveChangesAsync();
        _omega.Respond = _ => Json("{\"status\":\"running\"}");

        await ControllerFor(TestData.UserB).Meetings("2026-11-01", "2026-11-30", "day");

        Assert.All(_omega.Requests, r => Assert.Equal(TestData.UserB, r.OwnerHeader));
    }

    // ---------- Státusz-gyorsítótár ----------

    [Fact]
    public async Task LezartStatuszokatNemKerdeziUjra_CsakANyitottakat()
    {
        await SeedAsync();
        await ControllerFor(TestData.UserA).Meetings("2026-10-01", "2026-12-31", "month");

        // A 10 rekordból 8 lezárt (completed/failed/canceled), 2 nyitott (running, queued).
        Assert.Equal(2, _omega.Requests.Count);
    }

    [Fact]
    public async Task IsmeretlenStatusztAzOmegaAIbolTolti_EsElmenti()
    {
        _db.MeetingJobs.Add(new MeetingJob { Id = "bb01", OwnerId = TestData.UserA, Title = "Új", CreatedAtUtc = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc) });
        await _db.SaveChangesAsync();
        _omega.Respond = req => req.RequestUri!.AbsolutePath.EndsWith("/bb01") ? Json("{\"status\":\"completed\"}") : new HttpResponseMessage(HttpStatusCode.NotFound);

        var first = Ok(await ControllerFor(TestData.UserA).Meetings("2026-11-01", "2026-11-30", "month"));
        Assert.Equal(1, first.Totals.Completed);
        Assert.False(first.StatusIncomplete);
        Assert.Equal("completed", (await _db.MeetingJobs.AsNoTracking().SingleAsync(j => j.Id == "bb01")).LastStatus);

        // Második lekérésnél a lezárt státusz már a gyorsítótárból jön, nincs új OmegaAI-hívás.
        _omega.Requests.Clear();
        await ControllerFor(TestData.UserA).Meetings("2026-11-01", "2026-11-30", "month");
        Assert.Empty(_omega.Requests);
    }

    [Fact]
    public async Task ElerhetetlenOmegaAI_Mellett_IsVanStatisztika_FigyelmeztetessEl()
    {
        _db.MeetingJobs.Add(new MeetingJob { Id = "cc01", OwnerId = TestData.UserA, CreatedAtUtc = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc) });
        await _db.SaveChangesAsync();
        _omega.Respond = _ => throw new HttpRequestException("OmegaAI nem fut");

        var result = await ControllerFor(TestData.UserA).Meetings("2026-11-01", "2026-11-30", "month");

        Assert.Equal(200, StatusCode(result));
        var r = Ok(result);
        Assert.Equal(1, r.Totals.All);
        Assert.Equal(1, r.Totals.Other);
        Assert.True(r.StatusIncomplete);
    }

    // ---------- T6: üres időszak ----------

    [Fact]
    public async Task T6_UresIdoszak_200AsValaszNullakkal()
    {
        await SeedAsync();
        var r = Ok(await ControllerFor(TestData.UserA).Meetings("2026-09-01", "2026-09-30", "week"));
        Assert.Equal(0, r.Totals.All);
        Assert.Null(r.SuccessRatePercent);
        Assert.NotEmpty(r.Buckets);
    }

    // ---------- T4: hibás kérés ----------

    [Theory]
    [InlineData(null, "2026-11-30", "day")]          // hiányzó from
    [InlineData("2026-11-01", null, "day")]          // hiányzó to
    [InlineData("2026.11.01", "2026-11-30", "day")]  // rossz formátum
    [InlineData("2026-02-30", "2026-03-01", "day")]  // nem létező nap
    [InlineData("2026-12-01", "2026-11-01", "day")]  // fordított időszak
    [InlineData("2024-01-01", "2026-01-01", "month")] // túl hosszú
    [InlineData("2026-11-01", "2026-11-30", "year")] // ismeretlen bontás
    public async Task T4_HibasKeres_400(string? from, string? to, string? groupBy)
    {
        var result = await ControllerFor(TestData.UserA).Meetings(from, to, groupBy);
        Assert.Equal(400, StatusCode(result));
        Assert.Empty(_omega.Requests);
    }

    [Fact]
    public async Task HianyzoGroupBy_NapiBontas()
    {
        var r = Ok(await ControllerFor(TestData.UserA).Meetings("2026-11-01", "2026-11-07", null));
        Assert.Equal("day", r.GroupBy);
        Assert.Equal(7, r.Buckets.Count);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>Hamis OmegaAI: rögzíti a kéréseket, és a beállított választ adja.</summary>
    private sealed class FakeOmegaHandler : HttpMessageHandler
    {
        public sealed record Seen(string Path, string? OwnerHeader);
        public List<Seen> Requests { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Requests)
                Requests.Add(new Seen(request.RequestUri!.AbsolutePath,
                    request.Headers.TryGetValues("X-Owner-Id", out var v) ? v.Single() : null));
            return Task.FromResult(Respond(request));
        }
    }
}
