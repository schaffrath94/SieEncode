# RFiDGear getrennt prüfen · Umfang und Befunde

Stand 27.12.2026 · [Bedienung](../STARTSEITE-UND-EINSTELLUNGEN.md#lokale-projektvorschau) · [Kartenanalyse](../KODIERSTATION-UND-ANALYSE.md#was-das-ergebnis-belegt)

**Aktualisierung um 14:02 MEZ** · [Zusammengeführter Stand für 2.3.0.0](#ergänzung-zum-zusammengeführten-quellstand-2300) mit 70 Integrationsprüfungen und 45 Originaltests geprüft.

## Einsatzgrenze

Die Stationen bleiben bei SieEncode.Runtime. Im Entwicklungsbuild kann man
den Prüfumfang des gespeicherten Projekts vorab sehen. Der getrennte
[Statustest](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md) sendet weiterhin
nur `hello` und `getStatus`. In diesem Durchgang haben wir das installierte
Programm weder gestartet noch verändert.

## Was die Vorschau zählt

Die [Vorschau](../../src/RFiDGear.Builder.App/OfficialBridgeWindow.xaml.cs)
liest erst beim Aufklappen den gespeicherten Stand aus dem Projektkatalog.
Sie prüft die gewählten Profilstände und bei Bibliotheksprojekten den
Umfang der Verweise. Sie entsperrt keinen Vault und überträgt keinen Auftrag.
Ein passender Verweis belegt keine Berechtigung und keinen verfügbaren Schlüssel.

Die Rechnung ist eine UID-Prüfung je Lauf, zwei Prüfungen je ausgewählter
Anwendung und eine Prüfung je bekannter Datei. Bei vier Anwendungen und
fünf Dateien sind das 14 Aufgaben. Entfällt bei einer Erweiterung die
Grundanwendung mit einer Datei, bleiben 11. Die Vorschau zählt geplante
Vergleiche, keine auf dem Transponder entdeckten Dateien. Die separate
Anmeldeprüfung auf Kartenebene gehört nicht zu dieser Summe.

## Was das Labor mit beiden Originalständen prüft

Das [Prüfskript](../../tools/Test-OfficialBridgeInterop.ps1) startet einen
Studio-Testclient und die originale Hostlogik aus festgelegten Quellständen.
Die simulierte Reader-Schnittstelle protokolliert die Aufrufe für die Tests.
Alle Schlüssel und Testbibliotheken werden im Labor erzeugt. Eine reguläre
Installation, ein angeschlossener Reader oder gespeicherte Anwenderdaten
werden dafür nicht benötigt.

| Fall | Geprüftes Verhalten |
| --- | --- |
| Vier Anwendungen, fünf Dateien, vier getrennte Schlüsselzuordnungen | 13 Rückfragen für 14 Aufgaben einschließlich der UID-Prüfung. Dieselbe Dateinummer in unterschiedlichen Anwendungen bleibt getrennt. Nur Datei 7 der zweiten Anwendung weicht im Größenfall ab. Erwartet sind 81 Byte, gelesen wurden 79. |
| Gleiche Dateigröße, geänderte Rechte | Beide Größen sind 79 Byte. Der Vergleich weist sechs andere Abweichungen einzeln aus, darunter Leserecht, Schreibrecht, kombinierter Zugriff und Änderung der Rechte. |
| Dateizugriff verweigert oder erfolgreiche Antwort ohne Einstellungen | Die Befunde unterscheiden fehlende Berechtigung und Transportfehler. Für die betroffene Datei entstehen keine erfundenen Istwerte. |
| Freigabe widerrufen | Weitere Anfragen für die entzogene Zuordnung bleiben unbeantwortet bzw. werden abgewiesen. Aus dem abgebrochenen Austausch entsteht kein bestätigter Teilvergleich. |
| Ein einzelner PICC-Zugang | Eine gewählte Zuordnung, AID `000000`, Schlüsselnummer 0. Erfolg, abgewiesene Anmeldung, fehlende Berechtigung, Transportfehler und nicht bereitgestellter Schlüssel bleiben getrennt. Keine automatische Schlüsselsuche. |
| Startantwort verloren | Der Test trennt die Verbindung nach dem Senden von `startRun`. Der Auftrag startet einmal. Spätere Statusabfragen lösen keinen weiteren Start aus. Beim Abbruch vor dem Senden bleibt es bei null Starts. |
| Unpassender Befund | Ein Vergleich verträgt keine fremde AID, zusätzliche ungeplante Inventurdaten oder abweichende Revision. Ohne bestätigte UID-Prüfung gibt es keinen bestätigten Gesamtvergleich. |

Der [Vergleich](../../src/RFiDGear.Builder.Runtime/OfficialBridgeReadback.cs)
übernimmt ausschließlich geprüfte Aufgabennummern, Typen, AIDs,
Dateinummern, Ergebnisarten und numerische Soll-/Istwerte. Er übernimmt
keine UID, Pfade, Schlüssel, Dateiinhalte oder freien Meldungstexte.

Der [lokale Beleg](../../src/RFiDGear.Builder.Runtime/OfficialBridgeReceipt.cs)
enthält nur die zufällige Auftrags-ID, Prüfsummen für Instanz, Revision und
Prüfarchiv, die Aufgabenanzahl und die Kennzeichnung des Freigabemodus.
Im Labor dient er dem Nachfragen per `getRunResult` bei Einzelaufträgen.
Er ist kein signierter Erfolgsnachweis und stellt keine Berechtigung wieder her.
Auch „abgeschlossen“ ohne abrufbare Details bleibt fachlich unbestätigt.
Eine automatische Wiederholung findet nicht statt.

### Grenze des Lesetests

Das Original kann vor dem ersten gebundenen Task die Anwendungsliste
über den Reader abfragen. Die Ablehnung einer späteren Schlüsselanforderung
schließt einen vorangehenden Reader-Zugriff daher nicht aus. Die vorliegende
Prüfung hat nur die Aufrufe am simulierten Reader erfasst.

## Zwei korrigierte Fehler in der bisherigen Auswertung

Die Fehler wurden mit [synthetischen Tests](../../tests/RFiDGear.Builder.Tests/InventoryEvidenceTests.cs)
reproduziert. Die Korrekturen gehören zur Studio-Auswertung der heutigen
Runtime. Sie belegen keine neue Funktion der Original-Bridge.

### Fehlende Anwendungsliste

Im Testprotokoll stand eine Anwendung, aber das Feld mit den AIDs fehlte.
Studio meldete zuvor „LEER“ und wies die Erweiterung im Bericht als möglich
aus. Nun bleibt die Struktur ungeklärt und die Erweiterung gesperrt.
Ein Leerbefund setzt einen bestätigten Aufgabenplan und Abschluss sowie
die ausdrücklich gelieferte leere Liste mit numerischer Anzahl 0 voraus.
Doppelte, ungültige oder widersprüchliche Einträge werden verworfen.
Für die Erweiterung müssen außerdem die Ziel-AIDs eindeutig und frei sein
und das Einstellungsbyte muss der gemeldeten Berechtigung entsprechen.
Mehrere mögliche PICC-Zugänge ergeben keinen eindeutigen Standardzugang.

Studio kann nur die tatsächlich gelieferten Felder prüfen. Falls der
Reader oder die Runtime einen fehlenden Befund bereits vor der Übertragung
durch eine leere Liste samt Anzahl 0 ersetzt, kann Studio diese Herkunft
nicht rekonstruieren. Die heutige Runtime lässt Speicherwerte von 0 bei
unsicherer Herkunft weg. Studio erhält ausdrücklich gemeldete 0 Byte,
während ein fehlender Messwert unbekannt bleibt.

### Verweigerte Dateiliste

Bei `listing=PermissionDenied` und `fileCount=null` warf die Textauswertung
eine `System.InvalidOperationException`. Der Bericht kennzeichnet die Liste
jetzt als unvollständig. Bereits gelesene Einträge bleiben erhalten.
Vollständigkeit erfordert eine erfolgreiche Auflistung und eine explizite
Liste mit passender Anzahl und eindeutigen Nummern von 0 bis 31.
In der Station muss die Antwort zur ausgewählten AID gehören.
Die Auswertung verwendet denselben eingelesenen Stand für die Berichte.
Anmeldung, Einstellungen der Anwendung, Dateiliste, Dateirechte und
Lesenachweise bleiben getrennt. Nur belegte vollständige Inhalte zählen.
Eine erfolgreiche Auflistung erteilt keine Freigabe für Kartenänderungen.

## Was als Nächstes vom Original gebraucht wird

Beim Quellvergleich lag der letzte veröffentlichte Stand bei [Fassung 2.1.1](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1).
Die [Änderung am Erweiterungssystem](https://github.com/c3rebro/RFiDGear/pull/481/files)
betrifft auch das Laden von Erweiterungen und die Zuordnung von Ansichten.
Für einen späteren Teststand daher den echten Start und das Laden der
Erweiterungen neu prüfen. [#482](https://github.com/c3rebro/RFiDGear/pull/482/files)
dokumentiert die Herkunft der Reader-Bibliotheken,
[#483](https://github.com/c3rebro/RFiDGear/pull/483/files) ändert die
Releasehinweise. [#484](https://github.com/c3rebro/RFiDGear/pull/484/files)
ändert Versionsangaben in Projekt, Updatebeschreibung und Setup.
Keiner der vier geprüften Dateistände fügt die angefragten Aufgaben hinzu.

[Der Entwickler hat die Reihenfolge bestätigt](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8119804824).
Zuerst sollen Store-Edition und Setup 2.3.0 mit den Lizenz- und
Herkunftskorrekturen erscheinen. Danach folgt die Anwendungsliste
zusammen mit #427 auf `master`. Der vorgeschlagene eigene Status der
Auflistung (`listingCompleteness`) wird in den
[Entwurf](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8108471158)
aufgenommen. [Unsere Beispiele](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8108553762)
sind Prüfvorgaben. Der genaue Vertrag muss am implementierten Quellstand
überprüft werden.

1. Zunächst auf `master` die vollständige Liste der Anwendungen, die Bindung
   an dieselbe Karte und den [Speicherbefund](https://github.com/c3rebro/RFiDGear/issues/427)
   prüfen. Unbekannt, echte 0 Byte und ein Wert von der vorherigen Karte
   müssen unterscheidbar bleiben.
2. Danach die Dateiliste je Anwendung prüfen. Die
   [Falltabelle](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md#prüffälle-für-die-nächste-originalversion)
   gilt auch bei gesperrten Einstellungen und Teilantworten über die beiden
   Ergebniswege. Für die neuen Felder ist noch kein Live-Parser freigeschaltet.
3. Das spätere Originalpaket erneut gegen die Installation abgleichen.
   [Herkunft und Weitergabe](RFIDGEAR-RECHTE-2026-12-26.md), die
   Vertrauensprüfung der geladenen Module, getrennte Windows-Profile und
   die Abnahme mit Reader und Testkarte bleiben offen.

## Nachweis und Reproduktion

Die [Laborquellen c1fcccd](https://github.com/schaffrath94/SieEncode/commit/c1fcccdcea39ebd7e212eb08b36201da66257ec7)
liefen unter Windows mit PowerShell 7.6.9, Studio-SDK 8.0.428 und SDK 10.0.404
für das Original. Beide Durchgänge haben alle 70 verschiedenen Fälle ausgeführt.
Je Stand entfallen 25 auf einzelne Aufträge, zwei auf die Freigabe am
Ausführungspunkt und 19 auf gesteuerte Freigaben einschließlich der
unabhängigen Kontrolllesung. Weitere 24 prüfen unter anderem das Protokoll,
das Laden der Vorlagen und die Zuordnung der Schlüssel.

| Quellstand des Originals | Tests mit simuliertem Reader | SHA-256 der dort gebauten `RFiDGear.dll` |
| --- | --- | --- |
| [2.1.1 · 02ef5a2](https://github.com/c3rebro/RFiDGear/commit/02ef5a22007a999e0512e774fa93c9def48bdc2c) | 70 bestanden, 0 übersprungen | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| [master · f70eaa9](https://github.com/c3rebro/RFiDGear/commit/f70eaa9439a17c8e334dd8fee47a07a032161605) | 70 bestanden, 0 übersprungen | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |

Diese Prüfsummen gehören zu den Laborbauten. Für die Dateien einer
Installation gelten die Referenzen des jeweiligen Originalpakets.
Die Originalprojekte liefern weiterhin Buildwarnungen, darunter
`NETSDK1206` für `LibLogicalAccessNetCE.Native` und `win10-x64`.
Das Laden der nativen Reader-Bibliotheken ist separat zu prüfen.

Die folgenden vier Studio-Dateien des Testclients waren in beiden
Laborverzeichnissen jeweils SHA-256-gleich.

| Datei | SHA-256 |
| --- | --- |
| `RFiDGear.Builder.Tests.dll` | `F6059A6E988959D83068623CDF21E8C3CC8305734E096B2B5D49BFF58AA4D84A` |
| `RFiDGear.Builder.Runtime.dll` | `1E976C101CC30995F1A6CBE175D480E95E067EBEFA5725B40FE9EADD9010C0BA` |
| `RFiDGear.Builder.RfPrj.dll` | `BAC029C1A7596E19982968595B88FC8C3829B889780F9EBDDACA4E25A252DCA6` |
| `RFiDGear.Builder.Core.dll` | `6D9B522F2FDA5F113AC5A0EC9ABA3F45885F301106861296AA26DB4552DE55E3` |

Die eigenständige Studio-Prüfung deckte außerdem einen Wettlauf im
Testserver auf. Der Client konnte die Verbindung zum falschen Gegenüber
schließen, bevor der Server die Verbindung entgegennahm. Im ersten
Gesamtlauf bestanden 108 von 109 Tests. Seit der
[Korrektur c38f1bc](https://github.com/schaffrath94/SieEncode/commit/c38f1bc228c0bde5bab844c406fa96ce4824181a)
wartet der lokale Testserver zuerst auf die Verbindung. In 20 separaten
Prozessen wurden die Ablehnung vor dem ersten Byte und der anschließende
Abbruch bei zulässigem Gegenüber jeweils bestätigt. Die Änderung betrifft
den Testaufbau. Der obige Testclient-Hash ist der des vorangehenden
Interop-Laufs.

| Studio-Prüfung | Ergebnis |
| --- | --- |
| [Test-CI.ps1](../../Test-CI.ps1) | 109 von 109, darunter 19 Bridge-Tests. Studio-App, CLI und Synchronisationsdienst gebaut. |
| Bibliothek | 13 von 13 Phasen mit zwei Rollen unter **einem** Windows-Profil. Der Zugriff auf alte Kopien bleibt von einem späteren Entzug unberührt. |
| Synchronisation | Lokaler HTTPS-Test bestanden, einschließlich konkurrierender Änderungen, Entzug, Neustart und Wiederherstellung. Kein SieTask-Dienst beteiligt. |
| Oberfläche | 129 Prüfpunkte, fünf synthetische Projekte. Die lokale Vorschau wurde mit gespeicherter, veralteter und außerhalb des Projektordners liegender Auswahl geprüft. |
| Paketeingaben | Positiver Fall und acht Negativprüfungen der Hinweise sowie 25 negative Prüfungen der Eingaben bestanden. Kein Installer gebaut oder signiert. |

Für die Wiederholung im Studio-Checkout je eine saubere, getrennte
Arbeitskopie des Originals mit dem gewünschten Quellstand angeben.
`dotnet` im Suchpfad muss für Studio geeignet sein. Falls beide SDKs
getrennt installiert sind, das .NET-10-Programm über `-OriginalDotnet`
angeben. Die Testdateien mit lokalen Pfaden bleiben im temporären Ordner.

```powershell
./Test-CI.ps1
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory $Original211 -OriginalDotnet $Dotnet10
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory $OriginalMaster -OriginalDotnet $Dotnet10
```

Der [eingebaute Oberflächentest](../../src/RFiDGear.Builder.App/UiTestability.cs)
lief separat mit `--ui-smoke-test` in isolierten lokalen Verzeichnissen.
Die Ergebnisse belegen keine Hardwareabnahme, Installation, Rechtefreigabe
oder Erprobung auf einem weiteren Windows-Profil.

## Ergänzung zum zusammengeführten Quellstand 2.3.0.0

Am 27.12.2026 um 13:10 MEZ hat der Entwickler die Änderungen aus
[#481](https://github.com/c3rebro/RFiDGear/pull/481),
[#482](https://github.com/c3rebro/RFiDGear/pull/482),
[#483](https://github.com/c3rebro/RFiDGear/pull/483) und
[#484](https://github.com/c3rebro/RFiDGear/pull/484) zusammengeführt.
Der [Vergleich zum vorigen Stand](https://github.com/c3rebro/RFiDGear/compare/f70eaa9439a17c8e334dd8fee47a07a032161605...eb690a475e074da03da4d668ac352ecebdac5749)
enthält 19 Commits und 17 geänderte Dateien. Bridge-Vertrag, Taskausführung,
Reader-Provider und die Eingaben der nativen Bibliotheken sind unverändert.
Die beiden Inventuren aus [#232](https://github.com/c3rebro/RFiDGear/issues/232)
stehen noch aus.

Die Git-Baum-ID `555ca71ea3603bffe1acc326c77095fd424ba8f3` entspricht exakt
der [früheren lokalen Kombination](RFIDGEAR-KARTENFREIGABE-2026-12-27.md).
Auch der Abgleich der versionierten Dateien und des Index der Versuchskopie
ergab keine Differenz. Diese Aussage betrifft die Quellen. Bei den erstellten
Dateien geht unter anderem die Git-Revision in die Versionsinformation ein.

Das [Prüfskript](../../tools/Test-OfficialBridgeInterop.ps1) akzeptiert zusätzlich
die exakt benannte Revision für den Softwaretest. Es prüft die
Erweiterungen in einem separaten Testprozess mit eigenen Testverzeichnissen.
Die Installation auf dem Arbeitsplatz bleibt unberührt.

| Test gegen [`eb690a4`](https://github.com/c3rebro/RFiDGear/commit/eb690a475e074da03da4d668ac352ecebdac5749) | Ergebnis |
| --- | --- |
| Studio-Client aus [`d9947f2`](https://github.com/schaffrath94/SieEncode/commit/d9947f23eb78b14f98aab49ddd9590e108104e26) mit Originalhost und simuliertem Reader | 70 von 70 |
| Ermittlung von Erweiterungen und Verhalten bei fehlerhaften Erweiterungen | 20 von 20 |
| Zuordnung von Ansichten und WPF-Datenbindung | 10 von 10 |
| Auswahl der Dialogtypen | 15 von 15 |

| Laborbau | SHA-256 |
| --- | --- |
| `RFiDGear.dll` | `3D3014A6AB6974630AD5E1A6C505A84AE6C469BEA2DAF196DD03B727EC311670` |
| `RFiDGear.Builder.Tests.dll` | `CF484670AD9A37AD86B33D13C1ECC47E13A23358C49916E1B2EF78D2B73DF466` |
| `RFiDGear.Builder.Runtime.dll` | `ADD3F0E9CC4D5CE18E000A0EFFA8B82A5C4D065E707E870ED05FE04F40F95778` |

Zum Wiederholen die geprüfte Quellkopie mit der vollständigen Revision
`eb690a475e074da03da4d668ac352ecebdac5749` als `-OriginalDirectory` einsetzen.
Die beiden Testprotokolle `interop.trx` und `extensions.trx` bleiben lokal.
Assemblyversion, Dateiversion, Updatebeschreibung und Setupquelle lauten
`2.3.0.0`. Das Feld `ProductVersion` des Laborbaus enthält
`1.0.0+eb690a475e074da03da4d668ac352ecebdac5749`. Für die Identifikation
der Installation reicht dieses Feld allein daher nicht aus.

**Eine neue Version ist damit noch nicht für die Stationen freigegeben.**
Die lokale Projektvorschau bleibt unabhängig von der Installation.
Der optionale Starttest lässt weiterhin nur das zuvor geprüfte x64-Paket
2.1.1 zu. Für eine neue Ausgabe fehlen noch der Paketvergleich und ein
eigener Startnachweis. [Herkunft der Komponenten](RFIDGEAR-RECHTE-2026-12-26.md)
und Hardwareabnahme bleiben eigene Prüfpunkte.
