# Synthetic session calendar

The calendar preview reconciles synthetic minute messages against an explicitly
declared schedule. It reports scheduled auction and halt minutes, genuinely
missing continuous minutes, and messages that do not fill a slot. The schedule
is supplied locally by the caller. An observation identifies a minute and carries
no prices, volume, or auction outcome.

## Quickstart

From the source tree, use the pinned .NET SDK 11.0.100:

~~~sh
dotnet restore src/Integrity/Integrity.csproj --locked-mode
dotnet build src/Integrity/Integrity.csproj -c Release --no-restore
dotnet run --project src/Integrity -c Release --no-build --no-restore -- validate-calendar examples/calendar/calendar.json examples/calendar/messages.json calendar-report.json
~~~

From the extracted portable release bundle, use a compatible installed .NET 11
runtime:

~~~sh
dotnet Integrity.dll validate-calendar examples/calendar/calendar.json examples/calendar/messages.json calendar-report.json
~~~

Use a fresh report filename in an existing directory. The fixture exits 2 and
reports 9 expected continuous minutes, 8 observed, 1 missing and 5 extra messages.
ALPHA's missing minute is 09:03 UTC. Its two auction minutes and two halt
minutes are scheduled, and the first post-halt minute at 09:07 is observed.
BETA's half-day closes at 12:00 UTC. Its 11:59 observation fills the final slot and
its 12:00 message is outside the declared session.

## Input and boundary rules

- Both UTF-8 JSON inputs use `formatVersion: 1` and `synthetic: true`. The
  calendar contains `sessions`; the message file contains `messages`. The two
  files above show every field. Fields and identifiers are case-sensitive.
- Each session is identified by the pair `symbol` and `session`. Session
  `kind` is `regular` or `half_day`. Both use explicit `openUtc` and `closeUtc`.
  A half-day ends at its declared close. Sessions of one symbol cannot
  overlap. Different symbols admit independent schedules.
- Use exact timestamps `yyyy-MM-ddTHH:mm:ssZ`, with second 00 for calendar
  boundaries. UTC intervals include the start and exclude the end.
  Consecutive `continuous`, `auction` and `halt` phases must cover the
  session without gaps or overlaps. An expected observation marks the start
  of each continuous minute. A phase end belongs to the next phase or is
  outside if it equals session close.
- Only the first on-grid message in a continuous minute fills a slot.
  Subsequent messages for that slot are `duplicate`. Other decisions include
  `unknown_session`, `outside_session`, `off_grid` for fractional-minute
  placement at nonzero seconds, `auction_window`, and `halt_window`.
  Decisions follow that precedence. Message arrival order does not affect
  coverage. The first-seen decision follows input order.
- After an auction or halt, the result records the first expected continuous
  minute and the first observed minute in that continuous phase, if any.
  A late return leaves each preceding expected minute missing when its slot
  has no observation in the input batch.

## Output and exit status

The versioned JSON report contains SHA-256 of both input files, UTC boundaries,
separate planned and expected minute counts, the missing timestamps, and each
message's original 1-based index and reason. Reports are grouped by symbol and
session and ordered by symbol and open time. Undeclared sessions have their
own decisions and contribute to the overall extra count.

| Exit | Result |
| --- | --- |
| 0 | Complete, with all expected minutes filled exactly once and no extras. |
| 2 | Complete, with missing expected minutes, extra messages, or both. |
| 1 | Usage, invalid input, a collision at the report path, or I/O failure. |

The command stages the report beside the destination and publishes it with
a same-directory move to a new path. Replay using the same input bytes and a
fresh destination after process interruption. Replay produces identical report
bytes and cannot overwrite an existing result. An abrupt stop before the move
may leave a temporary file. This command reads the complete batch, with caps
of 4 MiB per input, 128 sessions, 64 phases per session, 100,000 declared minutes
in total, and 25,000 messages. The input files should be stable during a run.

## Upgrade from 0.6.2-preview.1

Adopt `validate-calendar` only for the synthetic minute-message contract.
`validate-csv` still performs row checks on its original OHLC schema.
`validate-sequence` still checks explicit sequence numbers and
`start-resumable` / `resume` still handle the separate checkpointed sequence
workflow. The existing examples and independent CSV action keep their
contracts. No conversion or action pin update is needed.

Coverage is relative to the supplied synthetic schedule. The tool does not
infer venue schedules, interpret local time zones or daylight saving, validate
OHLC values on calendar messages, certify source authenticity, or connect to
markets or accounts. The calendar path has whole-batch replay semantics.
