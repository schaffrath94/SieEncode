# RFiDGear separat betreiben · UID und zweite Prüfung

Stand 27.12.2026 (MEZ) · [Studio 7ae16f8](https://github.com/schaffrath94/SieEncode/commit/7ae16f82208d19f73f153145cb7df52292057818)

Die [Folgeprüfung an der installierten Version 2.1.1](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md)
belegt einen sichtbaren Programmstart und die Statusabfrage ohne Reader.
Die folgenden Kartenprüfungen bleiben auf das Labor beschränkt.

**Entscheidung für den Kollegentest.** Kartenaktionen verwenden weiter
SieEncode.Runtime. Die folgenden Abläufe wurden mit synthetischen
Schlüsseln, Testbibliothek und simuliertem Reader an der Original-Bridge
geprüft. Der Testclient ist im Testprogramm enthalten. Weder Studio noch
die Diagnose `inspect-official-bridge` aktivieren diese Kartenabläufe.

## Was die Kartenprüfung jetzt verhindert

Das [Prüfprojekt](../../src/RFiDGear.Builder.RfPrj/OfficialBridgeProject.cs)
beginnt mit `CheckUID`. Der Client übergibt die erwartete UID erst mit
dem Einzelauftrag oder der einmaligen Freigabe. Die Projektdatei
enthält nur den Variablennamen `$EXPECTEDUID`. Jede nachfolgende
Aufgabe verlangt unmittelbar `NoError` von Aufgabe 1.

Der Test mit einer bekannten Anwendung und einer Datei umfasst vier Aufgaben.

| Index | Aufgabe | Bedingung |
| --- | --- | --- |
| 1 | `CheckUID` | Keine. Die Prüfung erhält keinen Schlüssel. |
| 10 | `ReadAppSettings` | Aufgabe 1 erfolgreich |
| 20 | `CheckAppKeyCount` | Aufgabe 1 erfolgreich |
| 30 | `CheckFileSettings` | Aufgabe 1 erfolgreich |

Die [Prüfung der Antworten](../../src/RFiDGear.Builder.Runtime/OfficialBridgeReadback.cs) verlangt die erfolgreiche
UID-Aufgabe an erster Stelle, die vollständigen Aufgabenbefunde einschließlich
der sieben Dateivergleiche und die richtige Laufzuordnung. Eine passende
Ergebnis-UID oder ein allgemeiner Erfolg allein genügt nicht. Die UID hilft
beim Erkennen eines Kartenwechsels. Sie belegt keine Echtheit der Karte.

| Situation | Verhalten im Test |
| --- | --- |
| UID fehlt oder weicht ab, beim Einzelauftrag und bei der automatischen Freigabe | `CardNotExpected`. Die drei Folgeaufgaben melden `ExecuteConditionNotMet`. Keine Schlüsselanfrage. |
| Karte wechselt vor Ausführung des Einzelauftrags | Die DESFire-Verzeichnisabfrage erfolgt einmal. Die UID-Prüfung blockiert die Folgeaufgaben. |
| Karte wechselt nach automatischer Freigabe vor Ausführung | Der Originalhost beendet den Lauf nach dem öffentlichen Kartenlesen, noch vor der DESFire-Verzeichnisabfrage. |
| UID-Aufgabe fehlt im Ergebnis, ist widersprüchlich oder übersprungen | Studio bestätigt die Prüfung auch bei ansonsten positivem Gesamtstatus nicht. |

**Grenze des Einzelauftrags.** Das Original kann bereits
[vor der ersten Aufgabe das DESFire-Verzeichnis lesen](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Services/TaskExecution/TaskExecutionService.cs#L686-L710).
Der [Reader-Anbieter](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/ReaderProviders/LibLogicalAccessProvider.cs#L972-L1040)
kann dabei eine eigene Anmeldung versuchen. Null Schlüsselanfragen an
Studio belegen daher keinen vollständig unterbliebenen Kartenkontakt.

## Abnehmen und erneut auflegen

Der [zweite Leselauf](../../src/RFiDGear.Builder.Runtime/OfficialBridgeRecheck.cs) prüft dasselbe unverändert
freigegebene Prüfprojekt. Beide Aufträge lesen ausschließlich.
Die Abnahme von Schreibvorgängen bleibt offen.

1. Studio wertet den ersten Lauf vollständig aus. Nur ein übereinstimmender
   Befund berechtigt zu genau einem Versuch für die zweite Prüfung.
2. Die Karte wird abgenommen. Die [Automatik des Originals](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Services/AutoMode/AutoModeController.cs#L90-L107)
   muss den leeren Reader selbst beobachten. Aus- und Einschalten allein
   gibt dieselbe liegen gebliebene Karte nicht erneut frei.
3. Der Client schließt die erste Verbindung. Auf einer neuen Verbindung
   zur selben Instanz fordert er `scanReader` an. Nur `ready`, `hasCard=false`
   und eine leere Liste erkannter Karten belegen hier die Entfernung.
   Ein fehlender Reader, eine belegte Schnittstelle oder ein Lesefehler
   brechen den Versuch ab.
4. Eine neue Scanantwort muss genau eine passende Karte liefern. Das
   erneut geladene Projekt muss in derselben Instanz dieselbe
   [Projektrevision](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/ExtensionHost/ProjectRevision.cs#L13-L37)
   und lokal dieselbe SHA-256-Prüfsumme haben. Die Revision kennzeichnet
   die Eingaben. Sie ist keine Laufnummer.
5. Studio verlangt eine neue lokale Auftrags-ID, neue Präsenz-ID,
   neue Lauf-ID sowie einen lückenlosen Ergebniszähler. Die Gruppenrechte
   werden vor der zweiten Freigabe und bei jedem Schlüsselabruf erneut
   geprüft. Eine frühere Freigabe ist nicht übertragbar.

| Ablauf im [Testhost](../../tests/OfficialBridge.Interop/SieEncodeOriginalApprovalTests.cs) | Ausgeführte Aufträge | Befund |
| --- | ---: | --- |
| `recheck-match` | 2 | Neuer übereinstimmender Befund |
| `recheck-different` | 2 | Geänderte Dateigröße erkannt |
| `recheck-held` | 1 | Liegen gebliebene Karte gesperrt |
| `recheck-other` | 1 | Andere UID nach dem Wiederauflegen gesperrt |
| `recheck-revoked` | 1 | Signierter lokaler Gruppenentzug vor der zweiten Freigabe wirksam |

Der Test steuert den Takt des Fenstermodells und synchronisiert den
simulierten Reader über ein lokales Windows-Ereignis. Maßgeblich für den
Client sind die Scanantworten und die Ereignisse der Bridge. Das tatsächliche
Zeitverhalten eines Readers beim schnellen Wiederauflegen bleibt offen.

## Welcher Prozess antwortet

Vor dem ersten Protokollaufruf vergleicht der [aktive Testclient](../../src/RFiDGear.Builder.Runtime/OfficialBridgeInspector.cs)
den Server der Named Pipe mit der erwarteten EXE, Prozess-ID, Startzeit und
Windows-Sitzung. Die Verbindung ist auf denselben Windows-Benutzer begrenzt.
Auch nach einer neuen Verbindung werden alle Kriterien geprüft. Der
[Test mit einem gestarteten Hilfsprozess](../../tests/RFiDGear.Builder.Tests/OfficialBridgePeerTests.cs) prüft separat
falsche Prozess-ID, Startzeit und EXE. Der Testserver erhält in diesen
drei Fällen kein Anfragebyte. Der richtige Prozess erhält `hello` und
`getStatus`. Die früheren Laborargumente ohne Prozessbindung werden abgewiesen.

Der Testhost des Originals startet den Studio-Testclient und übergibt die
Prozessangaben außerhalb der Bridge. Bei der separaten Gegenprobe startet
das Studio-Testprogramm einen synthetischen Antwortprozess. Ein Start der
installierten Originalanwendung durch Studio, die Signaturkette und die
Identität sämtlicher geladener Module sind damit nicht geprüft. Die öffentliche
Statusdiagnose eines vorhandenen Hosts prüft weiterhin den ausgewählten
Programmpfad und die gemeinsame Windows-Sitzung. Sie gibt keine Schlüssel frei.

## Prüfprotokoll

Die [bisherigen 42 Fälle](RFIDGEAR-KARTENFREIGABE-2026-12-27.md) wurden
für die neue UID-Prüfung und die Prozessbindung angepasst. Hinzu kommen
vier Negativfälle zur UID und die fünf oben beschriebenen Zweitprüfungen.
Die drei Ergebnisdateien enthalten dieselben 51 Testnamen ohne Auslassungen.

| Originalbasis | Gemeinsame Softwaretests | SHA-256 der lokalen `RFiDGear.dll` |
| --- | ---: | --- |
| [v2.1.1](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) | 51/51 | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| [master · f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) | 51/51 | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |
| Lokaler Entwurf mit #481 bis #484 | 51/51 | `57BE11C638F208204675D8F9C2418A2CABB2270C9E1F379CC9875413E88D36B2` |

Die gemeinsame `RFiDGear.Builder.Tests.dll` hat die SHA-256-Prüfsumme
`BDB2FE9A69BF30A406A2AB2CC94B7571B512DA1C5BD81C34E36E654B41C089E7`.
Der separat kombinierte Entwurf hat denselben Git-Baum
`555ca71ea3603bffe1acc326c77095fd424ba8f3` wie beim
[vorigen Vergleich](RFIDGEAR-KARTENFREIGABE-2026-12-27.md).
Für die 51 **zusätzlichen Originaltests** gilt der dort dokumentierte
Lauf mit unverändertem Entwurf. Sie wurden dafür nicht wiederholt. Die Tabelle zählt ausschließlich die aktuell durchgeführten
gemeinsamen Tests. Der Entwurf ist keine veröffentlichte Ausgabe.

### Reproduktion der gemeinsamen Tests

Unter Windows mit PowerShell ab 7.4 und den SDKs 8 und 10 eine separate
saubere Arbeitskopie des Originals auf einer der beiden geprüften
Revisionen verwenden. Bei getrennten SDK-Installationen `-OriginalDotnet`
auf die `dotnet.exe` des SDK 10 setzen.

```powershell
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '..\RFiDGear-Lab' -Verbose
```

Das [Skript](../../tools/Test-OfficialBridgeInterop.ps1) prüft 11 benannte
Einzelaufträge, 14 benannte Freigabeabläufe, zwei Kontrollen am Eingang der
Originalausführung und 24 weitere Fälle. Es verweigert ungeprüfte
Quellstände. `interop.trx` bleibt wegen möglicher lokaler Pfade privat.
Die Tabellenwerte sind Prüfsummen von Testbuilds. Sie identifizieren
keinen Installer.

### Isolierter Build

Beim ersten Durchlauf auf `f70eaa9` meldete MSBuild `MSB3191`.
Das [optionale Verpacken der Erweiterung](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear.Extensions/PackExtension.targets#L68-L88)
setzt das Projektverzeichnis vor den bereits absoluten temporären
Ausgabepfad. Das Laborskript übergibt deshalb `-p:PackExtension=false`.
Beim [Kontrolllauf mit dem geänderten Skript](https://github.com/schaffrath94/SieEncode/commit/7c45784d5592a76c128b4be6ebba6fb7bb97e176)
auf `f70eaa9` wurde `CardCheckAssistant` kompiliert. Das vorhandene
Erweiterungspaket blieb nach Prüfsumme und Änderungszeit unverändert.
`MSB3191` trat nicht mehr auf. Die 51 Tests, die SHA-256-Prüfsumme der
Hostbibliothek und die des Studio-Testclients blieben gleich. Die Tabelle
zählt beide Läufe auf diesem Stand zusammen als 51 Fälle.

Die Builds aus den beiden Originalrevisionen melden weiterhin
`NETSDK1206` für plattformspezifische Laufzeitkennungen von
`LibLogicalAccessNetCE.Native` und weitere Warnungen im Original.
Die drei eingebundenen Studio-Testdateien erzeugten keine Warnungen.
Das Labor lädt keinen physischen Reader. Ob die nativen Dateien in der
späteren Installation funktionieren, muss dort geprüft werden.

### Studio-Regression

`./Test-CI.ps1` bestand unter Windows mit 101 von 101 Tests, davon 13
zur Original-Bridge. Die fünf Studio-Builds meldeten jeweils null
Warnungen und Fehler. Geprüft wurden auch die Verteilungshinweise
mit einer Positivprobe und acht Negativfällen sowie 25 ungültige
Paketkonfigurationen. Die lokale Schlüsselbibliothek durchlief alle
13 Phasen mit einem Windows-Profil. Der HTTPS-Test lief ausschließlich
auf dem lokalen Rechner ohne SieTask, Reader oder Karte.
Es wurde kein Installationspaket erzeugt.

### Noch offen

- Die [Inventur sichtbarer Anwendungen und die Dateiliste einer Anwendung](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8104752619)
  sind weiterhin nötig, wenn der Kartenaufbau unbekannt ist. Wir haben um
  [Einplanung möglichst vor 2.3.0](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8106406891)
  gebeten. Die fünf Wiederholungsfälle verwenden einen vorher bekannten Aufbau.
- Ein Host erhält freigegebene Schlüssel in nutzbarer Form. Die Tests
  arbeiten ausschließlich mit kurzlebigem Testmaterial. Ein Gruppenentzug
  setzt die lokale Übernahme der neuen Richtlinie voraus. Bereits erhaltene
  Schlüssel oder ältere Offline-Kopien kann der Client nicht zurückholen.
- Die [Herkunfts- und Lizenznachweise](RFIDGEAR-RECHTE-2026-12-26.md),
  die Prüfung der tatsächlich veröffentlichten Installation, die
  getrennten Windows-Profile und die Freigabe mit Reader und geeigneter
  Testkarte bleiben eigenständige Schritte vor einer Umstellung.
