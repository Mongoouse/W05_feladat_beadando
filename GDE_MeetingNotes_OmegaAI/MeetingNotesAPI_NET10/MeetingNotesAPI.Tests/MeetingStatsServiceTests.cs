using MeetingNotesAPI.Statistics;

namespace MeetingNotesAPI.Tests;

public class MeetingStatsServiceTests
{
    private readonly MeetingStatsService _sut = new();
    private readonly IReadOnlyList<MeetingStatRecord> _data = TestData.Load();

    private MeetingStatsResult Run(string owner, string from, string to, StatsGroupBy g) =>
        _sut.Aggregate(_data, owner, DateOnly.Parse(from), DateOnly.Parse(to), g, TestData.Budapest);

    // ---------- T1: ismert 10 rekordos adathalmaz ----------

    [Fact]
    public void T1_IsmertAdathalmaz_OsszesitettSzamokHelyesek()
    {
        var r = Run(TestData.UserA, "2026-10-01", "2026-12-31", StatsGroupBy.Month);

        Assert.Equal(10, r.Totals.All);
        Assert.Equal(5, r.Totals.Completed);
        Assert.Equal(2, r.Totals.Failed);
        Assert.Equal(2, r.Totals.InProgress);
        Assert.Equal(1, r.Totals.Cancelled);
        Assert.Equal(0, r.Totals.Other);
        Assert.Equal(62.5, r.SuccessRatePercent); // 5 / (5 + 2 + 1)
    }

    [Fact]
    public void T1_IsmertAdathalmaz_HaviBontasHelyes()
    {
        var r = Run(TestData.UserA, "2026-10-01", "2026-12-31", StatsGroupBy.Month);

        Assert.Equal(new[] { "2026-10-01", "2026-11-01", "2026-12-01" },
            r.Buckets.Select(b => b.Start.ToString("yyyy-MM-dd")));
        Assert.Equal(new[] { 2, 5, 3 }, r.Buckets.Select(b => b.All));
        Assert.Equal(new[] { 1, 3, 1 }, r.Buckets.Select(b => b.Completed));
        Assert.Equal(new[] { 1, 1, 0 }, r.Buckets.Select(b => b.Failed));
        Assert.Equal(new[] { 0, 0, 2 }, r.Buckets.Select(b => b.InProgress));
        Assert.Equal(new[] { 0, 1, 0 }, r.Buckets.Select(b => b.Cancelled));
    }

    [Fact]
    public void HetiBontas_HetfovelKezdodik_EsAzEjfelUtaniRekordKovetkezoHetre_Kerul()
    {
        // #5: 2026-11-08 22:30 UTC = vasárnap 23:30 Budapesten -> a nov. 2-i hét
        // #6: 2026-11-08 23:30 UTC = hétfő 00:30 Budapesten   -> a nov. 9-i hét
        var r = Run(TestData.UserA, "2026-11-02", "2026-11-15", StatsGroupBy.Week);

        Assert.Equal(new[] { "2026-11-02", "2026-11-09" },
            r.Buckets.Select(b => b.Start.ToString("yyyy-MM-dd")));
        Assert.Equal(new[] { 3, 1 }, r.Buckets.Select(b => b.All));
        Assert.Equal(new[] { 0, 1 }, r.Buckets.Select(b => b.Failed));
    }

    // ---------- T7: hónap- és időzóna-határ ----------

    [Fact]
    public void T7_HonapfordulonUtcSzerintNovember_BudapestenMarDecember()
    {
        // #8: 2026-11-30 23:30 UTC = 2026-12-01 00:30 Budapesten
        var nov = Run(TestData.UserA, "2026-11-01", "2026-11-30", StatsGroupBy.Month);
        var dec = Run(TestData.UserA, "2026-12-01", "2026-12-31", StatsGroupBy.Month);

        Assert.Equal(5, nov.Totals.All);  // #8 NINCS benne
        Assert.Equal(3, dec.Totals.All);  // #8 benne van
        Assert.Equal(1, dec.Totals.Completed);
    }

    // ---------- T3: más felhasználó adata ----------

    [Fact]
    public void T3_MasikFelhasznaloCsakASajatRekordjaitLatja()
    {
        var b = Run(TestData.UserB, "2026-10-01", "2026-12-31", StatsGroupBy.Month);

        Assert.Equal(3, b.Totals.All);
        Assert.Equal(2, b.Totals.Completed);
        Assert.Equal(1, b.Totals.Failed);
    }

    [Fact]
    public void IsmeretlenFelhasznalo_NemLatSemmit()
    {
        var r = Run("ismeretlen", "2026-10-01", "2026-12-31", StatsGroupBy.Month);
        Assert.Equal(0, r.Totals.All);
    }

    // ---------- T6: üres időszak ----------

    [Fact]
    public void T6_UresIdoszak_NullakkalKitoltottIdoszakok_EsNincsSikeressegiArany()
    {
        var r = Run(TestData.UserA, "2026-09-01", "2026-09-07", StatsGroupBy.Day);

        Assert.Equal(0, r.Totals.All);
        Assert.Null(r.SuccessRatePercent);
        Assert.Equal(7, r.Buckets.Count);
        Assert.All(r.Buckets, b => Assert.Equal(0, b.All));
    }

    [Fact]
    public void NapiBontas_HatarnapokIsBeleszamitanak()
    {
        // from és to is zárt: a nov. 2-i és a nov. 4-i rekord is benne van
        var r = Run(TestData.UserA, "2026-11-02", "2026-11-04", StatsGroupBy.Day);
        Assert.Equal(new[] { 1, 0, 1 }, r.Buckets.Select(b => b.All));
    }

    [Fact]
    public void IsmeretlenStatusz_AzOtherSzamlaloba_Kerul_NemVesziEl()
    {
        var recs = new[] { new MeetingStatRecord("u", DateTimeOffset.Parse("2026-11-05T10:00:00Z"), "valami") };
        var r = _sut.Aggregate(recs, "u", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), StatsGroupBy.Month, TestData.Budapest);
        Assert.Equal(1, r.Totals.All);
        Assert.Equal(1, r.Totals.Other);
    }

    // ---------- T4: hibás kérés ----------

    [Fact]
    public void T4_ForditottDatumok_HibauzenetetAd()
    {
        Assert.NotNull(MeetingStatsService.Validate(new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 1)));
        Assert.Throws<ArgumentException>(() =>
            Run(TestData.UserA, "2026-12-01", "2026-11-01", StatsGroupBy.Day));
    }

    [Fact]
    public void T4_TulHosszuIdoszak_HibauzenetetAd()
    {
        Assert.NotNull(MeetingStatsService.Validate(new DateOnly(2024, 12, 31), new DateOnly(2026, 1, 1))); // 367 nap
        Assert.Null(MeetingStatsService.Validate(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
    }

    [Theory]
    [InlineData("day", true)]
    [InlineData("WEEK", true)]
    [InlineData(" month ", true)]
    [InlineData("year", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void T4_GroupByErtelmezese(string? value, bool ok) =>
        Assert.Equal(ok, MeetingStatsService.TryParseGroupBy(value, out _));
}
