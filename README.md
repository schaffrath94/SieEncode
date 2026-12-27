# SieEncode Studio

Public development repository for SieEncode Studio. **1.1.0-rc15** is the historical source baseline.
SieEncode manages RFID projects, card encoding workflows, vault access and reports.
The execution engine is maintained separately in the private [SieEncode.Runtime](https://github.com/schaffrath94/SieEncode.Runtime) repository.
Keep customer data, real projects, vaults, private keys, installation settings and hardware evidence outside this public repository.

## Source and releases

- `rc15-source-baseline` preserves the imported RC15 source.
- [Baseline records](docs/baseline/README.md) distinguish original package hashes, source provenance and software/hardware evidence.
- `main` contains repository integration changes after that snapshot.
- The existing [RFiDGear fork](https://github.com/schaffrath94/RFiDGear) remains the source for upstream contributions.
- The [profile guide](docs/GRUNDPROFILE.md) explains how to select a variant, edit card and project inputs, and restore an earlier revision under a new version.
- The [home and settings guide](docs/STARTSEITE-UND-EINSTELLUNGEN.md) explains how to resume drafts, switch workspaces and check folder and reader settings without starting a card operation.
- The [first project walkthrough](docs/ERSTES-PROJEKT.md) covers a new workstation, choosing a key source, checking a project and returning to the same station input without a reader.
- The [station and card inspection guide](docs/KODIERSTATION-UND-ANALYSE.md) separates the software-only walkthrough from authorized reader checks, coding and session completion.
- The [key library guide](docs/SCHLUESSELBIBLIOTHEK-1.0.md) covers setup, access, version selection and key-free project assignments.
- The [1.0 roadmap](docs/ROADMAP.md) separates local software checks from open release decisions. The [team administration test](docs/design/TEAMVERWALTUNG-ABNAHME-1.0.md) covers overlapping groups, device changes and delegation.

## Build and test

Windows with the .NET 8 SDK selected by `global.json`:

```powershell
./Test-CI.ps1
```

This builds the CLI, WPF app and headless HTTPS sync host, and runs the synthetic
regression suite including the local HTTPS lab. To repeat only the client and
service exchange without SieTask, run `./Test-CI.ps1 -LocalSyncOnly`.
See [local tests and installer rehearsal](docs/design/ABNAHME-LOKAL-2026-12-26.md)
for the scope, failure cases and limitations.
See the [consolidation report](docs/design/KONSOLIDIERUNG-SCHLUESSELBIBLIOTHEK-2026-12-26.md) for the isolated HTTPS, WPF and container checks and the [RFiDGear review](docs/design/RFIDGEAR-ORIGINAL-2026-12-26.md) for the separately tested upstream version.
The [official bridge comparison](docs/design/RFIDGEAR-ENTKOPPLUNG-2026-12-26.md) covers the remaining inventory gaps. The [lab report](docs/design/RFIDGEAR-UID-PRUEFUNG-2026-12-27.md) describes the per-run UID check, an independent second read after removal and the Windows process check. The [optional startup check](docs/design/RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md) matches all 303 installed files to the reviewed x64 package and can start RFiDGear 2.1.1 for a status-only handshake with explicit confirmation. Studio still uses SieEncode.Runtime for card operations.

The [local project preview](docs/STARTSEITE-UND-EINSTELLUNGEN.md#lokale-projektvorschau) counts read-only checks from saved, version-bound profiles without opening a vault or submitting a job. The [test report](docs/design/RFIDGEAR-PRUEFUMFANG-2026-12-27.md) covers per-task comparisons, lost start responses and the distinction between incomplete and empty application or file lists.
No card reader is accessed. The optional legacy `Test-All.ps1` additionally
requires the external historical builder and customer fixtures; it is not the CI entry point.

Clone both repositories as siblings. `Build-Runtime.ps1` defaults to the sibling
`SieEncode.Runtime` source and writes to `artifacts/runtime`. Run it before
running the [read-only input check](docs/design/ABNAHME-LOKAL-2026-12-26.md#installer-vorbereiten).
`Build-Release.ps1` requires explicit `-RuntimeSource`, `-PackageVersion` and
`-MsiProductVersion` values. Building an actual package also requires WiX 3.
Release packaging is deliberately manual until exact-build hardware evidence is attached.
A rebuilt binary is not automatically covered by the old RC15 hardware approval.

## Repository boundaries

Customer/base profile files, vaults, live card evidence, certificates, installers
and build caches are not source-controlled. Only synthetic test fixtures are shipped.
See [licensing status](LICENSE.md), [third-party notices](legal/THIRD-PARTY-NOTICES.md),
[open questions on redistribution](docs/design/RFIDGEAR-RECHTE-2026-12-26.md)
and the [development roadmap](docs/ROADMAP.md). CI checks the notice catalog.
Packaging also checks the staged Studio and Runtime files against that catalog.
These checks do not establish permission to distribute the application.

Older operational documents retain historical version statements. The baseline
records, current VERSION and current build scripts take precedence for repository setup.
