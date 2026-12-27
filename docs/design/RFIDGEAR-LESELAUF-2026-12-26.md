# RFiDGear separat betreiben · Leselauf vom 26.12.2026 (UTC)

**Fortsetzung vom 27.12.2026 (MEZ)**

Der [Test der Freigabe je Karte](RFIDGEAR-KARTENFREIGABE-2026-12-27.md)
ergänzt die folgenden 35 Fälle um sieben weitere. Die unten aufgeführten
Zahlen, Prüfsummen und offenen Punkte beziehen sich auf den damaligen Stand.

**Ein bekannter Kartenaufbau lässt sich im Softwarelabor durchgängig prüfen.**
Der Studio-Testclient übergibt ein selbst erzeugtes Projekt an das Original,
antwortet auf dessen Schlüsselanfragen und bewertet die Ergebnisse je Aufgabe.
Die Prüfung erkennt auch eine einzelne abweichende Dateigröße.

**Entscheidung für den Kollegentest.** Die bisherige SieEncode.Runtime bleibt
aktiv. Die öffentliche Studio-CLI liest bei einer ausgewählten Originalinstallation
nur `hello` und `getStatus`. Projektübergabe und Schlüsselbereitstellung gibt
es ausschließlich in einem isolierten Test mit synthetischen Daten.
Die vorhandene Anwendung wechselt die Engine nicht automatisch.

| Prüfstand | Gemeinsame Tests | Zusätzliche Originaltests zur Kartenfreigabe |
| --- | ---: | ---: |
| [v2.1.1](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) | 35/35 | 18/18 |
| [master · f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) | 35/35 | 18/18 |

Die beiden Ergebnisdateien der gemeinsamen Tests enthalten genau dieselben
35 eindeutigen Fälle. Es gab keine Fehler oder übersprungenen Tests.
Zu den [24 bisherigen Fällen](RFIDGEAR-ENTKOPPLUNG-2026-12-26.md) kommen
neun durchgängige Einzelaufträge und zwei Kontrollen der Kartenfreigabe.
Die 18 zusätzlichen Fälle je Stand stammen aus `BridgeAutoModeRealHostTests`
und den drei `ExpectedCardUid_`-Tests in `TaskExecutionServiceTests`.
Sie prüfen die Freigabe und den Ausführungsdienst des Originals mit
Testkomponenten. Sie belegen keinen vollständigen Studio-Automatiklauf.

## Neun durchgängige Fälle je Originalstand

Der [Testclient](../../tests/RFiDGear.Builder.Tests/OfficialBridgeLab.cs)
läuft als eigener .NET-8-Prozess und verbindet sich über eine einmalige
lokale Pipe mit dem [Original-Testhost](../../tests/OfficialBridge.Interop/SieEncodeOriginalRunTests.cs)
unter .NET 10. Projektlader, Schlüsselanbieter der Bridge, Ausführungsdienst
und Journal stammen aus dem Original. `KeyRecordingReader` simuliert die
Karte und protokolliert Methodenaufrufe für die Tests. Die Prüfschleife
erlaubt höchstens einen Start mit `ReadAppSettings`, `CheckAppKeyCount`
und `CheckFileSettings` in genau dieser Reihenfolge.

| Fall | Geprüftes Verhalten |
| --- | --- |
| `match` | Alle Aufgaben erfolgreich. Typ, Größe, Kommunikationsmodus und vier Zugriffsrechte der Datei stimmen einzeln mit dem Prüfplan überein. |
| `different` | Der Reader meldet 80 statt 79 Byte. Studio erkennt die Abweichung im strukturierten Vergleich. |
| `denied` | Der Anbieter lehnt die Anfragen ab. Das Ergebnis enthält `KeyUnavailable`, keine geschützte Aufgabenabfrage. |
| `swapped` | Die UID wechselt zwischen Scan und Ausführung. Keine Schlüsselfreigabe, keine Bestätigung der Prüfung. Die Verzeichnisabfrage erfolgt trotzdem. |
| `revision` | Die erwartete Revision ist falsch. Der Host meldet `projectMismatch` und `neverStarted`. Kein Ausführungsstart und keine Verzeichnisabfrage. |
| `library` | Eigens erzeugte, verschlüsselte Testbibliothek mit signierter Gruppenregel und separatem Recovery-Zertifikat. Die Anwendung und ihre Dateieinstellungen werden mit dem zugeordneten Testschlüssel geprüft. |
| `revoked` | Nach der ersten geschützten Abfrage übernimmt der Testclient eine signierte neue Gruppenrevision ohne das Mitglied. Er verweigert die nächste Schlüsselanfrage. Die Dateieinstellungen werden nicht mehr abgerufen. |
| `reconnect` | Der Client verwirft die erste Antwort und verbindet sich neu. Er holt das Ergebnis mit der gespeicherten Auftrags-ID beim selben Dienst ab. Keine zweite Ausführung oder weitere Schlüsselanfrage. |
| `interrupted` | Die Pipe endet bei offener Schlüsselanfrage. Ein neuer Client findet den fehlgeschlagenen Lauf mit `KeyUnavailable`. Nach Neuaufbau des Bridge-Dienstes aus demselben Journal sieht ein dritter Client `completed` ohne Detailergebnis. In Summe genau ein Ausführungsstart. |

Beim letzten Fall wurden wirklich neue Studio-Testprozesse gestartet.
Der Bridge-Dienst wurde im .NET-10-Testprozess neu erzeugt. Ein Absturz
des ganzen Windows-Hosts oder ein Stromausfall war nicht Teil des Tests.
Das [Originaljournal](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Services/ExternalControl/RunSupervisor.cs#L328-L338)
kann den Abschluss ohne Aufgabenergebnisse melden. Studio muss dann die
Prüfung offenlassen. Auch `unknown` und `interruptedByRestart` rechtfertigen
weder eine Erfolgsmeldung noch einen automatischen Neustart.

## Welche Daten die Prüfung bindet

- Der [Prüfplan](../../src/RFiDGear.Builder.RfPrj/OfficialBridgeProject.cs)
  hält die ursprünglichen Vergleichswerte fest. Der Testclient vergleicht die
  erneut geladene Datei mit dem erzeugten Projekt, hält die Datei gegen
  Änderungen geöffnet und prüft ihren SHA-256-Wert. Das Projekt enthält
  anonyme Verweise auf den Anbieter `bridge-client`.
- Die [Auftragsprüfung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeCheckRun.cs)
  verlangt eine betriebsbereite Instanz, ihre tatsächlichen Fähigkeiten,
  das erwartete Projekt, genau eine passende Karte und `ownRunsOnly`.
  Vor `startRun` schreibt der Testclient Auftrags-ID, Instanz, Revision und
  Dateiprüfsumme auf den Datenträger. Ein fehlender oder doppelter Startbeleg
  sperrt die Schlüsselbereitstellung.
- Jede Anfrage muss zu Verbindung, Lauf, Auftrag, Projektstand, UID, Aufgabe,
  Anwendung, Schlüsselnummer, Referenz, Algorithmus, Slot und Zweck passen.
  Die Reihenfolge ist fest. Eine abgelehnte Anfrage beendet die Freigabe.
  Eine neue Verbindung darf nur noch das Ergebnis abrufen.
- Die [Auswertung](../../src/RFiDGear.Builder.Runtime/OfficialBridgeReadback.cs)
  prüft Abschluss, Fehlerzahl, alle Aufgaben und die einzelnen numerischen
  Vergleichswerte. Ein fehlender, widersprüchlicher oder unvollständiger
  Nachweis ergibt keine Übereinstimmung.

Die [Testbibliothek](../../tests/RFiDGear.Builder.Tests/OfficialBridgeVaultLab.cs)
verwendet den regulären Bibliotheks- und Projektcode mit temporären Identitäten
und einem Testschutz für den lokalen Vertrauensspeicher. Die neue Regel wirkt
erst nach lokaler Übernahme. Ein abgetrennter Rechner mit einer alten Kopie
erfährt dadurch noch keinen Entzug.

Die Original-Bridge benötigt die aufgelösten Schlüsselbytes. Bei einer
positiven Anfrage erhält der Host den Testschlüssel in nutzbarer Form.
Base64 im Protokoll ist eine Kodierung. Projektdatei und Auftragsbeleg
enthalten keine Schlüsselwerte. Die Testanwendung löscht die von ihr
kontrollierten Antwortpuffer. Eine garantierte Löschung aller Kopien im
Speicher beider Prozesse wurde nicht nachgewiesen.

## Der erste Kartenkontakt

Im [Einzelauftrag](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/ExtensionHost/TaskExecHostImpl.cs#L125-L152)
fehlt die erwartete UID am Anfang der Ausführung. Das Original ruft
[vor den Aufgaben das DESFire-Verzeichnis ab](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Services/TaskExecution/TaskExecutionService.cs#L686-L710).
Der simulierte Reader sah diesen Aufruf auch bei Kartenwechsel oder
verweigerter Schlüsselfreigabe genau einmal. Der
[LibLogicalAccess-Anbieter](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/ReaderProviders/LibLogicalAccessProvider.cs#L972-L1040)
kann bei gesperrtem freien Zugriff bereits eine Anmeldung versuchen.
Ein realer Anmeldeversuch wurde hier nicht gemessen.

Bei **Freigabe je Karte** übergibt das
[Originalfenster](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/ViewModels/MainWindowViewModel.cs#L1935-L1949)
die erwartete UID an die Ausführung. Die Originaltests bestätigen bei
abweichender UID einen Abbruch nach dem öffentlichen Lesen und vor dem
DESFire-Verzeichnis.

### Zwei zusätzliche Kontrollen mit einem Studio-Prüfprojekt

Für diese beiden Fälle nutzt der Test den Bridge-Client des Originals,
dessen Fenstermodell mit Testdiensten und eine simulierte DESFire-Karte.
Der Client startet die Automatik mit `requireApproval` und `stopOnDisconnect`.
Er prüft die gemeldete UID, Kartenpräsenz, Revision und Frist. Die Freigabe
bezieht sich auf genau diese Präsenz und Revision. Der Test übernimmt
den zugelassenen Auftrag am Übergang vom Fenstermodell an den
Ausführungsdienst und reicht ihn unverändert an die echte Ausführung
mit simuliertem Reader weiter. Es ist kein Schlüsselanbieter angemeldet.

| Karte beim öffentlichen Lesen innerhalb der Ausführung | Beobachtung |
| --- | --- |
| Gewechselt, obwohl zuvor freigegeben | Genau ein öffentliches Lesen. Abbruch mit `ApprovedCardChangedException`, keine Verzeichnisabfrage, keine geschützte Aufgabenabfrage. |
| Dieselbe Karte | Genau ein öffentliches Lesen und eine Verzeichnisabfrage. Der fehlende Schlüssel führt zu `KeyUnavailable`. |

In beiden Fällen gehörte das Ergebnis zur freigegebenen Präsenz, Revision
und Lauf-ID. Eine erteilte Kartenfreigabe allein ist kein Prüfungserfolg.
Die Anbindung der Automatik an den Studio-Client unter .NET 8 bleibt offen.

Eine Freigabe über dieselbe Verbindung kann für `ownRunsOnly` als eigener
Automatiklauf gelten. Die [Auftragsherkunft](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Services/ExternalControl/RunOrigin.cs#L96-L115)
enthält bei `autoMode` jedoch keine `requestId` und keine `projectRevision`
wie beim Einzelauftrag. Die Schlüsselprüfung für `startRun` lehnt diesen
Fall ab. Vor einer Automatik mit Bibliothekszugriff muss Studio zusätzlich
die Kartenpräsenz, Revision, Frist, bestätigte Lauf-ID und Sitzung
zusammenführen. Bis dahin bleibt diese Freigabe gesperrt.

## Prüfung wiederholen

Windows, PowerShell ab 7.4, SDK 8 für Studio, SDK 10 für das Original
und eine saubere separate Arbeitskopie auf genau einem der beiden
Quellstände verwenden. Die 35 Fälle sind unabhängig von der Installation.

```powershell
# Stand 5e9a1fe für die damaligen 35 Fälle
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '..\RFiDGear-Lab' -Verbose
```

Das [Skript](../../tools/Test-OfficialBridgeInterop.ps1) kontrolliert den
Quellstand, die Zahl der Ergebnisse, die neun durchgängigen Fälle und die
zwei Kontrollen der Kartenfreigabe.
Es meldet die beiden Assembly-Prüfsummen und den temporären Ergebnisordner.
Die lokale `interop.trx` kann Pfade enthalten und bleibt privat.

| Prüfdatei im Labor | SHA-256 |
| --- | --- |
| [Studio-Testclient](https://github.com/schaffrath94/SieEncode/commit/5e9a1fefacbb6b152b80277a49c4478dcf99b5cc) in beiden Läufen | `7714087FCBDA9B2FC0E37EBFC5B4AD361F29320DF6A62B2397C31045712FE460` |
| Original `RFiDGear.dll` aus dem v2.1.1-Testbuild | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| Original `RFiDGear.dll` aus dem master-Testbuild | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |

Das Original wurde für die Softwaretests lokal gebaut. Der Build meldete
unter anderem eine SDK-Warnung zu den Laufzeitkennungen von
`LibLogicalAccessNetCE.Native`. Eine Prüfung der nativen Readerbibliothek
mit echter Hardware steht aus.

## Gegenprobe mit der installierten Originalversion

Die [CLI aus Studio](https://github.com/schaffrath94/SieEncode/commit/1284c02a0129eb4ef11e62b2cce28ea6a794b862)
hat die regulär installierte Version **2.1.1.0** erreicht. Der Bediener
startete den Host mit `EXTERNALCONTROL=1` für diese eine Sitzung, ohne
Projekt und mit abgezogenem Reader. Die [Statusprüfung](RFIDGEAR-ENTKOPPLUNG-2026-12-26.md)
lieferte Exitcode 0. Die Pipe gehörte zum ausgewählten Prozess und die
drei von Studio ermittelten Dateiprüfsummen stimmten mit der unabhängigen
Messung überein. Der Host war erreichbar, fertig gestartet, im Leerlauf
und meldete die geforderten Fähigkeiten für Einzelaufträge und
Kartenfreigabe. Die Statusantwort war aktuell. Es gab keinen Scan,
keine Projektübergabe und keine Schlüsselanfrage an diese Installation.

Das [veröffentlichte Originalpaket](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1)
hatte als vollständiger Download denselben SHA-256-Wert wie das GitHub-Asset.
Mit WiX 3.14 wurden Bundle und x64-MSI in einen temporären Ordner
entpackt, ohne Setup oder MSI-Aktionen auszuführen. Beim Vergleich nach
relativem Installationspfad stimmten **146 von 146** Dateien der
Programminstallation und **16 von 16** Dateien im Erweiterungsordner mit
dem x64-MSI überein. Erfasst wurden `.exe`, `.dll`, `.deps.json` und
`.runtimeconfig.json` aus dem MSI. Das ist keine Prüfung aller lokalen
Dateien, fremder Erweiterungen oder der tatsächlich geladenen Module.

| Datei | SHA-256 |
| --- | --- |
| `RFiDGearBundleSetup.exe`, 387738952 Byte | `9BE92BBA9AF2B2C228CAA7229FBBDC90B9A83881D01679E8C3101285A3D495F7` |
| `RFiDGear_Setup_x64.msi` im Bundle | `30F290236A32DB544C45F33575C78F9F3B12DC93B2C5D66369E8D43C7730F657` |
| `RFiDGear.exe` im installierten Programmverzeichnis | `3C37D9290C1E31C3F9544A856C847A8C187546DB0754F86A817F899D44C7C571` |
| `RFiDGear.dll` im installierten Programmverzeichnis | `B6670EF908FCBF0B4F0A5180C12498EF021AC6E6FEE060A1AD249C0DAB9DB83B` |
| `RFiDGear.Bridge.Contracts.dll` im installierten Programmverzeichnis | `F4D92234480DC7054F5785D418F1DA37F3840850F6D5C913E096EBD9B7A9AD86` |
| `RFiDGear.Builder.Cli.dll` für den Statustest | `19A9CB49EE1F1DA99EA59FE009E734D19E5DF847E55DDEA10D9DD427DB9E1903` |

**Offener Vertrauensnachweis.** Auf dem Prüfplatz meldete
`Get-AuthenticodeSignature` für das vollständige Setup eine Signatur mit
nicht vertrauenswürdigem Stammzertifikat (`UnknownError`), für die
installierte `RFiDGear.exe` den Status `NotSigned`. Der Dateivergleich
bestätigt die Übereinstimmung mit dem veröffentlichten Paket.
Die Vertrauensstellung blieb unverändert. Vor einer produktiven
Schlüsselfreigabe brauchen wir eine geprüfte Herkunft und einen
freigegebenen Dateistand. Die [offenen Weitergabefragen](RFIDGEAR-RECHTE-2026-12-26.md)
bleiben davon unabhängig.

Bei älteren Installationen wie [v2.0.10.0](https://github.com/c3rebro/RFiDGear/tree/1045f70ac64d0a049dfcd82f8b61b627faa22ea6)
fehlt die Bridge-Bibliothek. Die CLI nennt bei unvollständiger Installation
die betreffende DLL und beendet die Prüfung ohne Verbindung. In diesem
Fall eine vollständige Originalversion mit Bridge-Unterstützung wählen.

## Studio-Regression

`Test-CI.ps1` bestand mit 93 von 93 Tests, 13 lokalen Bibliotheksphasen
unter einem Windows-Profil und dem HTTPS-Labor ohne SieTask. Die
Verteilungshinweise bestanden die Positivprobe und acht Negativfälle,
die Paketeingaben 25 Negativfälle. Nach der Erweiterung des Wiederanlaufs
und der Dateidiagnose bestanden die 93 Tests erneut. Beide abschließend
gebauten Studio-Projekte für CLI und Tests meldeten null Warnungen und
null Fehler. Fehlender Programmpfad und fehlende Bridge-DLL ergaben
jeweils Exitcode 1 ohne lokalen Pfad in der Fehlermeldung.

## Stand vor einer Umstellung

- Die [beiden Inventurfragen](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8104752619)
  zu sichtbaren Anwendungen und unbekannten Dateien wurden direkt im
  Originalprojekt gestellt. Eine unvollständige oder gesperrte Liste darf
  nie als leere Karte erscheinen.
- Aus dem Studio-Client muss als Nächstes eine Kartenpräsenz bis zur
  Ergebnisprüfung eindeutig zugeordnet werden, einschließlich verspäteter
  Freigabe und Trennung der Verbindung. Die 15-Sekunden-Frist bleibt mit
  dem vorgesehenen Reader und freigegebenem Testmedium zu bewerten.
- Ein Test mit zwei Windows-Profilen, Freigaben zur Weitergabe,
  Hardwareabnahme und produktive Umschaltung bleiben eigene Schritte.
  Die Softwaretests ersetzen keine dieser Freigaben.
