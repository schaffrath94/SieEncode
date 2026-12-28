# Separates RFiDGear · Installations- und Startprüfung

> Historischer Nachweis zu 2.1.1. Für den aktuellen Branch gelten
> [RFiDGear 2.3.0 und der neue Dateiabgleich](RFIDGEAR-230-2026-12-28.md).
> Das Prüfskript im aktuellen Branch erwartet das Paket 2.3.0.

Stand 27.12.2026 (MEZ) · [Studio-CLI und Startlogik](https://github.com/schaffrath94/SieEncode/commit/ab3c1fd705d3d619de7355ac45fc9094029b5b47) · [Studio-Dialog](https://github.com/schaffrath94/SieEncode/commit/564c4a3bcac8dcd509e3e6426d67fe62bde0bce5) · [Paketvergleich](https://github.com/schaffrath94/SieEncode/commit/814d435825eddfeeb908e42d32b5b52a5a7d0f4b)

**Ergebnis.** Die Studio-CLI hat das separat installierte
[RFiDGear 2.1.1 für Windows x64](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1)
einmal sichtbar gestartet. Der Host meldete nach dem Start Leerlauf ohne
Projekt und ohne Reader. Die Statusabfrage bestätigte die erwartete
Instanz und die benötigten Schnittstellen. Die Ausgabe erlaubt weder
einen produktiven Schlüsselabruf noch einen Schreibauftrag.
Die Kartenstationen verwenden weiter SieEncode.Runtime.

## Bedienung im Entwicklungsbuild

Die [Arbeitsplatzanleitung](../STARTSEITE-UND-EINSTELLUNGEN.md#separates-rfidgear-prüfen)
beschreibt beide Schritte. In der erweiterten Ansicht über **Hilfe → Werkzeuge · Experten → Separates RFiDGear prüfen** öffnen.
Der Dateivergleich funktioniert ohne laufendes RFiDGear. Das Programm
bleibt dabei geschlossen, sofern es zuvor geschlossen war.

Für den optionalen Statustest müssen Reader und Testkarte entfernt sein.
RFiDGear muss geschlossen sein und darf kein Projekt automatisch laden.
Die Vorbereitung bestätigen und **RFiDGear zum Statustest starten** wählen.
**Nach dem Test das RFiDGear-Fenster selbst schließen.** Die externe
Steuerung gilt für diesen Programmstart. Das Schließen des Studio-Dialogs
beendet RFiDGear nicht. Eine zuvor unabhängig aktivierte dauerhafte
Einstellung des Originals bleibt unberührt.

| Befund | Weiteres Vorgehen |
| --- | --- |
| Installation nicht bestätigt | Die Standardinstallation, Version und Erweiterungen prüfen. Keine Dateien löschen. Bei einer anderen Ausgabe das zugehörige Originalpaket erneut prüfen lassen. |
| RFiDGear oder SieEncode.Runtime läuft bereits | Den laufenden Vorgang zuerst sicher abschließen und die Anwendung selbst beenden. |
| Statustest nicht bestanden | Das Originalfenster auf Startmeldungen prüfen. Der Status muss aktuell sein. Ein Projekt, eine Kartenmeldung, eine laufende Aufgabe oder die Automatik schließen den Erfolg aus. RFiDGear anschließend schließen. |
| Statustest bestanden | Das Original hat auf die Statusfrage geantwortet. Reader erst nach dem Schließen wieder anschließen. Für Kartenarbeit weiter die reguläre Station verwenden. |

## Welche Dateien geprüft werden

Das [Referenzskript](../../tools/Get-OfficialBridgeReference.ps1) liest
die vollständige Setup-Datei und das eingebettete MSI als Daten.
Die beiden vorgegebenen Prüfsummen müssen übereinstimmen, bevor WiX
die jeweilige Datei extrahiert. Es wird keine Installation ausgelöst.

| Geprüfter Eingang | SHA-256 |
| --- | --- |
| GitHub-Asset `RFiDGearBundleSetup.exe`, 387738952 Byte | `9BE92BBA9AF2B2C228CAA7229FBBDC90B9A83881D01679E8C3101285A3D495F7` |
| Eingebettetes `RFiDGear_Setup_x64.msi` | `30F290236A32DB544C45F33575C78F9F3B12DC93B2C5D66369E8D43C7730F657` |
| WiX 3.14.1.8722 `dark.exe` | `A5717DB404E5B7CF10C40272D3A206BBE39A579FDB1DD378BA20A0C7419078E7` |

Für jede Datei bildet das Skript eine Zeile aus dem relativen
Installationspfad mit `/`, einem Tabulator, der SHA-256-Prüfsumme in
Großbuchstaben und LF. Die ordinal sortierten Zeilen werden ohne
Byte Order Mark in UTF-8 kodiert und gemeinsam mit SHA-256 gehasht.
Die Referenzen stammen aus dem MSI. Eine synthetische Datei mit
falscher Prüfsumme wurde vor der Extraktion abgewiesen.

| Bereich | Anzahl | Byte | SHA-256 der sortierten Zeilen |
| --- | ---: | ---: | --- |
| `INSTALLDIR` unter Programme | 281 | 168345896 | `51F9CC8C5CD860F24F5A057D7FDC120BED229C65AB8052F69F7EA694246686D1` |
| `RFiDGearExtensionsFolder` unter ProgramData | 22 | 6362231 | `96FBE294B65C7859F3E210FA7BB5553B737AD8AA18F51669B500D0972176E524` |

Im unabhängigen Vergleich der installierten Dateien stimmten alle 303
Pfade und Einzelprüfsummen mit dem MSI überein. Beide Verzeichnisse
enthielten keine zusätzlichen Dateien. Das schließt die beim
[früheren Vergleich ausgewählten 162 Dateien](RFIDGEAR-LESELAUF-2026-12-26.md)
ein. Die [Studio-Prüfung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeInstallation.cs)
ermittelte dieselben zwei Summen wie das separate PowerShell-Verfahren.

Die Startprüfung wählt ausschließlich die lokalen Standardordner. Sie
verweigert Verknüpfungen und Umleitungen über Reparse Points, abweichende
Dateien und zusätzliche benutzerspezifische Erweiterungen. Im
[Benutzerordner für installierte Erweiterungen](https://github.com/c3rebro/RFiDGear/blob/02ef5a22007a999e0512e774fa93c9def48bdc2c/RFiDGear/Infrastructure/ExtensionPackages/ExtensionPackageLayout.cs#L9-L20)
ist nur die reguläre Sperrdatei `.lock` zulässig. Direkt vor dem Start
prüft Studio die Dateien erneut und hält ihre Lesezugriffe bis zur
abschließenden Kontrolle. Eine andere Ausgabe erfordert eine neue
Referenz aus einem geprüften Paket. Die lokalen Dateien werden nie
automatisch zur Referenz erhoben.

## Der echte Starttest

1. Der Bediener bestätigte den abgezogenen Reader, den freien Testplatz
   und die deaktivierte automatische Projektladung. Vor dem Start liefen
   weder RFiDGear noch SieEncode.Runtime. Der Windows-Prozess lief ohne
   Administratorrechte.
2. Der [Startcode](../../src/RFiDGear.Builder.Runtime/OfficialBridgeStart.cs)
   öffnete genau einmal die geprüfte EXE mit `EXTERNALCONTROL=1`.
   Die Anwendung erhielt weder Projektpfad noch Schlüsselargumente.
3. Der Client prüfte den Server der benutzergebundenen Named Pipe
   vor dem ersten Aufruf. Er verlangte die Prozess-ID, die Startzeit,
   den EXE-Pfad und die Windows-Sitzung des gerade gestarteten Prozesses.
   Die [Statuslogik](../../src/RFiDGear.Builder.Runtime/OfficialBridgeProtocol.cs)
   sendet `hello` ohne Ereignisabonnement und `getStatus`. Während der
   Initialisierung ist nur eine erneute Statusfrage auf derselben
   Verbindung zulässig. Das Zeitlimit der Verbindung beträgt 35 Sekunden.
4. Die Versionsmeldung und die Instanzkennung stimmten. Der Host meldete
   den abgeschlossenen Start, eine reagierende Oberfläche, aktuelle Daten,
   keine Initialisierung, keinen laufenden Auftrag, keine Automatik,
   keinen früheren Lauf, ein leeres Projekt und `noReader` ohne Karten.
   Die erforderlichen Fähigkeiten einschließlich der Freigabe je Karte
   waren vorhanden. Der Client sendete keinen Scan, Projekt-, Schlüssel-
   oder Kartenauftrag.
5. Exitcode 0, genau ein passender Prozess mit Fenster. Der erste
   Prüfsummenzugriff des äußeren Testskripts traf auf eine noch geöffnete
   Ausgabedatei. Beim gemeinsamen Lesen und anschließend nach dem
   Schließen des Hosts waren die 927 Byte identisch. Bei der Abschlusskontrolle
   lief kein RFiDGear-Prozess mehr. Der Test wurde dafür nicht wiederholt.

| Nachweis des echten Laufs am Stand `ab3c1fd` | SHA-256 |
| --- | --- |
| `RFiDGear.Builder.Cli.dll` | `0D4DF6C85692753D764D779BDC4A978F844DF9C027E26A9C4456A18EB284DFE4` |
| Studio-Adapter `RFiDGear.Builder.Runtime.dll` | `4EB030E2382DBF18530CC1587972990D95B147B8C090F0D5D7137A0C1F41072C` |
| Lokaler Statusbericht | `05C688876E5E7B7DF3F5FFDAED19AE157B35D59947E9CFD72EC6E0562C7C1F3F` |

Der Statusbericht enthält keine lokalen Pfade, Prozess-, Sitzungs-,
Karten- oder Schlüsselkennungen. Das Originalfenster und dessen
eigenständige Windows-Initialisierung gehören zum Test. Die Anzeige
`noReader` ist ein Statusbefund und ersetzt keine physische Prüfung.

## Wiederholen unter Windows

Für den Paketvergleich PowerShell ab 7.4 und die oben angegebene
vertrauenswürdige WiX-Installation verwenden. Das Studio-Kommando
für den Dateiabgleich benötigt weder WiX noch einen Download.

```powershell
./tools/Get-OfficialBridgeReference.ps1 -Bundle $SetupDatei -DarkExe $WixDark
dotnet build src/RFiDGear.Builder.Cli/RFiDGear.Builder.Cli.csproj -c Release
$cli = 'src/RFiDGear.Builder.Cli/bin/Release/net8.0/RFiDGear.Builder.Cli.dll'
dotnet $cli inspect-official-installation
```

Der folgende Befehl startet das Original sichtbar. Erst nach den oben
genannten Vorbereitungen ausführen und RFiDGear danach selbst schließen.

```powershell
dotnet $cli test-official-bridge-start --confirm-no-reader-or-project
```

Die ältere Diagnose `inspect-official-bridge` bleibt verfügbar. Sie
prüft eine bereits gestartete Instanz anhand des gewählten Pfades.
Sie erteilt keine Start- oder Schlüsselfreigabe.

## Softwaretests am Studio-Stand [814d435](https://github.com/schaffrath94/SieEncode/commit/814d435825eddfeeb908e42d32b5b52a5a7d0f4b)

| Prüfung | Tatsächlicher Befund |
| --- | --- |
| [Dateiabgleich](../../tests/RFiDGear.Builder.Tests/OfficialBridgeInstallationTests.cs) | Geänderte Bytes gleicher Länge, umbenannte oder fehlende Dateien, neue Erweiterungen und Abbruch sperren den Test. Schreibzugriff bei gehaltener Dateisperre scheitert. |
| [Startprüfung](../../tests/RFiDGear.Builder.Tests/OfficialBridgeStartTests.cs) | 19 veränderte Antworten abgewiesen. Ein eigener Antwortprozess bestätigt genau ein `hello` und bei verzögertem Start zwei `getStatus`. Abbruch und bereits beendeter Prozess geprüft. |
| CLI | Vier ungeeignete Aufrufe einschließlich fehlender Bestätigung ohne Start abgelehnt. |
| [Studio-Dialog](../../src/RFiDGear.Builder.App/OfficialBridgeWindow.xaml) | Echter WPF-Dialog mit simulierten Antworten. Fehlende Dateien, abgewählte Bestätigung, Doppelklick, Leerlauf, belegter Host und Fehler geprüft. Der Bedienlauf enthält 127 erfolgreiche Prüfpunkte und eine Matrix mit fünf synthetischen Projekten. |
| `Test-CI.ps1` | 104/104 Tests, darunter 16 für die Bridge. Fünf Builds ohne Warnungen und Fehler. 13 Phasen der Schlüsselbibliothek in einem Windows-Profil und HTTPS über Loopback ohne SieTask erfolgreich. |
| Paketprüfungen | Eine Positivprobe und acht Negativfälle für Verteilungshinweise sowie 25 ungültige Paketkonfigurationen bestanden. Keine Paketerstellung. |

Der Dialogtest lief mit den in `564c4a3` eingecheckten UI-Änderungen.
Der echte Start verwendete die CLI mit derselben Startlogik. Eine
manuelle Bedienabnahme im installierten Studio steht aus.

### Parallel geprüfte Originalquellen

Die [Anpassung des Testaufbaus](https://github.com/schaffrath94/SieEncode/commit/39dbb112e8ecddefd55a670baf0455088a90f17f)
betrifft ausschließlich die Softwaretests. Die ersten parallelen Versuche brachen vor dem Start der gemeinsamen
Tests ab. Die laufende Studio-Regression hielt die gemeinsame Ausgabe von
`RFiDGear.Builder.Core.dll` gesperrt. Das
[Prüfskript](../../tools/Test-OfficialBridgeInterop.ps1) baut jetzt auch
den Studio-Testclient je Aufruf in einem eigenen temporären Verzeichnis.
Der Original-Testhost bezieht die Studio-Referenzen aus genau diesem
Ordner. Die Prüfsummen von Core und RfPrj müssen auf beiden Seiten
übereinstimmen.

Beide Wiederholungen bestanden 51 Fälle. Zunächst führten die zufälligen
Ausgabepfade zu unterschiedlichen Client-Prüfsummen. Eine feste
Pfadabbildung für den Compiler beseitigte den Unterschied. Zwei separate
Vergleichsbuilds am selben Quellstand ergaben für alle vier Studio-DLLs
dieselben Prüfsummen. Die folgenden abschließenden Läufe verwenden
dieselbe `RFiDGear.Builder.Tests.dll` mit SHA-256
`B3D410957546621B4EB430AFEA8ABCFC87275E3F85F06EA89DD23F46400D90EC`.

| Quellstand RFiDGear | Tests | SHA-256 der lokal gebauten Hostbibliothek |
| --- | ---: | --- |
| [v2.1.1](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) | 51/51 | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| [master · f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) | 51/51 | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |

Die Ergebnisdateien enthalten dieselben 51 Testnamen ohne Auslassungen.
Die [Laborabläufe](RFIDGEAR-UID-PRUEFUNG-2026-12-27.md)
nutzen synthetische Schlüssel und simulierte Reader. Die Tabelle zählt
die gleichen Tests je Stand nur einmal. Im Original verbleiben unter
anderem SDK-Warnungen `NETSDK1206` für die native Reader-Bibliothek.
Die Übereinstimmung der beiden Testbuilds bezieht sich auf den lokalen
Quellstand und die verwendeten SDKs. Für einen Release-Installer liegt
damit kein Nachweis der Reproduzierbarkeit vor.

## Abstimmung mit dem Originalprojekt

Der Entwickler möchte [2.3.0 mit den Lizenz- und Herkunftskorrekturen vorziehen](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8108471469).
Wir haben [dem Ablauf zugestimmt](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8108557656).
Auf `master` sollen danach erst die AID-Liste mit der
[Speicherkorrektur #427](https://github.com/c3rebro/RFiDGear/issues/427)
und dann die Dateiliste zur Erprobung folgen. Der [Entwurf in #232](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8108471158)
beschreibt zwei lesende Aufgaben mit `inventoryDetails` je Aufgabe.
Die Bezeichnungen und die eigene Capability sind Vorschläge.
Die beiden Aufgaben waren beim Abgleich noch nicht implementiert.
Der Starttest bleibt bis zum separaten Paketvergleich auf die
geprüfte Version 2.1.1 beschränkt.

### Prüffälle für die nächste Originalversion

Die beiden JSON-Beispiele des Entwicklers wurden mit
[der Kartenerkennung](../../src/RFiDGear.Builder.Runtime/CardRecognitionService.cs)
und [der Dateiansicht](../../src/RFiDGear.Builder.Runtime/ApplicationInventoryReportService.cs)
abgeglichen. Die folgende Tabelle fasst [unsere Rückmeldung](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8108553762)
zusammen und beschreibt die noch offenen Prüfungen am künftigen Host.

| Eingabe | Erwarteter Befund |
| --- | --- |
| Vollständige AID-Liste mit 1 und 3 | Numerische IDs genügen. Studio zeigt `000001` und `000003` an. Das PICC-KeySettings-Byte bleibt erhalten. |
| Vollständige Liste, Speicher nicht ermittelt | Die Liste kann vollständig sein, auch wenn Angaben zur Karte fehlen. Ergebnis für den Speicher unbekannt. Tatsächlich gelesene 0 Byte bleiben 0. |
| Leere Liste bei verweigertem, abgebrochenem oder unbestätigtem Lesen | Kein Leerbefund. Nur eine belegte, vollständige Auflistung derselben Karte kann deren fehlende Einträge bestätigen. |
| Dateinummern 1, 2 und 5 vollständig erfasst, Einstellungen von 2 gesperrt | Drei bekannte Nummern, zwei lesbare Beschreibungen, ein gesperrter Eintrag. Status je Datei und gemeinsamer Fehlergrund genügen. Ein genauerer Grund je Datei bleibt optional. |
| Anmeldung oder Lesen der Anwendungseinstellungen scheitert | Anmeldung, Dateiliste und Metadaten getrennt ausweisen. Schlüsseltyp, maximale Schlüsselanzahl und Einstellungsbyte nur bei bestätigtem Lesen zeigen. |
| Mehrere Aufgaben in einem Lauf | Ergebnis je Aufgabe, eindeutig an Lauf, Karte, Revision und Aufgabe gebunden. Bei unbekannter AID erst nach Auswahl mit neuer Freigabe weiterlesen. |
| Kartenwechsel, Lücke im Ergebnisprotokoll oder unbekanntes Schema | Keine vollständige Inventur bestätigen. Keine Schlüsselwerte oder Dateiinhalte in den Metadaten. |

Ein eigener Vollständigkeitsstatus für die Liste würde im Beispiel
mit der gesperrten Datei den belegten Umfang von der Lesbarkeit der
Metadaten trennen. Bis der Host diese Unterscheidung nachweisbar
unterstützt, bleibt eine Teilliste unbestätigt.

## Freigabegrenzen

Der Abgleich belegt die Übereinstimmung der Dateien mit dem
veröffentlichten Paket und ordnet die Pipe dem gestarteten Prozess zu.
Die [offene Vertrauensfrage zur Signatur](RFIDGEAR-LESELAUF-2026-12-26.md#gegenprobe-mit-der-installierten-originalversion)
bleibt bestehen. Der Dateivergleich prüft weder die Signaturkette noch alle
zur Laufzeit geladenen Module. Es wurde kein Zertifikat installiert und
keine dauerhafte Einstellung für die externe Steuerung gesetzt.

Für den Wechsel der Kartenstationen fehlen die Abnahme der späteren
Originalversion, die [Nachweise zur Weitergabe](RFIDGEAR-RECHTE-2026-12-26.md),
die Inventuren, getrennte Windows-Profile und die Freigabe am
vorgesehenen Reader mit einer geeigneten Testkarte. Der Test berechtigt
nicht zur Übertragung produktiver Schlüssel. Die separat gepflegte
SieEncode.Runtime, die installierten Programmdateien und der Hauptzweig
blieben unverändert.
