# RFiDGear im Original am 26.12.2026

Der ergänzende [Vergleich der eigenen Runtime-Anpassungen](RFIDGEAR-ENTKOPPLUNG-2026-12-26.md)
weist mit dem Original-Lader, dem Bridge-Server und einem simulierten Reader
nach, welche Teile des bisherigen Verfahrens sich übernehmen lassen.

## Entscheidung für SieEncode

Die [Prüfung der Rechte und der vollständigen erreichbaren Historie](RFIDGEAR-RECHTE-2026-12-26.md) ergänzt diesen Funktionsvergleich. Vor Weitergabe sind insbesondere die übernommenen Quellteile und die genaue Herkunft des LibLogicalAccess-Wrappers zu klären.

Für das erste SieEncode-Release bleibt der bisherige Ausführungspfad erhalten. Das Original hat jetzt genügend Funktionen für eine spätere Vergleichsprüfung mit einem separat installierten Host. Die Berechtigungen der Schlüsselbibliothek, die Freigabe eines einzelnen Auftrags und die Bewertung der Kartenergebnisse verbleiben bei SieEncode. Der Teststand hat weder die Runtime-Bindung geändert noch den Reader geöffnet.

[GitHub Releases](https://github.com/c3rebro/RFiDGear/releases) und die Remote-Tags weisen als jüngste Veröffentlichung [v2.1.1](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1) aus. Ihr Commit `02ef5a22007a999e0512e774fa93c9def48bdc2c` enthält Änderungen bis [#428](https://github.com/c3rebro/RFiDGear/pull/428). [master](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) trägt seit [#471](https://github.com/c3rebro/RFiDGear/pull/471) die Versionsnummer 2.2.0.0. Zum Prüfzeitpunkt existierte kein Tag v2.2. Die größeren Nummern [#472](https://github.com/c3rebro/RFiDGear/pull/472) bis [#476](https://github.com/c3rebro/RFiDGear/pull/476) wurden vor dem Versions-PR zusammengeführt und sind ebenfalls enthalten.

Der [Vergleich](https://github.com/c3rebro/RFiDGear/compare/02ef5a22007a999e0512e774fa93c9def48bdc2c...f70eaa9439a17c8e334dd8fee47a07a032161605) umfasst 220 Commits und 48 zusammengeführte PRs von 429 bis 476. Der Vergleich der beiden vollständigen Dateibäume anhand der Git-Blob-IDs ergibt 160 hinzugekommene, 133 geänderte und 16 entfernte Pfade. Das vermeidet die Begrenzung der Dateiliste der Compare-API auf 300 Einträge. In `RFiDGear.Bridge.Contracts` und `RFiDGear.Bridge.SampleClient` änderte sich jeweils nur die Projektdatei. Implementierung, Projektformat und Readercode des Hosts sind gesondert zu prüfen.

## Was bereits mit 2.1.1 ausgeliefert wurde

| Bereich | Relevanz für SieEncode |
| --- | --- |
| [#390](https://github.com/c3rebro/RFiDGear/pull/390) bis [#395](https://github.com/c3rebro/RFiDGear/pull/395) | Bedingte übersprungene Tasks, Erkennung von SmartMX DESFire und die getrennte Aktualisierung von Erweiterungen beim Probelauf berücksichtigen. |
| [#396](https://github.com/c3rebro/RFiDGear/pull/396) bis [#404](https://github.com/c3rebro/RFiDGear/pull/404) | Die Bridge meldet den Projektstand. UID-Prüfung, an den eigenen Lauf gebundene Schlüsselanfragen, strukturierte Dateieinstellungsprüfungen und Einzelentscheidungen im Automatikmodus sind verfügbar. Die [Abnahmeliste](RFIDGEAR-BRIDGE-ABNAHMEVORSCHLAG.md) enthält die Bedingungen für die spätere Nutzung. |
| [#405](https://github.com/c3rebro/RFiDGear/pull/405) bis [#408](https://github.com/c3rebro/RFiDGear/pull/408), [#428](https://github.com/c3rebro/RFiDGear/pull/428) | Handbuch, F1-Hilfe und Anleitung zum Freigabeablauf für die spätere Bedienprüfung nutzen. |
| [#416](https://github.com/c3rebro/RFiDGear/pull/416), [#417](https://github.com/c3rebro/RFiDGear/pull/417), [#419](https://github.com/c3rebro/RFiDGear/pull/419) bis [#421](https://github.com/c3rebro/RFiDGear/pull/421), [#423](https://github.com/c3rebro/RFiDGear/pull/423) bis [#426](https://github.com/c3rebro/RFiDGear/pull/426) | Task-Variablen, Vergleichslogik, Zuordnung zur tatsächlich bearbeiteten Karte, Classic-Sektorende und laufbezogene Berichte wurden korrigiert. Serien müssen trotzdem fremde oder fehlende Ergebnisse abweisen. PDF-Arbeiten bleiben zurückgestellt. |

## Änderungen auf master seit 2.1.1

| PRs im Original | Auswirkungen und Prüfbedarf |
| --- | --- |
| [#429](https://github.com/c3rebro/RFiDGear/pull/429) bis [#441](https://github.com/c3rebro/RFiDGear/pull/441), [#443](https://github.com/c3rebro/RFiDGear/pull/443) bis [#446](https://github.com/c3rebro/RFiDGear/pull/446), [#476](https://github.com/c3rebro/RFiDGear/pull/476) | Das freie Setup liefert Erweiterungen separat als `.rfext`. Der Store-Host lädt paketierte Erweiterungen und hat einen eigenen Update- und Lizenzablauf. Entfernen wird erst beim Neustart wirksam. Für den Vergleich zuerst das freie x64-Setup ohne Zusatzmodule prüfen, danach exakt dokumentierte Pakete. Keine Store- oder Erweiterungsabhängigkeit voraussetzen. |
| [#442](https://github.com/c3rebro/RFiDGear/pull/442), [#469](https://github.com/c3rebro/RFiDGear/pull/469), [#473](https://github.com/c3rebro/RFiDGear/pull/473) bis [#475](https://github.com/c3rebro/RFiDGear/pull/475) | DPI-Wechsel, Hilfe, Menügruppen und Editoren ändern die Bedienwege. „Schlüssel eines Projekts verschieben“ ist jetzt im Schlüsselmanager. Das Verschieben in den Windows-Anmeldedatenspeicher ersetzt keine Freigabe aus der SieEncode-Bibliothek. |
| [#447](https://github.com/c3rebro/RFiDGear/pull/447) bis [#451](https://github.com/c3rebro/RFiDGear/pull/451) | Nur x64. Der Host verwendet die mitgelieferte gepatchte native LibLogicalAccess-Bibliothek für Type 2. Herkunft und Dateiprüfsummen festhalten, keine DLLs mit der bisherigen Runtime mischen. Das Setup liefert den OMNIKEY-5422-Treiber laut [#471](https://github.com/c3rebro/RFiDGear/pull/471) nicht mit. |
| [#452](https://github.com/c3rebro/RFiDGear/pull/452) bis [#456](https://github.com/c3rebro/RFiDGear/pull/456) | Erweiterungen erhalten typisierte Kartensitzungen für TWN4 und PC/SC, getrennt nach Type 2 und ISO 14443-4. Aufgaben können Platzhalter nutzen. Eine angebotene Extension-API bestätigt keinen Zugriff über die externe Bridge. Unbekannte Taskarten oder Variablen vor einer Freigabe sperren. |
| [#457](https://github.com/c3rebro/RFiDGear/pull/457) bis [#462](https://github.com/c3rebro/RFiDGear/pull/462), [#472](https://github.com/c3rebro/RFiDGear/pull/472) | PC/SC behandelt einen generischen DESFire-ATR im EV1-Modus. Änderungen betreffen auch Neuauswahl des Chips, Lesemodus, ISO-Anwendungs- und Dateikennungen sowie den Type-4-Assistenten. Der Editor toleriert eine fehlende aktuelle Anwendungsnummer. Erkennung, Auswahl, Lesen und spätere freigegebene Schreibtests für jede Karte und jeden Provider einzeln bewerten. Der EV1-Modus beweist keine Chipgeneration. |
| [#463](https://github.com/c3rebro/RFiDGear/pull/463) bis [#465](https://github.com/c3rebro/RFiDGear/pull/465) | Erweiterungsaufgaben sind Bestandteil von Projektmodell, Ausführung und Editor. Die bisherige SieEncode-Aufgabenliste muss sich vollständig abbilden lassen. Unbekannte oder nicht geladene Aufgaben dürfen keinen positiven Abschluss ergeben. |
| [#466](https://github.com/c3rebro/RFiDGear/pull/466), [#467](https://github.com/c3rebro/RFiDGear/pull/467) | Dokumentierte Readerprobleme bleiben relevant. Beim OMNIKEY 5422CL kann ein Type-4-Ablauf mit 6E00 scheitern, beim 5x21-CL der erste Type-2-Lesezugriff mit 6400. Dem Gerät und der Operation zuordnen. Kein pauschales Urteil über Transportschlüssel und keine automatische Wiederholung eines Schreibauftrags. |
| [#468](https://github.com/c3rebro/RFiDGear/pull/468), [#470](https://github.com/c3rebro/RFiDGear/pull/470) | Atomarer Austausch von settings.xml, Sperre manueller Aktionen während INIT und Freigabe des TWN4-Ports beim Providerwechsel. Für die spätere Bedienprüfung PC/SC → TWN4 → PC/SC mit Speichern, passiver Erkennung und Neustart einplanen. |

## Lokale, isolierte Prüfung des Originals

Geprüfter Quellstand `f70eaa9439a17c8e334dd8fee47a07a032161605`, Windows, .NET SDK 10.0.404. Eigenes abgetrenntes Git-Arbeitsverzeichnis, temporäre Benutzer- und Testpfade, getrennte NuGet-Ablage. Keine Installation oder Änderung der beiden SieEncode-Repositories durch den Original-Build. Die Tests verwenden kontrollierte Implementierungen für Leser, Karten und Schlüssel. Weder die HIL-Suite noch eine Kundeninstallation wurden gestartet.

| Lauf | Klassen | Bestanden | Fehler | Übersprungen |
| --- | ---: | ---: | ---: | ---: |
| Bridge, Freigaben, Schlüsselvertrag, DESFire, PC/SC, TWN4, Tasks und Ergebnisse | 54 | 1795 | 0 | 0 |
| Editionen, Pakete, native Abhängigkeiten, Manifest und Einstellungen | 14 | 159 | 0 | 0 |
| Dateiaustausch, Schlüsselmanager mit Testablage, Versionsprüfung und Kartensitzungen | 6 | 159 | 0 | 0 |
| Lizenzprüfung und Lizenzdialog mit Testdoubles, Store-Logik und Drittanbieterhinweise | 4 | 68 | 0 | 0 |
| Gesamt, Test-IDs aus den vier TRX-Dateien auf Überschneidung geprüft | 78 | 2181 | 0 | 0 |

Release-Build des Testprojekts einschließlich Host und SampleClient mit 0 Fehlern und 134 Warnungen, u. a. Nullable-, xUnit- und NETSDK1206-Hinweise. Die Version des im Original mitgeführten Pakets ist `3.7.0.3-rfidgear.2`. Im Build liegt `mifareultralightcards.dll` unter `runtimes/win10-x64/native`. Paket und DLL stimmen mit der [Prüfsummenliste des Originals](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/ThirdParty/LibLogicalAccess/packages/SHA256SUMS.txt) überein. Das prüft die gelieferten Dateien. Die tatsächliche Auflösung der nativen Abhängigkeiten in einer installierten Version und der Betrieb am jeweiligen Reader sind offen.

<details>
<summary>Reproduktion der ausgewählten Tests im isolierten Original-Checkout</summary>

Die Filter verwenden die tatsächlich ausgeführten Klassennamen aus den TRX-Dateien. Zwei Klassen sind über mehrere Quelldateien verteilt. Vorher den oben genannten Commit auschecken, ein temporäres Profil und SDK 10.0.404 verwenden. Die Build- und Testaufrufe erzeugen keine installierten Erweiterungen.

```powershell
$project = 'RFiDGear.Tests/RFiDGear.Tests.csproj'
$properties = @('-p:ImportDirectoryBuildProps=false', '-p:DeployExtensionsToRFiDGear=false', '-p:PackExtension=false')
dotnet build $project -c Release -m:1 --configfile nuget.config @properties
if ($LASTEXITCODE) { throw 'Original-Build fehlgeschlagen' }
$groups = [ordered]@{
    'original-tests' = 'ApprovalPolicyTests ApprovedRunTests AutoModeApprovalControllerTests AutoModeApprovalGateTests AutoModeControllerTests AutoModeHostTests AutoModeRunResultTests BridgeAutoModeApprovalTests BridgeAutoModeRealHostTests BridgeAutoModeTests BridgeBuildingBlocksTests BridgeContractsApiSurfaceTests BridgeContractsTests BridgeJsonRpcTests BridgeKeyContextTests BridgeKeyProviderTests BridgeMapperTests BridgeProjectAndReaderTests BridgeRunPlanTests BridgeRunRecoveryTests BridgeRunSupervisorTests BridgeRunWireTests BridgeSampleClientTests BridgeServerTests DesfireIsoNamesTests DesfireKeyChangeInputsTests DesfireKeyResolutionTests DesfireKeySettingsComposerTests DesfireKeySettingsResolverTests DesfireKeySlotCharacterizationTests DesfireNativeFramesTests ElatecCardLinkTests ElatecDesfireIsoNamesTests ExecResultCardUidTests ExpectedUidTests ExtensionTaskRegistryTests ExtensionTaskRunContextTests KeyBindingValidatorTests LogicCompareTests PcscCardLinkTests PcscCardTypeSelectorTests ProjectRevisionTests ReaderPortReleaseTests ReportCheckpointTargetTests ReportPathPerRunTests ReportStartsFromTemplateTests SecureKeyContractTypesTests SecureKeyLeaseTests SecureKeyRegistryTests SecureKeySyntaxTests TaskExecutionServiceTests Type4TagPresetTests Type4TagSessionTests VerificationDetailsTests'
    'original-packaging' = 'EditionTests ExtensionPackageArchiveLimitsTests ExtensionPackageTests ExtensionTaskMenuTests ExtensionVersionTests LibLogicalAccessPackageTests ManifestTests PackagedExtensionsTests ReleaseManifestTests ReleaseTagTests SettingsReaderWriterTests StoreExtensionNoticesTests StoreExtensionPackagesTests StorePackageTests'
    'original-gates' = 'CardAccessHostTests KeyManagerButtonTests ManifestVersionComparisonTests ManifestVersionLoadTests SettingsAtomicSaveTests Type2TagSessionTests'
    'original-rights' = 'ThirdPartyNoticesTests LicenseGateTests LicenseUiTests StoreLicenseTests'
}
foreach ($name in $groups.Keys) {
    $filter = ($groups[$name].Split(' ') | ForEach-Object { "FullyQualifiedName~.$_." }) -join '|'
    dotnet test $project --no-build --no-restore -c Release @properties --filter $filter --results-directory $env:TEMP --logger "trx;LogFileName=$name.trx"
    if ($LASTEXITCODE) { throw "Originaltest $name fehlgeschlagen" }
}
```
</details>

## Offene Punkte und Entscheidung vor einem späteren Umstieg

1. [#232](https://github.com/c3rebro/RFiDGear/issues/232) und [#233](https://github.com/c3rebro/RFiDGear/issues/233) sind offen. [#234](https://github.com/c3rebro/RFiDGear/issues/234) ist geschlossen. Die [Rückfrage des Entwicklers](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-7060185362) zu Freigabezeiten und Journalzuordnung braucht gemessene Zeiten und die Fälle 52 bis 65. Die 15 s Standardfrist lässt sich aus einem Test mit Doubles nicht verlässlich bewerten.
2. Den neuen Host über den [offiziellen Client-Vertrag](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear.Bridge.Contracts/CLIENT-GUIDE.md) gegen den [bisherigen SieEncode-Vertrag](../../src/RFiDGear.Builder.Runtime/RFiDGearHostContractV1.cs) prüfen. Die heutige Secret-Pipe und die Bridge-Anfrage mit Slot, Referenz und Kontext sind verschiedene Verträge. Vor dem Auflösen müssen Kunde, Schlüsselversion, Berechtigung und genau dieser eigene Lauf feststehen. Eine erfolgreiche Statusabfrage bindet den Prozess noch nicht an die überprüfte EXE. Die Tests bestätigen keinen produktiven Schlüsselaustausch.
3. Der Freispeicher ist bei [#427](https://github.com/c3rebro/RFiDGear/issues/427) offen. Ohne belegte Messung muss „unbekannt“ erhalten bleiben. [SieEncode](../../src/RFiDGear.Builder.Runtime/CardRecognitionService.cs) unterscheidet einen fehlenden Messwert von null Byte. [#477](https://github.com/c3rebro/RFiDGear/issues/477), [#478](https://github.com/c3rebro/RFiDGear/issues/478) und [#479](https://github.com/c3rebro/RFiDGear/issues/479) betreffen Höhe und Sprache der Erweiterungseditoren und die Benennung der Tasks.
4. Eine Entscheidung über den Austausch der Engine erfordert nach SieEncode 1.0 dieselben synthetischen Projekte, eindeutige Auftrags- und Kartenbindung, vergleichbare Fehlernachweise und unabhängige Rücklesung auf freigegebener Testhardware. Die beschriebenen Tests belegen keine vollständige Funktionsgleichheit. Es wurde kein Kommentar im Original veröffentlicht.
