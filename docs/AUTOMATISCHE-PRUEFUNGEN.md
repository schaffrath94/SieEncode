# Kompakte Prüfungen auf dem Entwicklungsrechner

Für die Schlüsselbibliothek gibt es einen [Test über mehrere Prozesse und optional zwei Windows-Konten](design/SCHLUESSELBIBLIOTHEK-PROFILTEST.md). Die reguläre Windows-CI verwendet zwei Rollen auf einem Konto. Eine vorbereitete VirtualBox-Prüfung lässt sich unabhängig davon starten.

## Ein Einstieg, getrennte Prüfbereiche

Aus dem Studio-Repository mit PowerShell 7 auf Windows ausführen.

```powershell
./tools/Invoke-Checks.ps1 -Suite Core
```

Die Suite `Core` führt `Test-CI.ps1` mit synthetischen Daten aus. Ein
benachbartes Runtime-Repository ist dafür entbehrlich. Der Schalter
`-LocalSyncOnly` am CI-Skript begrenzt den Test auf die lokale Zentrale.

Für die separat gebaute Entwicklungsanwendung nach dem Release-Build
aus dem Quellcode, ohne Installation oder Freigabe, diesen Befehl verwenden.

```powershell
./tools/Invoke-Checks.ps1 -Suite AppSmoke -Executable ./src/RFiDGear.Builder.App/bin/Release/net8.0-windows/SieEncode.exe
```

Vorher SieEncode schließen. `AppSmoke` verwendet den bestehenden sichtbaren
Anwendungsprüflauf mit synthetischen Projekten, eigenen Einstellungen und
separaten temporären Verzeichnissen. `AppSelf` ist zusätzlich einzeln verfügbar;
AppSmoke enthält bereits RunSelfTest, daher nicht routinemäßig beide ausführen.
Die normale Hostinstallation wird nicht ersetzt oder bedient. Kein Readerzugriff,
keine Karten-Schreibtests und keine automatischen Installationen.

Der Bericht muss die Schritte der [Kodierstation](KODIERSTATION-UND-ANALYSE.md)
enthalten. Dazu gehören die zwölf Hilfeschritte, der lokale Einstieg vor der
Readerabfrage, die Korrektur von Einzelwerten und Listen, getrennte Ergebnisse
sowie die Wiederholung nach einer unterbrochenen Projektprüfung. Acht
synthetische Abfragen prüfen beide Einstiege, den gesperrten Doppelstart,
Gerätefehler und die ausdrückliche Wiederholung. Nur der erste Listendatensatz
wird in der Oberfläche geprüft.

Neun weitere synthetische Abfragen prüfen die [Transponderanalyse](KODIERSTATION-UND-ANALYSE.md#karteninfo-und-kennung-ansehen).
Der Test wechselt die Anzeigereihenfolge, prüft führende Nullen, löst die
Timer mit verkürztem Intervall aus und vergleicht getrennte Abfragen.
Er kontrolliert den Seitenwechsel während einer ausstehenden Antwort.
Die Projektvorschau deckt Anwendung, Dateiauswahl, Berechtigungsanzeige
und den Verlust der Quelldatei ab. Ein Platzhalter für die fehlende
Karteninventur darf niemals als leere Karte erscheinen.

Für eine gezielte Wiederholung während der Entwicklung bei bereits
wiederhergestellten Abhängigkeiten genügen diese Befehle im Repository.
Der zweite startet einen isolierten, unsichtbaren WPF-Testprozess.

```powershell
./tools/Build-DialogTests.ps1
$test = Start-Process -FilePath ./artifacts/dialog-test-build/SieEncode.DialogTests.exe -ArgumentList '--test-station-layout' -WindowStyle Hidden -PassThru -Wait
if ($test.ExitCode -ne 0) { throw "Stationsprüfung fehlgeschlagen ($($test.ExitCode))" }
```

Der kurze Lauf ersetzt die vollständige Prüfung des regulären Studio-Builds
vor einem Meilenstein nicht.

## Weniger Wiederholungen und Tokens

- `-Plan`: nur Eingaben prüfen und Prüfplan protokollieren, nichts ausführen.
- `PASSED`: in diesem Lauf bestanden.
- `REUSED`: frühere bestandene Ausführung bei gleichen Eingaben; ursprüngliches
  Datum und Log stehen im Bericht. Das ist ausdrücklich kein neuer Test.
- `FAILED`: konkretes Problem; der Prozesslog liegt neben dem Bericht.
- `-Force`: bewusster neuer Lauf auch bei gleichem Fingerabdruck.
- `-TimeoutSeconds`: Zeitlimit pro gestartetem Testprozess (Standard 600).

Die Fingerabdrücke berücksichtigen Runner, SDK, Rechner/Benutzer, Betriebssystem
und Quell-/Testdateien beziehungsweise den vollständigen Anwendungsordner.
Es gibt keine Wiederverwendung allein anhand einer Versionsnummer. Nach externen
Änderungen wie Treibern, Berechtigungen oder Zertifikatsumgebung `-Force` verwenden;
ein Dateifingerabdruck beschreibt nicht den gesamten Zustand des Rechners.

Ergebnisse bleiben lokal unter `artifacts/checks/<Lauf-ID>/summary.json`.
Keine Logs oder synthetischen Schlüssel automatisch veröffentlichen. Der Runner
startet Kindprozesse, trennt deren Ausgaben und beendet bei Timeout nur seinen
eigenen gestarteten Prozessbaum. Eine Sperrdatei verhindert parallele Runner.

## Grenzen

AppSmoke ruft das Anwendungsmodell auf. Die externe Dialogprüfung
ergänzt echte Windows-Dialoge einer separaten Testanwendung. Frühere
Mehrbenutzer- und MSI-Tests bleiben historische Nachweise. Ihre
versionsgebundenen Einmalskripte gehören nicht zum neuen Hostpfad.

Die Freigabe vom 17.11.2026 erlaubt sichtbare Tests mit synthetischen Daten auf
dem Host. Zweite Windows-Benutzer und zweite Rechner bleiben eigenständige
Nachweise. Produktive Einstellungen, Vaults und Identitäten bleiben außerhalb
der Testdaten. Ein neuer Desktoptest muss ausschließlich seinen eigenen Prozess
und seine eigenen Fixtures adressieren.

## Originales RFiDGear im isolierten Softwaretest

In einem eigenen sauberen Quellverzeichnis die im [Prüfbericht](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md)
genannte Originalrevision bereitstellen. Studio verwendet das .NET-8-SDK.
Das Original benötigt zusätzlich ein .NET-10-SDK.

```powershell
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '<Originalquellen>' -OriginalDotnet '<dotnet.exe des 10er SDK>'
```

Der Test prüft die Revision und führt das Protokoll zwischen getrennten
Prozessen mit künstlichem Reader aus. Zusätzlich lädt das Original die
generierten Projekte, ohne deren Aufgabensequenzen auf Karten auszuführen.
Die sechs Erkennungsfälle umfassen ein leeres Feld, je eine EV1- und EV2-Antwort,
einen unbekannten Typ, zwei Kennungen in einem Chipbaum und eine fehlende
Voraussetzung für die Readerabfrage. Der Test prüft auch, dass eine
mehrdeutige Antwort keine UID für die Anzeige liefert.
In sechs weiteren Fällen führt der Test die einzelnen Aufgaben an einem
rein künstlichen Reader aus. Der originale Schlüsselanbieter erhält die
Anfragen über einen Testkanal im selben Prozess. Der Schalter
`-TaskCommandsOnly` beschränkt den Lauf auf diesen Teil. Den Nachweis
für die vollständige Schnittstelle liefert nur der ungekürzte Lauf.
Die aktuelle Installation und deren Erweiterungen bleiben unberührt.

Für den Vergleich mit den ausgelieferten Bibliotheken den sauberen
Quellstand `eb690a475e074da03da4d668ac352ecebdac5749`, das
[veröffentlichte Setup 2.3.0](https://github.com/c3rebro/RFiDGear/releases/tag/v2.3.0)
und WiX 3.14.1 bereitstellen. Die Platzhalter durch lokale Pfade ersetzen.

```powershell
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '<Originalquellen>' -OriginalDotnet '<dotnet.exe des 10er SDK>' -PublishedBundle '<RFiDGearBundleSetup.exe>' -DarkExe '<WiX-3.14.1-bin>/dark.exe'
```

Dieser Lauf vergleicht Bundle, MSI und beide Dateibestände. Im temporären
Testverzeichnis verwendet er vier Originalbibliotheken aus dem Setup. Ein
eigener Test prüft die geladenen Dateien anhand ihrer SHA-256-Werte.
Alle übrigen Abhängigkeiten kommen aus dem Testbuild. Die Option
`-TaskCommandsOnly` ist für diesen Lauf gesperrt. Die [Ergebnisse und
Grenzen](design/RFIDGEAR-230-2026-12-28.md) gelten für die geprüfte Ausgabe.

Für eine gezielte Wiederholung der drei Kartenstände mit je einer oder
zwei Zielanwendungen und der 23 Abbruchfälle an den letzten Befehl
`-CodingFlowOnly` anhängen.
Der Lauf umfasst zusätzlich den Vergleich der vier geladenen Bibliotheken.
Jeder Fall verwendet ein neues Testprojekt, eine kurzlebige signierte
Schlüsselbibliothek und einen simulierten Reader. Die [Prüfmatrix](design/RFIDGEAR-KODIERLAEUFE-2026-12-28.md)
nennt den erwarteten Stopp je Fehlerfall. Für einen neuen Gesamtstand den
ungekürzten Lauf einmal ausführen. Er enthält bereits alle 29 Fälle.
Im vollständigen Durchlauf kommen 45 Originaltests zu Erweiterungen und
Oberfläche sowie 199 zur Readerauswahl, Kartenart und Dateiprüfung hinzu.
Die getrennten Ergebnisse stehen in `extensions.trx` und `readers.trx`.
Sie ersetzen keine [Hardwareabnahme](design/RFIDGEAR-READER-1.0.md).

Für den Nachweis die letzte PASS-Zeile und die zugehörigen TRX-Dateien
lokal aufbewahren. Die Zeile enthält die SHA-256-Werte des Studio-Testclients,
der RFiDGear-Hauptbibliothek, der drei gemeinsamen Studio-Bibliotheken und
der ausgeführten Testprotokolle. `-Verbose` zeigt den temporären Ordner.
Die kompilierten Testdateien werden nach dem Lauf entfernt. Keine lokalen
Pfade oder vollständigen Testprotokolle veröffentlichen.

Die [Installerprobe](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md#installer)
erzeugt nur ein gegen Installation gesperrtes Prüfmuster.

## Externe Dialogprüfung

In der freigegebenen Windows-Testumgebung mit sichtbarem Desktop und
PowerShell 7 im Studio-Repository ausführen. Die normalen Anwendungen zuerst
schließen. Das Projekt muss bereits wiederhergestellt sein, beispielsweise
durch `./Test-CI.ps1`. Der zweite Befehl bedient echte Dialoge der
synthetischen Testanwendung.

```powershell
./tools/Build-DialogTests.ps1
./tools/Invoke-Checks.ps1 -Suite AppDialogs -Executable ./artifacts/dialog-test-build/SieEncode.DialogTests.exe
```

Die Dialogvariante hat eigene Build- und Zwischenverzeichnisse unter
`bin/DialogTests` und `obj/DialogTests`. Das Skript vergleicht vor und nach
dem Bau die SHA-256-Werte einer vorhandenen regulären Studio-EXE und -DLL.
Die erzeugte Testanwendung wird getrennt von einem Installer verwendet.

Für die neue Teamverwaltung wechselt der Runner zwischen **Gruppen**,
**Personen und Geräte** und **Vollmachten**. Er sucht die Person und ihr
zweites Gerät nach Namen und prüft den Entzug anhand des gespeicherten
Standes. Die Ergebnisse stehen im [Prüfbericht](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md). Das
[Bedienprotokoll](design/TEAMVERWALTUNG-ABNAHME-1.0.md) beschreibt die
zusätzlichen Schritte für getrennte Konten und das erstmalige Erteilen
einer Vollmacht.

### Frühere Fassung vom 17.11.2026

Der separate Testbuild verwendet ausschließlich synthetische Identitäten und eine eigene Bibliothek. Der Lauf `20261117-221516-06c52093` bestätigte Projektkopie einschließlich Neustart, unveränderte Quelle, Mitgliedsentzug und gezielte Deaktivierung des zweiten Geräts. Der Delegationstest erreichte den Exportdialog. Gesamtstatus dieses Laufs war FAILED, weil die erwartete Exportdatei fehlte. Der JSON-Bericht jedes Laufs weist abgeschlossene Teilschritte einzeln aus. Die Prüfung verwendet ein Windows-Konto und eine vorbereitete Vollmacht.

Abschlusslauf 20261117-221739-4c0b711c: Alle drei Dialogtests bestanden, einschließlich signiertem Export, Entzug der Vollmacht und leerem Bearbeitungsumfang nach Neustart.
