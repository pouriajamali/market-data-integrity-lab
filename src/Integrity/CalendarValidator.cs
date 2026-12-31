using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketDataIntegrity;

internal static class CalendarValidator
{
    private const int MaxInputBytes = 4 * 1024 * 1024;
    private const int MaxCalendarMinutes = 100_000;
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private static readonly JsonSerializerOptions InputJson = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static CalendarReport Run(string calendarPath, string messagesPath, string reportPath)
    {
        reportPath = Path.GetFullPath(reportPath);
        if (Path.Exists(reportPath))
            throw new IOException("Report already exists.");

        var calendarBytes = ReadBounded(calendarPath);
        var messageBytes = ReadBounded(messagesPath);
        var sessions = ReadSessions(Read<CalendarSpec>(calendarBytes));
        var messages = Read<MessageFile>(messageBytes);
        if (messages.FormatVersion != 1 || !messages.Synthetic || messages.Messages is not { Length: <= 25_000 })
            throw new InvalidDataException("Unsupported message file.");

        var outsideCalendar = new List<MessageDecision>();
        for (var index = 0; index < messages.Messages.Length; index++)
        {
            var message = messages.Messages[index];
            if (message is null || !Contract.IsIdentifier(message.Symbol) || !Contract.IsIdentifier(message.Session))
                throw new InvalidDataException("Invalid message identity.");
            var time = ParseTime(message.TimestampUtc, minute: false);
            if (sessions.TryGetValue((message.Symbol, message.Session), out var session))
                session.Record(index + 1, time);
            else
                outsideCalendar.Add(new(index + 1, message.Symbol, message.Session, Format(time), "unknown_session"));
        }

        var sessionReports = sessions.Values.OrderBy(value => value.Symbol, StringComparer.Ordinal)
            .ThenBy(value => value.Open).ThenBy(value => value.Id, StringComparer.Ordinal)
            .Select(value => value.Summarize()).ToArray();
        var totals = new Counts(
            sessionReports.Sum(value => value.Totals.Expected),
            sessionReports.Sum(value => value.Totals.Observed),
            sessionReports.Sum(value => value.Totals.Missing),
            sessionReports.Sum(value => value.Totals.Auction),
            sessionReports.Sum(value => value.Totals.Halt),
            sessionReports.Sum(value => value.Totals.Extra) + outsideCalendar.Count);
        var report = new CalendarReport(1, "synthetic_calendar_only",
            Convert.ToHexStringLower(SHA256.HashData(calendarBytes)),
            Convert.ToHexStringLower(SHA256.HashData(messageBytes)),
            totals, sessionReports, outsideCalendar.ToArray());
        Publish(reportPath, report);
        return report;
    }

    private static Dictionary<(string Symbol, string Session), Session> ReadSessions(CalendarSpec calendar)
    {
        if (calendar.FormatVersion != 1 || !calendar.Synthetic ||
            calendar.Sessions is not { Length: >= 1 and <= 128 })
            throw new InvalidDataException("Unsupported calendar.");
        var sessions = new Dictionary<(string, string), Session>();
        var totalMinutes = 0;
        foreach (var spec in calendar.Sessions)
        {
            if (spec is null || !Contract.IsIdentifier(spec.Symbol) || !Contract.IsIdentifier(spec.Session) ||
                spec.Kind is not ("regular" or "half_day") || spec.Phases is not { Length: >= 1 and <= 64 })
                throw new InvalidDataException("Invalid session.");
            var open = ParseTime(spec.OpenUtc);
            var close = ParseTime(spec.CloseUtc);
            var minutes = (close - open).TotalMinutes;
            if (minutes is < 1 or > 1440 || (totalMinutes += (int)minutes) > MaxCalendarMinutes)
                throw new InvalidDataException("Calendar minute limit.");
            var phases = new List<Phase>();
            var cursor = open;
            foreach (var phase in spec.Phases)
            {
                if (phase is null || phase.Kind is not ("continuous" or "auction" or "halt"))
                    throw new InvalidDataException("Invalid phase.");
                var start = ParseTime(phase.StartUtc);
                var end = ParseTime(phase.EndUtc);
                if (start != cursor || end <= start || end > close)
                    throw new InvalidDataException("Phases must partition the session.");
                phases.Add(new(phase.Kind, start, end));
                cursor = end;
            }
            if (cursor != close || !phases.Any(phase => phase.Kind == "continuous") ||
                !sessions.TryAdd((spec.Symbol, spec.Session),
                    new(spec.Symbol, spec.Session, spec.Kind, open, close, phases.ToArray())))
                throw new InvalidDataException("Incomplete or duplicate session.");
        }
        foreach (var symbol in sessions.Values.GroupBy(value => value.Symbol, StringComparer.Ordinal))
        {
            DateTimeOffset? previousClose = null;
            foreach (var session in symbol.OrderBy(value => value.Open))
            {
                if (session.Open < previousClose)
                    throw new InvalidDataException("Sessions overlap for a symbol.");
                previousClose = session.Close;
            }
        }
        return sessions;
    }

    private static byte[] ReadBounded(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxInputBytes)
            throw new InvalidDataException("Input is too large.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Input grew while reading.");
        return bytes;
    }

    private static T Read<T>(byte[] bytes) where T : class =>
        JsonSerializer.Deserialize<T>(bytes, InputJson) ?? throw new InvalidDataException("Missing input.");

    private static DateTimeOffset ParseTime(string? time, bool minute = true)
    {
        if (!DateTimeOffset.TryParseExact(time, TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) ||
            (minute && parsed.Second != 0))
            throw new InvalidDataException("Invalid UTC timestamp.");
        return parsed;
    }

    private static string Format(DateTimeOffset time) => time.ToString(TimestampFormat, CultureInfo.InvariantCulture);

    private static void Publish(string path, CalendarReport report)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, $".calendar-{Guid.NewGuid():N}.tmp");
        var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                JsonSerializer.Serialize(output, report, Contract.Json);
                output.WriteByte(10);
                output.Flush(flushToDisk: true);
            }
            File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    private sealed class Session(string symbol, string id, string kind, DateTimeOffset open,
        DateTimeOffset close, Phase[] phases)
    {
        private readonly HashSet<DateTimeOffset> seen = [];
        private readonly List<MessageDecision> decisions = [];
        internal string Symbol => symbol;
        internal string Id => id;
        internal DateTimeOffset Open => open;
        internal DateTimeOffset Close => close;

        internal void Record(int index, DateTimeOffset time)
        {
            var reason = Classify(time);
            decisions.Add(new(index, symbol, id, Format(time), reason));
        }

        private string Classify(DateTimeOffset time)
        {
            if (time < open || time >= close)
                return "outside_session";
            if (time.Second != 0)
                return "off_grid";
            var phase = phases.First(value => time < value.End);
            return phase.Kind switch
            {
                "auction" => "auction_window",
                "halt" => "halt_window",
                _ => seen.Add(time) ? "observed" : "duplicate"
            };
        }

        internal SessionReport Summarize()
        {
            var windows = phases.Select(phase =>
                new PhaseReport(phase.Kind, Format(phase.Start), Format(phase.End), phase.Minutes)).ToArray();
            var missing = new List<string>();
            var resumptions = new List<Resumption>();
            for (var index = 0; index < phases.Length; index++)
            {
                var phase = phases[index];
                if (phase.Kind != "continuous")
                    continue;
                DateTimeOffset? first = null;
                for (var time = phase.Start; time < phase.End; time = time.AddMinutes(1))
                {
                    if (seen.Contains(time))
                        first ??= time;
                    else
                        missing.Add(Format(time));
                }
                if (index > 0 && phases[index - 1].Kind is "auction" or "halt")
                    resumptions.Add(new(phases[index - 1].Kind, Format(phase.Start),
                        first.HasValue ? Format(first.Value) : null));
            }
            var totals = new Counts(seen.Count + missing.Count, seen.Count, missing.Count,
                phases.Where(phase => phase.Kind == "auction").Sum(phase => phase.Minutes),
                phases.Where(phase => phase.Kind == "halt").Sum(phase => phase.Minutes),
                decisions.Count - seen.Count);
            return new(symbol, id, kind, Format(open), Format(close), totals, windows,
                missing.ToArray(), resumptions.ToArray(), decisions.ToArray());
        }
    }

    private sealed record CalendarSpec(int FormatVersion, bool Synthetic, SessionSpec?[]? Sessions);
    private sealed record SessionSpec(string Symbol, string Session, string Kind, string OpenUtc,
        string CloseUtc, PhaseSpec?[]? Phases);
    private sealed record PhaseSpec(string Kind, string StartUtc, string EndUtc);
    private sealed record MessageFile(int FormatVersion, bool Synthetic, Message?[]? Messages);
    private sealed record Message(string Symbol, string Session, string TimestampUtc);
    private sealed record Phase(string Kind, DateTimeOffset Start, DateTimeOffset End)
    {
        internal int Minutes => (int)(End - Start).TotalMinutes;
    }

    internal sealed record Counts(int Expected, int Observed, int Missing, int Auction, int Halt, int Extra);
    internal sealed record CalendarReport(int FormatVersion, string Assessment, string CalendarSha256,
        string MessagesSha256, Counts Totals, SessionReport[] Sessions, MessageDecision[] UnknownSessions);
    internal sealed record SessionReport(string Symbol, string Session, string Kind, string OpenUtc, string CloseUtc,
        Counts Totals, PhaseReport[] Phases, string[] MissingUtc, Resumption[] Resumptions, MessageDecision[] Decisions);
    internal sealed record PhaseReport(string Kind, string StartUtc, string EndUtc, int Minutes);
    internal sealed record Resumption(string After, string ExpectedUtc, string? FirstObservedUtc);
    internal sealed record MessageDecision(int Index, string Symbol, string Session, string TimestampUtc, string Reason);
}
