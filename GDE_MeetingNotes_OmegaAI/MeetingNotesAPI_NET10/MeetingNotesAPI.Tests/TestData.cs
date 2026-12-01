using MeetingNotesAPI.Statistics;

namespace MeetingNotesAPI.Tests;

/// <summary>A W05TestData mesterséges rekordjai aggregálható formában (A = 10, B = 3 rekord).</summary>
internal static class TestData
{
    public const string UserA = "teszt-user-a";
    public const string UserB = "teszt-user-b";

    public static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    public static IReadOnlyList<MeetingStatRecord> Load() =>
        W05TestData.Items
            .Select(i => new MeetingStatRecord(i.User == 'A' ? UserA : UserB, new DateTimeOffset(i.CreatedAtUtc), i.Status))
            .ToList();
}
