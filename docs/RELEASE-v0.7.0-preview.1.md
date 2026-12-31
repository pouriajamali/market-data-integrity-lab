# 0.7.0-preview.1 · Synthetic trading sessions

Use the new `validate-calendar` command to separate missing continuous minutes
from declared opening auctions, halts and a half-day close. The offline fixture
includes two independent symbols and a deliberately missing 09:03 UTC minute.
The versioned report explains extra messages and records each resumption.

[Executable quickstart, contracts and upgrade guide](CALENDAR.md)

The release carries the source for the signed tag and a framework-dependent
portable CLI. Install a compatible .NET 11 runtime for the portable bundle.
To build from source use SDK 11.0.100 and the repository's locked restore.
`SHA256SUMS.txt` identifies the release files. See
[release provenance](../PROVENANCE.md#synthetic-calendar-preview).

Local verification covers the synthetic calendar, the prior CLI contract and
the legacy canonical demo output. Historical platform bundles, benchmarks and
CSV-action pins retain their existing scope.
