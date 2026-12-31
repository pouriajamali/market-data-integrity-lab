# Market Data Integrity Lab

Maintained by [Pouria Jamali](https://github.com/pouriajamali) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

Market Data Integrity Lab helps developers inspect synthetic trading-session
coverage and validate local OHLC CSV with explicit numeric scales. The offline
C# CLI explains each missing minute or quarantined row and includes separate
sequence-gap and process-recovery examples.

**Current CLI preview [0.7.0-preview.1](https://github.com/pouriajamali/market-data-integrity-lab/releases/tag/cli-v0.7.0-preview.1)** ·
[Release notes](docs/RELEASE-v0.7.0-preview.1.md) ·
[Source and developer commands](docs/DEVELOPMENT.md)

## Try the synthetic calendar

Download the [portable .NET 11 bundle](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.7.0-preview.1/market-data-integrity-lab-v0.7.0-preview.1-portable.zip)
and verify it using the [release checksums and provenance](PROVENANCE.md#synthetic-calendar-preview).
With a compatible .NET 11 runtime installed, extract the whole ZIP and run:

~~~sh
dotnet Integrity.dll validate-calendar examples/calendar/calendar.json examples/calendar/messages.json calendar-report.json
~~~

The example reports **9 expected continuous minutes, 8 observed, 1 missing,
and 5 extra messages** with exit 2. ALPHA is missing 09:03 UTC. Its planned
auction and halt do not count as missing. BETA's noon close ends its half-day,
so a message at 12:00 UTC is outside the session.

**ALPHA's UTC calendar and the first slot after the halt**

~~~mermaid
flowchart LR
    A["09:00–09:02 · Auction"] --> B["09:02–09:05 · Continuous · 09:03 missing"]
    B --> C["09:05–09:07 · Halt"]
    C --> D["09:07–09:10 · Continuous · 09:07 observed"]
~~~

[Input files, report fields, exit codes and upgrade guide](docs/CALENDAR.md)
include a quickstart from source using SDK 11.0.100. The calendar is synthetic
and explicitly supplied. Its result describes coverage of that schedule.
The tool runs locally and has no market, account, or order connection.

## Try the CSV preview

[Watch the original 0.6.0 60-second demo](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/v0.6.0-preview.1/market-data-integrity-lab-60s.webm), or use the current portable bundle above.
The CSV demo generates six rows: two accepted and four quarantined. Then use
`validate-csv` with your own local file and explicit price/volume scales.
[CSV format and command](#check-your-own-csv) |

For a repeatable check on your own runner, use the
[CSV CI action](docs/CSV-CI.md). It verifies its pinned signed v0.6.0-preview.1
before running your local file with explicit scales. Quarantined rows fail the step by default;
row reports stay in your workspace.

**Expected result:** the six-row CSV demo reports two accepted and four
quarantined rows, with reasons you can inspect. Quarantined input is an expected
demo outcome, not evidence that the real file is safe or complete. To report a
parser problem, provide a small invented fixture using the format in
[Contributing](CONTRIBUTING.md); do not upload a real trading file.

## Decisions, observable behavior, proof

| Engineering decision | What you can observe | Exact proof |
| --- | --- | --- |
| Explicit CSV scale, no rounding or guessed continuation | Bad value rows are quarantined; quote/encoding ambiguity stops the file without a completed summary | [HandwrittenOracleKeepsSignedPricesAndReasonsWithExactStrings](tests/Integrity.Tests/CsvTests.cs), [QuoteOrControlFramingFailureStopsWholeFileWithoutBlindResync](tests/Integrity.Tests/CsvTests.cs) |
| Quarantine inconsistent OHLC and preserve physical provenance | The demo's A1 example accepts 32 and quarantines 2; decisions retain line/offset/raw hash/reason | [FreshSyntheticGeneratorAndCliReturnDegradedRatherThanSuccess](tests/Integrity.Tests/BehaviorTests.cs#L222), [DemoMatchesKnownCanonicalOutputsAndRefusesExistingRootWithoutMutation](tests/Integrity.Tests/DemoTests.cs#L11) |
| Use explicit sequence baselines and a bounded comparison window | The A2 example accepts 4/quarantines 10; gaps/conflicts block that stream; stale-outside-window is not a proven duplicate | [HandwrittenTransitionOracleChecksWindowConsumptionAndPersistentConflict](tests/Integrity.Tests/SequenceTests.cs), [GapDoesNotHealAndOtherDeclaredStreamsAndEpochsContinue](tests/Integrity.Tests/SequenceTests.cs) |
| Resume only a compatible committed state; verify sink prefixes before trimming | Real owned-child interruptions resume to the exact uninterrupted A2 files; foreign/no-eligible state is refused | [FiniteRealKillMatrixResumesToExactA2Bytes](tests/Integrity.Tests/RecoveryTests.cs), [ChangedIdentityOrFutureVersionCannotAuthorizeFallback](tests/Integrity.Tests/RecoveryTests.cs) |
| Preserve rejected state/tails before mutation, within a finite evidence budget | Evidence-copy failure/exhaustion refuses recovery without truncating active data | [PartialEvidenceFailureCannotTruncateAndRequiresManualArchive](tests/Integrity.Tests/RecoveryTests.cs), [EvidenceByteBudgetRefusesNewCopiesBeforeCanonicalMutation](tests/Integrity.Tests/RecoveryTests.cs) |

**Measured tradeoff:** in the historical one-host A4 study, A3 was slower and
allocated more managed bytes than A2. The 100k operation median was 2.720s versus
1.625s (3 samples per mode). The modes use different writer/flush/checkpoint paths;
the study did **not** isolate their causal shares. Allocation is not peak memory.
These measurements describe [d9ece502/v0.4](docs/CASE-STUDY.md), **limited to that historical revision**. [Raw samples](docs/evidence/measurements/results.json) and
[local red/green development evidence](docs/evidence/development/index.json)
remain inspectable. No speed or production-performance claim follows.

## Historical platform bundles for 0.6.2-preview.1

Choose your x64 platform. Follow the [provenance guide](PROVENANCE.md) to verify
[the checksum signature](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/SHA256SUMS.txt.sig) with the trusted fingerprint
and [public key](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/SIGNING-PUBLIC-KEY.pub), then check the selected archive against
[SHA256SUMS.txt](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/SHA256SUMS.txt),
then extract **the whole directory**. Keep the app beside its bundled runtime.

- [Windows x64 ZIP](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/market-data-integrity-lab-v0.6.2-preview.1-win-x64.zip)
- [Linux glibc x64 tar.gz](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/market-data-integrity-lab-v0.6.2-preview.1-linux-x64.tar.gz)

The [historical source archive](https://github.com/pouriajamali/market-data-integrity-lab/releases/download/cli-v0.6.2-preview.1/market-data-integrity-lab-v0.6.2-preview.1.zip) is also available.

Windows PowerShell, from the extracted directory:

~~~powershell
.\Integrity.exe --version
.\Integrity.exe csv-demo "csv demo"
~~~

Linux shell, from the extracted directory:

~~~sh
./Integrity --version
./Integrity csv-demo "csv demo"
~~~

The app requires no installed .NET SDK/runtime or Python. These are self-contained
directory bundles, not installers. Native OS dependencies still apply. The Linux
target is glibc x64, tested on Ubuntu 24.04; Alpine/musl, ARM and macOS are not
included. Windows is x64; actual tested OS versions are recorded in build/CI
receipts. Application binaries are not OS code-signed; SSH release provenance
is separate. See
[.NET native prerequisites](https://github.com/dotnet/core/blob/main/release-notes/11.0/dotnet-dependencies.md).

Each package includes `BUILD-MANIFEST.json` (version, exact source commit, RID,
SDK, bundled runtime and payload hashes), licenses and a short offline quickstart.
Matching-OS verification extracts the archives and directly runs the apphosts
from paths/cwd containing spaces, with empty PATH and nonexistent DOTNET_ROOT.
The hosts may have SDKs installed; this does not claim an SDK-free machine.
Linux retained165 unit tests plus60 apphost checks; local Windows passed the
same165 units and60 apphost checks. See the [release notes](docs/RELEASE-v0.6.2-preview.1.md)
and [portable evidence](docs/evidence/technology-refresh-20261117.json).
The historical A4 performance study was not rerun.

## Check your own CSV

Required decoded header: `timestamp,open,high,low,close,volume`. UTF8, comma
separated, one physical row per record; timestamp is UTC `yyyy-MM-ddTHH:mm:ssZ`.
Both decimal scales must be chosen explicitly. For price scale2 / volume scale0:

~~~powershell
.\Integrity.exe validate-csv "my bars.csv" "csv result" 2 0
~~~
~~~sh
./Integrity validate-csv "my bars.csv" "csv result" 2 0
~~~

The CSV demo is generated, not a downloaded market file. Expected:6 rows,
2 accepted/4 quarantined. User files are labelled USER_SUPPLIED_UNVERIFIED.
Prices may be zero/negative; negative volume, extra precision, overflow and bad
OHLC are rejected. Normalized scaled integers are exact strings in JSON.

Inspect accepted.jsonl, quarantine.jsonl and summary.json. Exit0 means local row
checks passed,2 means completed with quarantines,1 means fatal/incomplete.
Ordering, deduplication and completeness are NOT_CHECKED; this is not a certificate
of data authenticity or backtest readiness. Empty/header-only input, bad headers
and ambiguous CSV framing fail; no completed prefix summary is published.

[Exact CSV profile, limits and reason codes](docs/CSV.md) defines the supported
subset, source-consistency bounds and no-rounding rules. No delimiter/timezone/unit
guessing, live feed, trading or CSV checkpoint/resume is provided.

## Clearer CSV argument errors

Only the exact command `validate-csv` gets the new argument diagnostics.
Wrong argument count is checked first, then price scale, then volume scale.
A usage refusal returns1, writes no stdout, and writes two fixed stderr lines:
the reason below, followed by the single-command syntax.

- `usage:CSV_ARGUMENT_COUNT; expected 4 arguments after validate-csv`
- `usage:CSV_PRICE_SCALE_INVALID; price-decimals must be an unsigned integer in 0..8`
- `usage:CSV_VOLUME_SCALE_INVALID; volume-decimals must be an unsigned integer in 0..8`

For an invalid price scale, choose an explicit supported scale; the command does
not infer units or round input. Leading-zero integer scales such as `02 00`
remain accepted. No target input is opened and no target output is created or
changed on these argument refusals. This does not claim zero process/runtime I/O.
Paths, supplied argument values and CSV rows are never echoed by these messages.

The parser, `ohlc-csv-v1`, report bytes, and file-fatal versus row-quarantine
rules remain unchanged. Other command usage stays the same.
[Release notes](docs/RELEASE-v0.6.1-preview.1.md) |
[Exact diagnostics and examples](docs/CSV.md#command-argument-refusal)

## Separate synthetic demo

Run `demo "demo output"` with your apphost for the existing A1/A2/A3 examples.


Expected highlights:

~~~text
A1: 34 records; 32 accepted; 2 quarantined (expected bad OHLC).
A2: 14 records; 4 accepted; 10 quarantined; 2 unattributed (UNKNOWN).
A3: completed-run resume verified; generation=7; all 3 canonical files equal A2.
This is NOT a crash demonstration. Owned-child interruption proof is in RecoveryTests.
~~~

The demo also prints actual reason counts. Inspect `a1-result/`,
`sequence-result/`, `recovery-result/` and `demo-summary.json`.
`accepted.jsonl` and `quarantine.jsonl` explain each physical decision.

**Demo exit 0 means its expected outcomes matched; it does not mean all records
were valid.** Existing validation commands keep exit 0 clean, exit 2 completed with
quarantine, exit 1 usage/fatal. A demo requires a new directory. Bad arguments or
an existing destination are refused before writes; failures retain partial files.
Do not infer whole-demo completion without its final `demo-summary.json`.

The ready demo restarts an already completed run. It kills no process and has
no fault hook. Real process-interruption proof is the separate
[finite regression matrix](tests/Integrity.Tests/RecoveryTests.cs), including
partial decisions/checkpoints, fallback and repeated interruptions.

## Limits and deeper evidence

- CSV uses the restricted [ohlc-csv-v1 profile](docs/CSV.md). Calendar coverage
  uses a separate synthetic JSON contract and explicit UTC times. Sequence and
  checkpoint recovery use their existing synthetic JSONL manifests.
- Retained framing/state is bounded by R/K/W. Output/disk usage still grows.
  Unknown/partial/prefix assessments do not certify feed completeness.
- Recovery needs enabled .NET locking, cooperating writers and supported local
  filesystem behavior. Unix locks are advisory and may be disabled by runtime
  settings. This is process-crash recovery, not power-loss safety, hostile-FS
  protection or distributed exactly-once delivery.
- B2 adds offline CSV checks. Current binaries have not been performance-measured. Historical
  tags, archives and raw measurement bytes remain unchanged.

[CSV contract](docs/CSV.md) | [Synthetic input contract](docs/CONTRACT.md) | [Sequence contract](docs/SEQUENCE.md) |
[Recovery contract](docs/RECOVERY.md) | [Case study](docs/CASE-STUDY.md) |
[Claim-to-evidence map](docs/EVIDENCE.md) | [Measurement definitions](docs/MEASUREMENTS.md) |
[Design](docs/DESIGN.md) |

## Verify release provenance

See the [public key, expected fingerprint and POSIX/PowerShell verification guide](https://github.com/pouriajamali/market-data-integrity-lab/blob/main/PROVENANCE.md)
before trusting release downloads. SSH checksum provenance is separate from OS
binary signing and does not change the MIT license or prevent copying. Historical release archives, tags and signatures remain available on their own release pages.

## Attribution

Independent synthetic portfolio sample created with AI assistance for Pouria
Jamali. No private implementation, fixtures, market/account data or product rules
are included. This does not establish employer results or an independently
assessed individual code share. [MIT license](LICENSE) covers original sample
material; bundled .NET runtime and third-party notices retain their own terms.
See [NOTICE](NOTICE.md). CV/profile/shared projects are outside this repository.

[CI resource policy](docs/CI-POLICY.md): the workflow definition separates documentation checks from native validation. GitHub Actions is disabled. Previously published tags and assets remain immutable; the new preview is delivered directly without Actions.


## SDK11 shared inputs and direct delivery

The shared SDK module c37e2f48 and normal catalog8995a4d2 remain unchanged.
Existing producer facts establish byte identity; the actual local Windows host
was separately qualified under current03 caps before product execution.
Native runtime originals came from the sole shared producer and were verified
by the qualified SDK. Current certificate/CRL identities and advisory snapshot
were reused only within their exact scope and freshness windows.
No second common-source writer, new SDK installation or Actions execution was used.
Both native delivery gates passed; the signed preview is published directly.
The [CI resource policy](docs/CI-POLICY.md) retains the configured workflows and
records the owner's no-Actions boundary separately from local test results.
