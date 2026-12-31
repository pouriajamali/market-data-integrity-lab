using System.Text.Json.Nodes;
using MarketDataIntegrity;
using Xunit;

namespace Integrity.Tests;

public sealed class CalendarTests : IDisposable
{
    private readonly string fixture = Path.Combine(RecoveryFixture.RepoRoot, "examples", "calendar");
    private readonly string work = Directory.CreateTempSubdirectory("integrity calendar ").FullName;

    [Fact]
    public void SyntheticFixtureDistinguishesPlannedWindowsFromTheMissingMinute()
    {
        var report = Replay();
        Assert.Equal(new CalendarValidator.Counts(9, 8, 1, 2, 2, 5), report.Totals);
        Assert.Empty(report.UnknownSessions);
        var alpha = report.Sessions[0];
        Assert.Equal(("ALPHA", "regular-01", "regular"), (alpha.Symbol, alpha.Session, alpha.Kind));
        Assert.Equal(["2026-01-05T09:03:00Z"], alpha.MissingUtc);
        Assert.Equal(new CalendarValidator.Counts(6, 5, 1, 2, 2, 4), alpha.Totals);
        Assert.Equal(
            ["outside_session", "auction_window", "observed", "observed", "halt_window",
                "observed", "observed", "duplicate", "observed"],
            alpha.Decisions.Select(decision => decision.Reason));
        Assert.Equal(new CalendarValidator.Resumption("auction", At("09:02"), At("09:02")), alpha.Resumptions[0]);
        Assert.Equal(new CalendarValidator.Resumption("halt", At("09:07"), At("09:07")), alpha.Resumptions[1]);

        var beta = report.Sessions[1];
        Assert.Equal(("BETA", "half-01", "half_day"), (beta.Symbol, beta.Session, beta.Kind));
        Assert.Equal(At("12:00"), beta.CloseUtc);
        Assert.Equal(new CalendarValidator.Counts(3, 3, 0, 0, 0, 1), beta.Totals);
        Assert.Equal(["observed", "observed", "observed", "outside_session"],
            beta.Decisions.Select(decision => decision.Reason));
        Assert.Empty(beta.MissingUtc);
    }

    [Fact]
    public void BoundariesAndDelayedRecoveryAreExplicitWithoutHealingOlderGaps()
    {
        var file = WriteMessages(
            ("ALPHA", "regular-01", At("09:01")),
            ("ALPHA", "regular-01", At("09:02")),
            ("ALPHA", "regular-01", At("09:04")),
            ("ALPHA", "regular-01", At("09:06")),
            ("ALPHA", "regular-01", At("09:07", "30")),
            ("ALPHA", "regular-01", At("09:08")),
            ("ALPHA", "regular-01", At("09:09")),
            ("ALPHA", "regular-01", At("09:10")),
            ("BETA", "regular-01", At("09:04")));
        var report = Replay(messagesPath: file);
        var alpha = report.Sessions[0];
        Assert.Equal(["auction_window", "observed", "observed", "halt_window", "off_grid",
            "observed", "observed", "outside_session"], alpha.Decisions.Select(decision => decision.Reason));
        Assert.Equal([At("09:03"), At("09:07")], alpha.MissingUtc);
        Assert.Equal(new CalendarValidator.Resumption("halt", At("09:07"), At("09:08")), alpha.Resumptions[1]);
        Assert.Equal("unknown_session", Assert.Single(report.UnknownSessions).Reason);
        Assert.Equal([At("11:57"), At("11:58"), At("11:59")], report.Sessions[1].MissingUtc);
    }

    [Fact]
    public void MultipleSessionsForOneSymbolHaveIndependentCoverage()
    {
        var path = Path.Combine(work, "calendar.json");
        File.WriteAllText(path, File.ReadAllText(Path.Combine(fixture, "calendar.json")).Replace("\"BETA\"", "\"ALPHA\""));
        var file = WriteMessages(("ALPHA", "regular-01", At("09:02")), ("ALPHA", "half-01", At("11:57")),
            ("ALPHA", "regular-01", At("11:57")), ("ALPHA", "half-01", At("09:02")));
        var report = Replay(calendarPath: path, messagesPath: file);
        Assert.Equal(["regular-01", "half-01"], report.Sessions.Select(session => session.Session));
        Assert.All(report.Sessions, session =>
            Assert.Equal(["observed", "outside_session"], session.Decisions.Select(decision => decision.Reason)));
        Assert.Null(report.Sessions[0].Resumptions[1].FirstObservedUtc);
    }

    [Fact]
    public void CleanContinuousSlotsNeedNoMessagesDuringPlannedInterruptions()
    {
        var file = WriteMessages(
            ("ALPHA", "regular-01", At("09:09")), ("ALPHA", "regular-01", At("09:07")),
            ("ALPHA", "regular-01", At("09:08")), ("ALPHA", "regular-01", At("09:02")),
            ("ALPHA", "regular-01", At("09:03")), ("ALPHA", "regular-01", At("09:04")),
            ("BETA", "half-01", At("11:57")), ("BETA", "half-01", At("11:58")), ("BETA", "half-01", At("11:59")));
        Assert.Equal(new CalendarValidator.Counts(9, 9, 0, 2, 2, 0), Replay(messagesPath: file).Totals);
    }

    [Theory]
    [InlineData("overlap")]
    [InlineData("gap")]
    [InlineData("offset")]
    [InlineData("off-minute")]
    [InlineData("overlapping-session")]
    [InlineData("real-data")]
    public void InvalidCalendarDoesNotPublishAReport(string mutation)
    {
        var calendar = JsonNode.Parse(File.ReadAllText(Path.Combine(fixture, "calendar.json")))!;
        var sessions = calendar["sessions"]!;
        var alpha = sessions[0]!;
        var continuous = alpha["phases"]![1]!;
        switch (mutation)
        {
            case "overlap": continuous["startUtc"] = At("09:01"); break;
            case "gap": continuous["startUtc"] = At("09:03"); break;
            case "offset": alpha["openUtc"] = "2026-01-05T09:00:00+00:00"; break;
            case "off-minute": alpha["openUtc"] = At("09:00", "01"); break;
            case "overlapping-session":
                var other = alpha.DeepClone();
                other["session"] = "other";
                sessions[1] = other;
                break;
            case "real-data": calendar["synthetic"] = false; break;
        }
        var path = Path.Combine(work, "calendar.json");
        File.WriteAllText(path, calendar.ToJsonString());
        Assert.Throws<InvalidDataException>(() => Replay(calendarPath: path));
        Assert.False(File.Exists(Path.Combine(work, "report.json")));
        Assert.Empty(Directory.GetFiles(work, ".calendar-*.tmp"));
    }

    [Fact]
    public void FreshReplayRecoversExactReportBytesAndRefusesExistingDestination()
    {
        Replay();
        var original = File.ReadAllBytes(Path.Combine(work, "report.json"));
        Replay(output: "replay.json");
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(work, "replay.json")));
        Assert.Throws<IOException>(() => Replay());
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(work, "report.json")));
        Assert.Empty(Directory.GetFiles(work, ".calendar-*.tmp"));
    }

    private CalendarValidator.CalendarReport Replay(string? calendarPath = null, string? messagesPath = null,
        string output = "report.json") => CalendarValidator.Run(calendarPath ?? Path.Combine(fixture, "calendar.json"),
        messagesPath ?? Path.Combine(fixture, "messages.json"), Path.Combine(work, output));

    private string WriteMessages(params (string Symbol, string Session, string Time)[] entries)
    {
        var path = Path.Combine(work, "messages.json");
        var messages = entries.Select(value => new
            { symbol = value.Symbol, session = value.Session, timestampUtc = value.Time });
        File.WriteAllBytes(path, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new { formatVersion = 1, synthetic = true, messages }));
        return path;
    }

    private static string At(string minute, string second = "00") => $"2026-01-05T{minute}:{second}Z";

    public void Dispose() => Directory.Delete(work, recursive: true);
}
