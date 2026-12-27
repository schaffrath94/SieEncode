# RFiDGear separat betreiben · Kartenfreigabe vom 27.12.2026 (MEZ)

**Fortsetzung am selben Tag**

Der [Prüfbericht zu UID, Wiederauflage und Prozessbindung](RFIDGEAR-UID-PRUEFUNG-2026-12-27.md)
beschreibt die weiterentwickelten Prüfprojekte. Die folgenden 42 Fälle
und Prüfsummen gehören zum früheren Stand `2cd8e51`.

**Die Freigabe einer einzelnen Karte wurde für einen bekannten Aufbau im
Softwarelabor geprüft.** Der Studio-Testclient verwendet die Bridge des Originals
und eine verschlüsselte, eigens erzeugte Schlüsselbibliothek. Er erkennt eine
abweichende Datei und sperrt die nächste Schlüsselanfrage, sobald ein lokaler
Gruppenentzug wirksam ist.

**Für den Kollegentest bleibt SieEncode.Runtime aktiv.** Die öffentliche
Diagnose für eine separat installierte Originalversion verwendet nur
`hello` und `getStatus`. Die folgenden Tests starten keine installierte
Anwendung. Sie belegen weder eine Hardwareabnahme noch die Freigabe zur
Weitergabe. Es wurde kein Installationspaket erzeugt.

## Die sieben neuen Abläufe

Der [Studio-Testclient](../../tests/RFiDGear.Builder.Tests/OfficialBridgeApprovalLab.cs) läuft unter .NET 8.
Der [Gegenpart](../../tests/OfficialBridge.Interop/SieEncodeOriginalApprovalTests.cs) verwendet unter .NET 10 die originale
Bridge, die automatische Steuerung des Hauptfensters und die
Aufgabenausführung des Originals. Beide Prozesse kommunizieren über eine
eigene Named Pipe. Der Testcode liest die Zuordnung zum Fensterlauf über
`_windowRuns` per Reflection aus. Der Test übernimmt den einmalig
zugelassenen Auftrag aus dem simulierten Fenster und leitet ihn
an die [geprüfte Ausführung](../../tests/OfficialBridge.Interop/SieEncodeOriginalRunTests.cs) weiter.
Der Reader, die Karte und der Takt des Hauptfensters sind simuliert.
Die Freigabefrist läuft in Echtzeit.

| Testfall | Erwartetes und beobachtetes Verhalten |
| --- | --- |
| `auto-library` | Alle drei Aufgaben stimmen mit dem erwarteten Projekt überein. Studio ordnet das Ergebnis genau dieser Freigabe zu. |
| `auto-different` | Eine andere Größe der bekannten Datei ergibt eine Abweichung. |
| `auto-swapped` | Die simulierte Karte wechselt nach der Freigabe. Die Originalausführung stoppt vor der Verzeichnisabfrage. Keine Schlüsselanfrage, kein bestätigter Befund. |
| `auto-revoked-before-approval` | Studio übernimmt vor der Freigabe eine signierte Änderung der Gruppenmitgliedschaft. Es schreibt keinen Freigabebeleg und startet keinen Auftrag. |
| `auto-revoked` | Nach der ersten beantworteten Schlüsselanfrage übernimmt Studio die Änderung. Die nächste Anfrage wird abgelehnt. Die Dateieinstellungen werden nicht gelesen. |
| `auto-expired` | Der Client wartet die 15 Sekunden ab. Der Host meldet `expired`. Kein Auftrag startet. |
| `auto-disconnect` | Der Client trennt die Verbindung während der offenen Entscheidung. Der Host beendet den Modus ohne Auftrag. |

Der Test unterscheidet den ersten Kartenkontakt von der Ausführung der drei
Aufgaben. Die Präsenzprüfung liest die Kennung. Ohne Freigabe startet keine
der drei Aufgaben `ReadAppSettings`, `CheckAppKeyCount`
und `CheckFileSettings`. Es gibt keinen Schreibauftrag.

## Wie Studio die Zuordnung prüft

1. Die [Sitzung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeProtocol.cs) muss die vier benötigten Ereignisse
   unterstützen. Der Client verlangt eine neue, an seine Verbindung gebundene
   Betriebsart mit Freigabe je Karte und Stopp bei Verbindungsverlust.
2. Nach `cardPresented` liest er den Status erneut. Die
   [Freigabeprüfung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeCardApproval.cs) vergleicht Instanz, Sitzung,
   Ereignisfolge, Präsenz-ID, UID, Typ, Projektpfad, Revision, Zahl der Aufgaben
   und Ergebniszähler. Der Client prüft die Projektdatei per SHA-256 und die
   Frist vor und nach der Berechtigungsprüfung. Vor `approveCard` schreibt
   er den lokalen Beleg ohne Schlüsselwerte.
3. Eine Schlüsselanfrage kann vor der Antwort auf `approveCard` eintreffen.
   Der Client hält höchstens eine zurück. Erst die Antwort für dieselbe Präsenz
   **und** `cardPresentationEnded` mit `approved` und Lauf-ID erlauben die
   Prüfung. Für `source=autoMode` trägt der Rückruf die Lauf-ID. Die Bindung
   an Präsenz und Revision kommt aus den vorherigen Schritten. Studio verwirft
   fehlende, fremde oder doppelte Zuordnungen.
4. Die [Prüfung jeder Anfrage](../../src/RFiDGear.Builder.Runtime/OfficialBridgeCheckRun.cs) gleicht Aufgabe,
   Karte, Anwendung, Schlüsselnummer, Referenz, Algorithmus, Slot und Zweck ab.
   Die [Testbibliothek](../../tests/RFiDGear.Builder.Tests/OfficialBridgeVaultLab.cs) prüft den gültigen lokalen Stand
   erneut. Eine Ablehnung sperrt weitere Freigaben für diesen Lauf.
5. Die [Auswertung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeReadback.cs) verlangt einen lückenlosen
   Ergebniszähler und denselben Ergebnisdatensatz im Ereignis und im
   Ergebnisprotokoll. Sie vergleicht den JSON-Text strikt. Eine andere
   Reihenfolge der Felder kann deshalb eine Bestätigung verhindern. Nach einem
   Kartenwechsel meldet der Host erst das Ergebnis, dann den Abbruch. Auch
   eine solche Stoppmeldung vor der Auswertung verhindert eine Bestätigung.

**Grenzen der Schlüsselübergabe.** Die Bibliothek nutzt temporäre
Identitäten und einen Testschutz für den lokalen Vertrauensspeicher.
Der Gruppenentzug wirkt auf einem Offline-Rechner erst nach Übernahme
der aktualisierten Richtlinie. Bereits übergebene Werte kann Studio nicht
zurückrufen. Der Host erhält freigegebene Schlüssel in nutzbarer Form.
Base64 bietet keinen Geheimnisschutz. Der Client löscht die kontrollierten
Antwortpuffer. Eine vollständige Löschung aller Kopien in beiden Prozessen
ist nicht nachgewiesen. Für produktive Schlüssel gibt es keinen solchen Aufruf in Studio.

## Geprüfte Stände und Reproduktion

Der [Studio-Quellstand 2cd8e51](https://github.com/schaffrath94/SieEncode/commit/2cd8e513a4a4b4ce57b6dec6ed384c342db70e77)
ergänzt die [35 bisherigen Fälle](RFIDGEAR-LESELAUF-2026-12-26.md) um
die sieben Abläufe des Studio-Testclients. Die Ergebnisdateien enthalten auf allen
drei Ständen dieselben 42 Testnamen, ohne Auslassungen.

| Originalbasis | Gemeinsame Softwaretests | SHA-256 der lokalen `RFiDGear.dll` |
| --- | ---: | --- |
| [v2.1.1](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) | 42/42 | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| [master · f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) | 42/42 | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |
| Lokaler Versuch mit #481 bis #484 | 42/42 | `57BE11C638F208204675D8F9C2418A2CABB2270C9E1F379CC9875413E88D36B2` |

Für alle drei Läufe hat die Datei `RFiDGear.Builder.Tests.dll` die
SHA-256-Prüfsumme `329106C83F4D2B53793474183E712835AA1EC29A1CBEF4872705FC9580FA4B77`.
Die Quellrevision der drei Studio-Bibliotheken stimmt mit dem Testclient
überein. Nach einer wiederholten Kopie von `RFiDGear.Builder.Core.dll`
beim v2.1.1-Build wurden die Dateien von Core, RfPrj und Runtime im
Testverzeichnis per SHA-256 mit den jeweiligen Projekt-Builds abgeglichen.
Die Prüfsummen stimmten für alle drei Dateien überein.
Die Prüfsummen beschreiben diese lokalen Softwaretests. Sie gelten für
keinen Installer.

**Die zwei unveränderten Originalstände nachprüfen.** Windows, PowerShell
ab 7.4, SDK 8 für Studio und SDK 10 für das Original verwenden. Im
[Prüfskript](../../tools/Test-OfficialBridgeInterop.ps1) ist nur eine separate, saubere Arbeitskopie
auf einer der beiden geprüften Revisionen zulässig. Bei getrennten SDKs
den Pfad zu `dotnet.exe` des SDK 10 über `-OriginalDotnet` angeben.

```powershell
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '..\RFiDGear-Lab' -Verbose
```

Das Skript prüft die sieben neuen Fälle einzeln. Es prüft außerdem die
Gesamtzahl, eindeutige Testnamen und das Ergebnis jedes Falls. `interop.trx` im temporären Verzeichnis enthält
lokale Pfade und bleibt außerhalb des Repositorys. Im Originalbuild gibt
es unter anderem die SDK-Warnung `NETSDK1206` für die Laufzeitkennungen
von `LibLogicalAccessNetCE.Native`. Die simulierten Tests prüfen diese
native Readerbibliothek nicht.

**Separater Versuch zu 2.3.0.** In einer eigenen Testkopie auf
`f70eaa9` wurden die Änderungen der folgenden Stände in der angegebenen
Reihenfolge mit `git apply --index` kombiniert. Der Git-Baum war vor und
nach den Tests `555ca71ea3603bffe1acc326c77095fd424ba8f3`. Der
Versuch erweitert die Liste der freigegebenen Quellstände im Skript nicht.

- [#481](https://github.com/c3rebro/RFiDGear/pull/481) · [`cf8bbb800a541fb8645c984fa4e23a5d64298c03`](https://github.com/c3rebro/RFiDGear/tree/cf8bbb800a541fb8645c984fa4e23a5d64298c03)
- [#482](https://github.com/c3rebro/RFiDGear/pull/482) · [`85c8253b1055baf9958f969d93ada2756e482fbf`](https://github.com/c3rebro/RFiDGear/tree/85c8253b1055baf9958f969d93ada2756e482fbf)
- [#483](https://github.com/c3rebro/RFiDGear/pull/483) · [`afa266f7fc354b1fc0908d4d1ad9cd165044e3d4`](https://github.com/c3rebro/RFiDGear/tree/afa266f7fc354b1fc0908d4d1ad9cd165044e3d4)
- [#484](https://github.com/c3rebro/RFiDGear/pull/484) · [`b86839b274cd51f60af9b79167a8c122351fc88c`](https://github.com/c3rebro/RFiDGear/tree/b86839b274cd51f60af9b79167a8c122351fc88c)

Die zusätzliche Prüfung des Entwurfs bestand 51 von 51 Originaltests
zu Dialogen (15), ViewModelLocator (10), Hinweisen zu Drittkomponenten
(15), Release-Manifest (9) und Versions-Tags (2). Assembly- und
Dateiversion der getesteten DLL sind `2.3.0.0`. Das Feld
`ProductVersion` enthält im lokalen Testbuild `1.0.0+f70eaa9…`.
Die Bridge prüft die angebotenen Fähigkeiten. Eine Produktversionsangabe
allein belegt weder den genauen Quellstand noch die benötigten Funktionen.

**Studio.** [Test-CI.ps1](../../Test-CI.ps1) bestand mit 96 von 96
Tests, darunter acht Bridge-Prüfungen. Fünf Builds meldeten jeweils null
Warnungen und Fehler. Die 13 Bibliotheksphasen liefen unter einem
Windows-Profil. Der lokale HTTPS-Test lief ohne SieTask und ohne Hardware.
Die Verteilungshinweise bestanden die Positivprobe und acht Negativfälle,
die Paketeingaben 25 Negativfälle.

## Was für RFiDGear 2.3.0 noch fehlt

Wir haben um [beide Inventurfunktionen möglichst vor 2.3.0 und eine
Rückmeldung bei Zeitproblemen](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8106406891)
gebeten. Die [Anforderungen in #232](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8104752619)
betreffen **unbekannte** Kartenaufbauten. Der Versionsentwurf allein liefert
diese Funktionen nicht.

| Nächste Prüfung am Original | Voraussetzung für einen verwertbaren Befund |
| --- | --- |
| Sichtbare Anwendungen | Die Liste enthält die gelesenen AIDs und einen Gesamtstatus. Nur eine vollständige leere Liste gilt als leer. Unbekannter freier Speicher bleibt vom Zahlenwert null unterscheidbar. Lesbare PICC-Einstellungen bleiben erhalten. |
| Dateien einer gewählten Anwendung | Nach autorisierter Anmeldung sind Dateinummern, Status je Datei und die verfügbaren Metadaten erkennbar. Ein gesperrter Eintrag löscht keine verwertbaren Teilergebnisse. |
| Kartenwechsel, Abbruch oder Verbindungsverlust | Der Befund gehört eindeutig zu Karte und Lauf. Unterbrochene Listen gelten niemals als vollständig. Die Inventur erfordert keine Ausgabe von Schlüsselwerten oder Dateiinhalten. |

Für die Entscheidung über einen Wechsel fehlen außerdem die Prüfung der
tatsächlich veröffentlichten Version, die [Nachweise zur Weitergabe](RFIDGEAR-RECHTE-2026-12-26.md)
einschließlich der [Rückfrage zum Wrapper](https://github.com/liblogicalaccess/liblogicalaccess-swig/issues/5),
ein getrennter Windows-Benutzertest und die Abnahme mit Reader und
freigegebener Testkarte. Die bisherigen Ergebnisse zur [installierten
v2.1.1](RFIDGEAR-LESELAUF-2026-12-26.md) beschränken sich auf den Status
bei abgezogenem Reader.
