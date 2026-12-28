# SieEncode Studio

Public development repository for SieEncode Studio. **1.1.0-rc15** is the historical source baseline.
SieEncode manages RFID projects, card encoding workflows, vault access and reports.
This development branch targets the separately installed [original RFiDGear](https://github.com/c3rebro/RFiDGear). Studio no longer starts or packages SieEncode.Runtime. **No colleague rollout yet.** The [transition report](docs/design/RFIDGEAR-UMSTELLUNG-2026-12-27.md) records which operations are available, tested in isolation or blocked.
Keep customer data, real projects, vaults, private keys, installation settings and hardware evidence outside this public repository.

## Source and releases

- `rc15-source-baseline` preserves the imported RC15 source.
- [Baseline records](docs/baseline/README.md) distinguish original package hashes, source provenance and software/hardware evidence.
- `main` contains repository integration changes after that snapshot.
- The existing [RFiDGear fork](https://github.com/schaffrath94/RFiDGear) remains the source for upstream contributions.
- The [profile guide](docs/GRUNDPROFILE.md) explains how to select a variant, edit card and project inputs, and restore an earlier revision under a new version.
- The [home and settings guide](docs/STARTSEITE-UND-EINSTELLUNGEN.md) explains how to resume drafts, switch workspaces and check folder and reader settings without starting a card operation.
- The [first project walkthrough](docs/ERSTES-PROJEKT.md) covers a new workstation, choosing a key source, checking a project and returning to the same station input without a reader.
- The [station guide](docs/KODIERSTATION-UND-ANALYSE.md) covers local data validation, the scope of a planned check and the separately confirmed reader query.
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
[Original installation verification](docs/design/RFIDGEAR-230-2026-12-28.md) checks all 149 program files from the published RFiDGear 2.3.0 x64 setup and excludes additional extensions. The verified startup only checks idle status. The [runtime contract](RUNTIME.md) distinguishes Studio's active reader path from synthetic card tests.

The [local project preview](docs/STARTSEITE-UND-EINSTELLUNGEN.md#lokale-projektvorschau) counts read-only checks from saved, version-bound profiles without opening a vault or submitting a job. The [test report](docs/design/RFIDGEAR-PRUEFUMFANG-2026-12-27.md) covers per-task comparisons, lost start responses and the distinction between incomplete and empty application or file lists.
The default checks use synthetic data without a reader. [Additional automated checks](docs/AUTOMATISCHE-PRUEFUNGEN.md) cover Studio and the original source in isolation. The historical `Test-All.ps1` requires external fixtures and is outside this workflow.

Studio builds independently. Do not supply `-RuntimeSource` or copy the historical engine into the installer. To check inputs without generating an installer, use the following lab versions from the Studio repository.

```powershell
./Build-Release.ps1 -PackageVersion 1.0.0-probe.1 -MsiProductVersion 1.3.1 -CheckInputsOnly
```

The [non-installable MSI probe](docs/design/RFIDGEAR-UMSTELLUNG-2026-12-27.md#installer) additionally requires WiX 3. It cannot establish upgrade, hardware or distribution readiness. The RC15 acceptance applies only to its recorded binaries and environment.

## Repository boundaries

Customer/base profile files, vaults, live card evidence, certificates, installers
and build caches are not source-controlled. Only synthetic test fixtures are shipped.
See [licensing status](LICENSE.md), [third-party notices](legal/THIRD-PARTY-NOTICES.md),
[open questions on redistribution](docs/design/RFIDGEAR-RECHTE-2026-12-26.md)
and the [development roadmap](docs/ROADMAP.md). CI checks the notice catalog.
Packaging checks the Studio payload and rejects bundled RFiDGear files.
These checks do not establish permission to distribute the application.

Older operational documents retain historical version statements. The baseline
records, current VERSION and current build scripts take precedence for repository setup.
