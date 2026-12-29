# SieEncode lokal ohne SieTask testen

Erster Lauf vom 26.12.2026 · [geprüfter Programmstand 9051fbf](https://github.com/schaffrath94/SieEncode/commit/9051fbfff82ab4f0b6a366619cd53850f452bf10) · Entwicklungsbranch `codex/offline-vault-groups`

Der [Abbruchtest vom 29.12.2026](#abbruch-beim-entzug-eines-zugangs) gehört unter Windows zum selben Aufruf.

## Kurztest auf einem Windows-Rechner

PowerShell 7 im Studio-Repository öffnen. Getestet mit .NET SDK 8.0.428.
Für den ersten Build müssen die in `NuGet.Config` vorgesehenen Pakete
verfügbar sein. Es werden weder eine installierte Studio-Version noch ein
SieTask-Konto, eine VM, ein Reader oder eigene Zertifikate benötigt.

```powershell
./Test-CI.ps1 -LocalSyncOnly
```

Der Befehl baut Testclient und SyncServer, prüft die gemeinsame Core-DLL
und startet den echten Dienst als eigenen Prozess. Er lauscht nur auf
`127.0.0.1` an einem temporären Port. Kestrel und die Testclients verwenden
wechselseitige TLS-Authentifizierung und synthetisches Schlüsselmaterial.
Die Clients haben getrennte Testordner. Alle Schritte laufen automatisch,
der Dienst wird wieder beendet. In Studio muss keine Zentralverbindung
eingetragen werden.

Bei Erfolg enden die zwölf Windows-Prüfblöcke mit
`PASS local HTTPS lab, loopback only, SieTask=false, hardware=false` und der
SHA-256-Prüfsumme der Server-DLL. Bei einem Fehler den ersten fehlgeschlagenen
Schritt und die Quellversion festhalten. Keine Testordner, Zugangsdaten,
privaten Schlüssel oder unbearbeiteten Protokolle an ein Issue anhängen.

| Was geprüft wurde | Beobachtung im lokalen Lauf |
| --- | --- |
| Start und Speicherung | Fehlender Zentralstand und zweiter Schreiber abgelehnt. Erster Stand nur durch ausdrückliche Initialisierung. |
| Berechtigungen | Zwei getrennte Kundenbestände, fest zugeordnete Geräte und bestätigtes Serverzertifikat. Ein bereits verwendeter Auftrag wird abgewiesen. |
| Gleichzeitige Zugriffe | Parallele Abrufe möglich. Von zwei konkurrierenden Änderungen auf derselben Revision gelingt genau eine. |
| Ersatzarbeitsplatz | Wiederherstellung mit bestätigtem Stand möglich. Veralteter Stand und erneutes Einrichten über einen vorhandenen Bestand abgelehnt. |
| Rechtewechsel | Protokollierung dem richtigen Absender zugeordnet. Wiederholung ohne doppelten Eintrag. Neue Richtlinie übernommen, entzogenes Gerät auf bestehender Verbindung abgewiesen. |
| Ausfall | Bei gestopptem Dienst bleibt der zuvor autorisierte lokale Katalog verfügbar. |
| Ablehnung | Falscher Server-Fingerabdruck und gesperrtes Gerät führen auch beim Neuverbinden zu keinem automatischen Ausweichen auf alte Daten. |
| Neustart | Originalbestand erneut geöffnet, frühere Anfragen weiter gesperrt und Testgerät wieder verbunden. |
| Sicherung | Wiederherstellung aus dem gesicherten Stand in ein neues Ziel mit Prüfung von Revision, Protokoll, Wiederholungsschutz und Clientdaten. |
| Erneutes Öffnen | Der wiederhergestellte Stand besteht dieselben Kontrollen nach einem weiteren Start. |

**Grenzen.** Das ist ein automatischer Protokolltest mit Testidentitäten
in einem Windows-Profil. Der [separate Profiltest](SCHLUESSELBIBLIOTHEK-PROFILTEST.md)
verwendet den Windows-Benutzerschutz. Auch sein lokaler Modus nutzt nur
ein Konto. Offen bleiben getrennte echte Windows-Profile, ein erzwungener
Abbruch des HTTPS-Dienstes unter Netzlast, die Bedienung durch Kollegen und die
[SieTask-Anbindung](SIETASK-SCHNITTSTELLE-1.0.md) einschließlich
Entra, Netzwerkpfad, Fargate und EFS. Der lokale Test stellt keinen
dauerhaft laufenden Server für die Oberfläche bereit.

## Abbruch beim Entzug eines Zugangs

Ergänzung vom 29.12.2026 für [b1ce868](https://github.com/schaffrath94/SieEncode/commit/b1ce868ca1cec8f33d8ce464348b20911d567ef3).
Der [Test](../../tests/RFiDGear.Builder.Tests/KeyLibraryInterruptedCommitTests.cs)
verwendet ein eigenes Verzeichnis und einen eigenen Schreibprozess. Er
übergibt ihm nur das öffentliche Testzertifikat und den signierten Wechsel
mit verschlüsselter Bibliothek. Der Prozess verwendet die reguläre
Dienstsperre und den regulären Speicherpfad für den Richtlinienwechsel.
Der Test startet nach jedem erzwungenen Prozessende den unveränderten
HTTPS-Dienst auf dem aktiven Stand.

| Zeitpunkt | Beobachtung |
| --- | --- |
| Vor dem Austausch | Windows blockiert das Ersetzen der aktiven Datei. Der Prozess wird vor dem Aufräumen beendet. Die neue, gültige Arbeitsdatei liegt neben der unveränderten aktiven Datei. Beide bisherigen Mitglieder bleiben zugelassen. Ein schon verwendeter Abruf bleibt gesperrt. |
| Nach dem Austausch, vor der Rückmeldung | Die aktive Datei entspricht bytegenau dem zuvor geprüften neuen Stand. Der entfernte Zugang wird abgelehnt. Das verbleibende Mitglied lädt die Bibliothek, öffnet beide autorisierten Testeinträge offline und bestätigt die erwartete Revision. Es entsteht keine weitere Zentralrevision. |

In beiden Fällen kann nur ein Prozess die Dienstsperre halten. Nach dem
Abbruch übernehmen die Sicherung im Stillstand und die isolierte
Wiederherstellung genau die aktive Datei mit einem Audit-Eintrag. Die
Arbeitsdatei wird nicht mitgesichert. Die Wiederherstellung mit der jeweils anderen
Bestätigungsrevision scheitert. Nach dem Dienststart liefern vier parallele
Abfragen dieselbe erwartete Revision. Der Audit-Beleg bleibt erhalten.

**Grenzen.** Der Test beendet den Schreibprozess an zwei festgelegten
Punkten. Die parallelen HTTPS-Anfragen folgen nach dem Neustart. Ein
Abbruch des laufenden Webdienstes unter Netzlast, ein Stromausfall und
die Sperrwirkung auf EFS sind weiterhin offen. Es wurde kein Testschalter
in den produktiven Dienst eingebaut. Ein Entzug betrifft künftige
Zugriffe. Eine früher übernommene Offline-Kopie bleibt davon unberührt.

Der lokale Aufruf oben bestand mit zwölf Prüfblöcken unter Windows und
.NET SDK 8.0.428, ohne Buildwarnungen oder Fehler. Die folgenden
SHA-256-Werte gehören zu diesem lokalen Lauf.

| Datei | SHA-256 |
| --- | --- |
| `RFiDGear.Builder.Tests.dll` | `29A5D73733C044A25C3D1C3832C5396F572FD159FE6A44C5754602EB6B4C402F` |
| `RFiDGear.Builder.SyncServer.dll` | `E405EC306419092DA5A33B7B5C74258F8AFAFB305563FEA7B173BC6BE813A550` |
| `RFiDGear.Builder.Core.dll` | `2183484153F45F54464BD63AAAAB85080B1FD47874A217937FE94AAA90BA7673` |
| Lokales Prüfprotokoll | `C731B44B9A6FF277551653A52E974EBFD3BB83CA48AF31C5C27B64CD0D837D1B` |

## Behobene Fehler

- Vor der Korrektur galten im Test ein falscher Server-Fingerabdruck und
  ein entzogenes Gerät bei neuer Verbindung als Netzausfall. Die Zentrale
  verweigerte den Zugriff. Der Client hätte dadurch aber automatisch beim
  alten lokalen Stand bleiben können. Jetzt lassen nur erkannte DNS- oder
  Verbindungsfehler vor Erhalt des ersten Zentralstands diesen Weg zu.
  TLS-Fehler, HTTP-Ablehnung, Abbruch, unklare Antworten und fehlgeschlagene
  Folgedownloads sperren den automatischen Rückfall.
  [Fehlerkategorien in .NET](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httprequesterror?view=net-8.0)
- Der Abgleich wertet den bestätigten Revisionsstand einmal aus. Bibliothek
  und Gerät müssen zur Verbindung passen. Auch bei mehreren Identitäten
  verwendet die Projektsitzung mit eingerichteter Zentrale dasselbe Gerät
  für Abgleich und Öffnen. Zwei Teilberechtigungen ergänzen sich nicht.
- Ein bereits gesetzter Testfilter kann die komplette Testreihe nicht mehr
  verkürzen. Eine gezielte Auswahl ohne Treffer gilt als Fehler.

**Offline-Grenze.** Ein Entzug sperrt neue Zugriffe auf die Zentrale.
Wer früher berechtigt war und alte Kopien samt den zum Öffnen nötigen
Mitteln behalten hat, kann diese weiter lesen. Aus einem ausgefallenen
Dienst lässt sich der aktuelle Freigabestand nicht ableiten.

## Installer vorbereiten

Die [Paketprüfung 56a8087](https://github.com/schaffrath94/SieEncode/commit/56a8087887e293073bc4ed37d9723ac2ce7d19f4)
berücksichtigt den aktuellen PowerShell-Ordner auch nach einem Ordnerwechsel.
Das Skript für den Runtime-Build lehnt eine Ausgabe im Quellbaum und das
Ersetzen eines fremden, bereits gefüllten Verzeichnisses ab. Das Studio-Paket
übernimmt nur die erwarteten Begleitdateien. Zusätzliche Daten im
Runtime-Ordner führen zum Abbruch. Binärdateien werden vor der eigentlichen
Verpackung noch einmal gegen die Verteilhinweise geprüft.

Der Paketbau verlangt jetzt beide Versionsangaben ausdrücklich. Das folgende
Beispiel prüft nur Eingaben. `./artifacts/runtime` steht für ein zuvor
identifiziertes Runtime-Verzeichnis mit EXE, DLL und `BUILD-IDENTITY.json`.
Den Platzhalter durch den vollständigen Pfad zum eigenen Prüfsatz ersetzen.

```powershell
./Build-Release.ps1 -RuntimeSource ./artifacts/runtime -PackageVersion '1.0.0-test.1' -MsiProductVersion '1.3.1' -SkipPortable -CheckInputsOnly
```

Der Probelauf mit dem vorhandenen Prüfsatz ergab `versionIncreases = True`.
Die über [RelatedProducts](https://learn.microsoft.com/en-us/windows/win32/msi/installer-relatedproducts)
abgefragte Installation der Produktfamilie hat die numerische Version
`1.3.0`. Für [MSI ProductVersion](https://learn.microsoft.com/en-us/windows/win32/msi/productversion)
zählen drei numerische Felder. Der Paketname im Beispiel dient nur zur
Veranschaulichung. Keine der beiden Versionen wurde als Release festgelegt.

Der Paketbau prüft EXE und DLL vor dem Vorbereiten der Ausgaben und die
Kopien danach anhand von Namen, Dateigrößen und Prüfsummen. Eine passende
JSON-Datei allein beweist weder die Herkunft noch die Freigabe. Der beim
Probelauf gelesene Nachweis meldet lokale Änderungen beim Runtime-Build
und ausgelassene Buildtests. Die Prüfsumme der Runtime-DLL stimmt mit dem
[Nachweis für den internen Kandidaten 7](offline-groups-candidate7-verification.json)
überein. Das ist keine Aussage über das ganze Paket.

**RFiDGear.** Der geprüfte Studio-Arbeitsplatz ist auf die mitgelieferte
`SieEncode.Runtime` mit Versionskennung `1.0.0-rc17+rfidgear.2.0.10.12`
eingestellt. Studio und Runtime liegen in getrennten Repositories und
laufen in getrennten Prozessen. Der MSI enthält weiterhin beide. Eine
separat vorhandene Originalinstallation ersetzt die Runtime nicht.
Für einen Wechsel auf die offizielle Bridge sind Funktionsvergleich,
Geräteprüfung und Freigabe der konkreten Kombination erforderlich.

Das jüngste [GitHub-Release des Originals](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1)
ist beim Abgleich v2.1.1. Die Store-Ausgabe 2.2.0 enthält laut Entwickler
ebenfalls die älteren Teile des Erweiterungssystems. Vor Weitergabe
[Herkunft und weitere Lizenzfragen](RFIDGEAR-RECHTE-2026-12-26.md#rückmeldung-zum-erweiterungssystem)
klären oder betroffene Teile geprüft ersetzen. Keine Runtime-Migration in
diesem Stand.

### Noch ausstehende Installationsprobe

1. Erst nach Klärung der Weitergabe einen eindeutigen MSI-Prüfsatz aus
   sauberem Quellstand erstellen. MSI, Versionsangaben, UpgradeCode und
   Prüfsummen der konkreten Studio- und Runtime-Dateien festhalten.
2. In einem lizenzierten, separaten Windows-Labor eine Neuinstallation und
   aus einem zweiten Ausgangszustand das Upgrade von `1.3.0` prüfen.
   Eintrag in der Windows-Programmliste und installierte Dateien vergleichen.
3. Studio und Station aus der Installation starten. Mit zwei getrennten
   Windows-Konten die [Teamverwaltung](TEAMVERWALTUNG-ABNAHME-1.0.md) und
   [das erste Projekt](../ERSTES-PROJEKT.md) nur mit Testmaterial prüfen.
   Zugriff und Ablehnung, Sicherung und Wiederherstellung sowie Neustart
   und Deinstallation mit Erhalt der Testdaten protokollieren.
4. Eine [Hardwareabnahme](../HARDWARE-ABNAHME.md) separat nur mit freigegebenem
   Reader und Testtransponder durchführen. Keine unbekannte Karte verwenden.

## Lokale Ergebnisse

Die folgende Tabelle dokumentiert den ersten Lauf vom 26.12.2026.

| Softwareprüfung | Ergebnis |
| --- | --- |
| `./Test-CI.ps1` | 88/88 Regressionstests, 13 Profilphasen lokal, 10 HTTPS-Prüfblöcke. Release-Builds ohne Warnungen. Der vorab gesetzte Testfilter blieb anschließend erhalten. |
| Verteilhinweise und Paketprüfung | Positivfall und 8 Negativfälle für Hinweise. 25 negative Eingabefälle unter PowerShell 7 und Windows PowerShell 5.1 erkannt. |
| Isolierter Studio-Build | `--self-test` erfolgreich, `--ui-smoke-test` mit 126 Prüfungen und fünf Kompatibilitätsszenarien, Hardwarebeleg aus. |
| Getrennter synthetischer Dialogbuild | `--test-station-layout` erfolgreich. Studio-Prüfsummen vor und nach dem Dialogbuild identisch. |
| `./tools/Test-SyncServerContainerArchive.ps1` | Sieben Schichten des Linux-Archivs geprüft, linux/amd64, Benutzer 1654, Port 8443/tcp. Kein laufender Linux-Container getestet. |

Die folgenden SHA-256-Werte bezeichnen lokale Prüfausgaben des
Entwicklungsbuilds `1.1.0-rc15+9051fbfff82ab4f0b6a366619cd53850f452bf10` und die
zugehörigen Testartefakte. Es wurde kein MSI erstellt, signiert, installiert
oder veröffentlicht.

| Datei | SHA-256 |
| --- | --- |
| `SieEncode.dll` | `60BCF1F303B7112836FA8D03C8A1160BB46E162B2833AE77555281D444AD172E` |
| `SieEncode.exe` | `1F105DE9A00AF1A8F9F958B29FE977A8C60B1D71077A4E780C1B4C8A1F73A7F2` |
| `RFiDGear.Builder.Core.dll` | `EF08713C6F552CE021B69F5AAB2C7DCBE8E522656DE5CDD5432DC772BC613DCB` |
| `SieEncode.DialogTests.dll` | `1EE4911D2211E3F83B176653F647B135D9943D315D49709B819877E4BA89C8FC` |
| `RFiDGear.Builder.SyncServer.dll` | `87471E63004C9316AF0480BDBB9ADA85F776F2C337560F1E64A7AA20AD7F430E` |
| Linux-Testarchiv | `97ED135B4DB4A7E7750ECBDA0069A611EC2C3C9387F4DDB505E0D08FAD608449` |
