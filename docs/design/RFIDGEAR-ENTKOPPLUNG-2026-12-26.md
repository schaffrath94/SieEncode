# RFiDGear getrennt betreiben · Vergleich vom 26.12.2026

[Separat installiertes Original starten und prüfen](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md) ·
[UID, Wiederauflage und Prozessbindung](RFIDGEAR-UID-PRUEFUNG-2026-12-27.md) ·
[Erster Freigabelauf](RFIDGEAR-KARTENFREIGABE-2026-12-27.md)

**Die erste Verbindung mit dem Original ist belegt.** Ein Studio-Testclient
unter .NET 8 hat den Bridge-Server des Originals unter .NET 10 in einem zweiten
Prozess erreicht. Beide überprüften Quellstände lesen die neuen Prüfprojekte
ein. Zwei Ergebnisse fehlen über die Bridge für die heutige Transponderanalyse.
Das sind die Liste der sichtbaren Anwendungen einer Karte und die Dateiliste
einer Anwendung, deren Aufbau vorher unbekannt ist.

**Entscheidung für den Kollegentest.** Studio verwendet weiter die bisherige
SieEncode.Runtime. Nur der neue CLI-Befehl liest den Status einer separat
ausgewählten Instanz. Er startet keine Anwendung. Projektübergabe und
Schlüsselbereitstellung an die offizielle Installation bleiben deaktiviert.
Es gibt keinen automatischen Wechsel der Engine. Die hier beschriebenen
Tests haben keine echte Karte und keinen Hardware-Reader angesprochen.

**Fortsetzung.** Der [vollständige Leselauf im Labor](RFIDGEAR-LESELAUF-2026-12-26.md)
ergänzt neun Einzelaufträge, zwei Kontrollen der Freigabe je Karte und
den Statustest einer installierten Originalversion. Die folgenden 24 Fälle
und ihre Prüfsummen dokumentieren den ersten Zwischenstand.

## Vergleichsstände

| Stand | Geprüfte Grundlage |
| --- | --- |
| [Studio](https://github.com/schaffrath94/SieEncode/commit/72eabe33dc9c0abc2f151d8bb09e5bdce23f052d) | Neue Adapter und Tests auf Grundlage von [ebc752a](https://github.com/schaffrath94/SieEncode/commit/ebc752ae79535a3ddd7da090633cc60cbf9dc698) |
| SieEncode.Runtime | Eigene Änderungen zwischen der bereinigten Basis `8a649d9` und `a514a14`, mit RC15 als historischem Bezug |
| [Offizielle Veröffentlichung v2.1.1](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1) | [02ef5a2](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) vom 21.11.2026, aus den Quellen gebaut |
| [Aktueller Hauptzweig](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) | `f70eaa9` mit Versionsnummer 2.2.0.0. Zum Prüfzeitpunkt war v2.1.1 das neueste GitHub-Release. |

Der [Änderungsüberblick seit v2.1.1](RFIDGEAR-ORIGINAL-2026-12-26.md)
und die [offenen Herkunftsfragen](RFIDGEAR-RECHTE-2026-12-26.md) ergänzen den
Vergleich. Die Änderungen an den Quelltexten und Hinweisen in
[#481](https://github.com/c3rebro/RFiDGear/pull/481),
[#482](https://github.com/c3rebro/RFiDGear/pull/482) und
[#483](https://github.com/c3rebro/RFiDGear/pull/483) waren noch offen.
Die Tests belegen keine Freigabe zur Weitergabe einer bestimmten Installation.

## Was aus unseren Änderungen geworden ist

Der Vergleich umfasst die Laufzeitänderungen an Readern, Aufgaben,
Projektformat, Start, Auswertung und Oberfläche. Zu den vier geschlossenen
Beiträgen lässt sich die Übernahme der betreffenden Funktion im Verlauf bis
v2.1.1 nachverfolgen. Der Entwickler hat sie teils anders umgesetzt.

| Beitrag | Im Original vorhanden | Konsequenz für SieEncode |
| --- | --- | --- |
| [#205 · Schlüsselwechsel](https://github.com/c3rebro/RFiDGear/pull/205#issuecomment-6663575398) | `ef79fd49`, `e6787dcb` prüfen den neuen Schlüssel auf Anwendungs- und Kartenebene. [#211](https://github.com/c3rebro/RFiDGear/pull/211) trennt den aktuellen Zustand beim Wechsel von der Änderung der Einstellungen. | Den Wechsel unabhängig prüfen. Die lokalen Wiederholungen eines Änderungsbefehls nach unklarer Antwort bleiben außen vor. |
| [#206 · Dateieinstellungen](https://github.com/c3rebro/RFiDGear/pull/206#issuecomment-6724234065) | [#253](https://github.com/c3rebro/RFiDGear/pull/253) übernahm den Beitrag als `11dc2be` und ergänzte `CheckFileSettings` bis zum Merge `b64f3426`. Größe 0 gilt als Lesefehler. Die Größe von Standard- und Backup-Dateien lässt sich exakt prüfen. | Bei bekannten Dateien Typ, Größe, Kommunikationsmodus und vier Zugriffsrechte einzeln prüfen. Für Value- oder Record-Dateien ist dieser Weg ungeeignet. |
| [#208 · Abschlussstatus](https://github.com/c3rebro/RFiDGear/pull/208#issuecomment-6663949287) | `e6bc55af` unterscheidet Erfolg, beabsichtigt behandelte Fehler und Fehlschlag. Die aktuelle Auswertung berücksichtigt auch ausgeführte Folgeaufgaben und unzulässige Auslassungen. | `completedWithIntentionalFailures` getrennt auswerten. Ein behandelter Fehler reicht für die Abnahme eines Schreibvorgangs allein nicht aus. |
| [#210 · Löschen einer Anwendung](https://github.com/c3rebro/RFiDGear/pull/210#issuecomment-6664052365) | Das Original unterstützte bereits Schlüssel 0 der Zielanwendung. `3cd9256a` ergänzt die Prüfung nach unklarer ELATEC-Antwort und die Transportfehlerbehandlung für LibLogicalAccess. | Als Quellbefund eingeordnet. Für den gewählten Reader gesondert nachweisen. Keine Löschaktion in diesem Test. |
| [#387 · langsamer Start](https://github.com/c3rebro/RFiDGear/issues/387#issuecomment-7002010980) | [#389](https://github.com/c3rebro/RFiDGear/pull/389) mit `86041512` entkoppelt die Updateprüfung vom Start. | Den eigenen Updater-Patch für den externen Host weglassen. |

Bei ELATEC verifiziert die eigene Runtime nach Wiederverbindung mehrfach.
In bestimmten Fällen wiederholt sie zusätzlich den gesamten Schlüsselwechsel.
Das Original verhält sich hier anders. Nach einem Verbindungsverlust zuerst den
bestehenden Auftrag zuordnen und den Kartenzustand gesondert prüfen. Ein
erneuter Schreibauftrag kann den Zustand weiter verändern.

Die eigene Startlogik, die SieEncode-Oberfläche, das Installationslayout und die
Zuordnung zur Projektbibliothek gehören zu SieEncode. Das Original benötigt
dafür weder ein SieEncode-Branding noch eine Kopie der bisherigen Benutzerdateien.

## Was auf unsere Anfragen hinzugekommen ist

Die [Antwort zu #232](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-7060185362)
und die Änderungshistorie belegen die folgenden Ergänzungen in v2.1.1.
[#232](https://github.com/c3rebro/RFiDGear/issues/232) und
[#233](https://github.com/c3rebro/RFiDGear/issues/233#issuecomment-6816359591)
waren bei der Prüfung noch offen. [#234](https://github.com/c3rebro/RFiDGear/issues/234)
ist geschlossen. Der Status eines Issues allein sagt wenig über die nutzbare
Funktion aus.

| Wunsch | Vertrag des Originals | Konsequenz für die Anbindung |
| --- | --- | --- |
| Separater Host | Die [Bridge](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear.Bridge.Contracts/README.md) unterstützt Projekt, Einzelauftrag, Ergebnisabfrage und Journal. [#396](https://github.com/c3rebro/RFiDGear/pull/396) bindet den Lauf an eine Projektrevision. | Die tatsächlich angebotenen Fähigkeiten beim Verbindungsaufbau prüfen. Pro Auftrag zusätzlich den lokal freigegebenen Projektstand festhalten. |
| Richtige Karte und richtige Schlüssel | [#397](https://github.com/c3rebro/RFiDGear/pull/397) prüft eine erwartete UID aus einer Laufvariablen. [#398](https://github.com/c3rebro/RFiDGear/pull/398) ergänzt den Laufkontext für `resolveKey` und die Einschränkung `ownRunsOnly`. | Die UID dient zur Zuordnung. Über die Berechtigung entscheidet die Schlüsselbibliothek anhand des freigegebenen Auftrags. |
| Vergleich nach der Ausführung | [#399](https://github.com/c3rebro/RFiDGear/pull/399) liefert `verificationDetails` für DESFire-Dateieinstellungen. [#400](https://github.com/c3rebro/RFiDGear/pull/400) zeigt den Referenzablauf. | Die numerischen Werte für bekannte Dateien auswerten. Ein leerer oder unvollständiger Vergleich darf keine Bestätigung ergeben. |
| Jede Karte gesondert bestätigen | [#401](https://github.com/c3rebro/RFiDGear/pull/401) liefert die Ausgangsrevision im Automatikresultat. [#402](https://github.com/c3rebro/RFiDGear/pull/402), [#403](https://github.com/c3rebro/RFiDGear/pull/403) und [#404](https://github.com/c3rebro/RFiDGear/pull/404) ergänzen die Freigabe je Kartenpräsenz, die Zuordnung zum eigenen Lauf und die Anleitung. | Nur eine selbst gestartete Automatik mit `requireApproval` und `stopOnDisconnect` verwenden. Für jedes `cardPresented` die aktuelle `presenceId`, UID, Revision und Frist neu prüfen. |

Der Entwickler bezeichnet Protokoll 1.0 als weiterentwickelbar. Bei einem
zugelassenen Lauf kann eine Schlüsselanfrage schon vor der Bestätigung der
Lauf-ID eintreffen. Bis zur eindeutigen Zuordnung muss der Schlüssel gesperrt
bleiben. Bei einem Abbruch nach unklarem Start über dieselbe Auftrags-ID
das Ergebnis abfragen. Die erneute Ausführung bleibt gesperrt, solange der
Ausgang ungeklärt ist.

## Welche Aufgaben übertragbar sind

Die DESFire-Aufgabennamen bis einschließlich `CheckAppKeyCount` stimmen überein.
Ab Wert 17 unterscheiden sich die Aufzählungen. Lokal steht dort `ChangeDefault`,
im [Original](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/Tasks/ChipTaskTypes.cs)
`CheckFileSettings`. Studio erzeugt keine `ChangeDefault`-Aufgabe. Der
getrennte Prüfpfad verwendet ausschließlich Namen. Alle zwölf Studio-Vorlagen
ließen sich einzeln mit dem Original laden. Das belegt die Deserialisierung.
Es wurden keine Schreibaufgaben ausgeführt.

| Eigenes Verfahren | Ergebnis mit beiden Originalständen |
| --- | --- |
| `PICCAuthCheck` | Der lokale Aufgabenname wird abgelehnt. Eine einzelne `AuthenticateApplication` auf AID `000000` mit Schlüsselnummer 0 unterscheidet Erfolg, Authentifizierungsfehler, Transportfehler und fehlende Berechtigung im simulierten Reader. Das belegt einen möglichen Ersatz für eine gezielte Prüfung auf dieser Ebene. Keine automatische Schlüsselsuche. |
| `PICCApplicationInventory` | Der lokale Aufgabenname wird abgelehnt. `reader.scan` meldet die erkannten Medien. `AppExistCheck` beantwortet eine Existenzfrage. Für die vollständige Liste sichtbarer AIDs, die Aussagekraft dieser Liste und die Kartenparameter fehlt ein gleichwertiges Ergebnis. |
| `ApplicationFileInventory` | Der lokale Aufgabenname wird abgelehnt. Der Dateivergleich setzt AID und Dateinummer voraus. Auch eine Anzeige im [Quick Check](https://github.com/c3rebro/RFiDGear/issues/186) liefert einer externen Anwendung noch keine Dateiliste. |
| Bisherige Projektgeheimnisse | Ein `secret://rfidgear/v1/…` im bisherigen Feld erzeugt beim Original keine `KeyBindings`. Die private Projekt-Pipe und ihre Prozessbindung sind ein eigener Vertrag. Ein Austausch der EXE genügt daher nicht. |

[OfficialBridgeCheckPlan](../../src/RFiDGear.Builder.RfPrj/OfficialBridgeProject.cs)
erzeugt im Speicher ein neues Prüfprojekt aus den ausgewählten Metadaten.
Bei einer Erweiterung werden nur hinzugefügte Anwendungen berücksichtigt.
Die drei Prüfungen heißen `ReadAppSettings` mit exaktem Vergleich,
`CheckAppKeyCount` und je bekannter Datei `CheckFileSettings`. Pro Aufgabe
entsteht eine eigene zufällige Referenz für `bridge-client` und
`desfire.app.current`. Eine Referenz allein erteilt keine Berechtigung.
Schlüsselwerte, Namen, Dateiinhalte und Ausgabeziele gehören nicht in dieses
Projekt. Die Prüfungen der Schlüsselanzahl, der Anwendungseinstellungen und
der Dateieinstellungen liefen mit simulierten Antworten auch für den
Abweichungsfall und bei verweigertem Schlüssel.

### Warum eine fehlgeschlagene Anmeldung kein sicherer Schlüsselbefund ist

Unsere bisherige Suchaufgabe kann bei `AuthFailure` oder `PermissionDenied`
„kein Treffer“ melden und die Aufgabe als abgeschlossen werten. Die
Standardaufgabe des Originals gibt das Ergebnis direkt zurück. Für die spätere
Zuordnung sind die [einzelnen Aufgabenergebnisse](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/ExtensionHost/TaskOutcomeMapper.cs)
wichtig. Ein fehlgeschlagener Gesamtlauf allein sagt nichts über das
Transportgeheimnis aus.

| Einzelbefund | Bedeutung für die Bedienung |
| --- | --- |
| `NoError` bei ausgeführter, erfolgreicher Anmeldung | Anmeldung mit der ausgewählten Zuordnung bestätigt. |
| `AuthFailure` | Anmeldung abgelehnt. Auswahl von Karte, Anwendung, Schlüsseltyp und Zuordnung prüfen. |
| `PermissionDenied` | Zugriff verweigert. Berechtigung und Kartenregeln prüfen. |
| `KeyUnavailable` | Der Anbieter hat keinen Schlüssel bereitgestellt. Im Ablehnungstest fand kein Reader-Aufruf statt. |
| `TransportError`, ausgelassen, unbekannt oder widersprüchlich | Ergebnis offen. Verbindung und Kartenauflage prüfen. Keine Aussage über die Richtigkeit des Schlüssels. |

Diese Tabelle beschreibt die spätere Auswertung. Der laufende Studio-Betrieb
ist unverändert. `PermissionDenied` ist hier ein Quellbefund. Die vier
anderen genannten Ergebnisarten wurden mit dem simulierten Reader bzw.
bei verweigerter Bereitstellung geprüft.

## Zwei konkrete Fragen für den Entwickler

**Aktualisierung vom 27.12.2026** · Für beide Fragen liegt jetzt ein
[Entwurf](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8108471158) vor.
Die [Prüffälle für die spätere Umsetzung](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md#prüffälle-für-die-nächste-originalversion)
halten die Abgrenzung zwischen Listen und einzelnen Metadaten fest.
Wir haben der [Reihenfolge nach 2.3.0 zugestimmt](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8108557656).

Beide Fragen wurden [direkt im Originalprojekt gestellt](https://github.com/c3rebro/RFiDGear/issues/232#issuecomment-8104752619).

1. **Welche Anwendungen sind für die aktuelle Karte sichtbar?** Könnte ein
   lesender Aufruf die Liste der AIDs, den Status der Auflistung und, soweit
   verfügbar, den freien Speicher und die PICC-Einstellungen liefern?
   Eine leere, vollständig gelesene Karte muss sich von verweigertem Zugriff,
   einer Teilliste und einem Transportfehler unterscheiden lassen.
2. **Welche Dateien sind in einer gewählten Anwendung vorhanden?** Könnte
   ein lesender Aufruf nach autorisierter Anmeldung die Dateinummern mit
   Lesestatus je Datei sowie die verfügbaren Metadaten wie Typ, Größe,
   Kommunikation und Rechte liefern? Wichtig sind Teilergebnisse bei
   gesperrten Einträgen. Für beide Aufrufe genügen strukturierte Werte ohne
   Schlüssel, Rohdaten oder lokale Pfade. Das optionale Lesen von Inhalten
   braucht eine eigene ausdrückliche Freigabe und einen geschützten
   Übertragungsweg außerhalb des normalen Journals.

Beide Antworten müssen zur ausgewählten Karte und zum Auftrag gehören.
Ein Abbruch oder Kartenwechsel darf kein vollständiges Ergebnis erzeugen.
Für die Beurteilung einer gezielten PICC-Anmeldung reicht zunächst der
Hardwaretest mit der vorhandenen Standardaufgabe.

## Nachvollziehbare Softwareprüfung

Für beide Quellstände wurde der [Integrationstest](../../tests/OfficialBridge.Interop/SieEncodeOriginalTests.cs)
ausschließlich über ein [Test-Target](../../tests/OfficialBridge.Interop/SieEncode.Interop.targets)
in die originale Testassembly eingebunden. Der Produktbuild von Studio hat
keine Referenz auf eine DLL des Originals.

| Fallgruppe je Quellstand | Fälle | Ergebnis |
| --- | ---: | --- |
| Studio-Testclient und originaler Bridge-Server über eine eigene lokale Pipe | 1 | Zwei Prozesse, nur `hello` und `getStatus`, synthetischer Status. Kein Projektpfad in der Ausgabe. |
| Neue Studio-Prüfprojekte mit Standard- und Backup-Dateien | 3 | Original-Lader, drei Aufgaben pro Projekt, je einmal passend, abweichend und ohne Schlüssel. Die 3K3DES-Variante unterscheidet auch eine abweichende Wechselregel bei gleichen unteren Flags. |
| Einzelanmeldung auf Kartenebene | 12 | DES, 3K3DES und AES, jeweils vier unterscheidbare Ergebnisse. |
| Kontext der Schlüsselfreigabe | 3 | Originaler Dienst und Original-Testclient an eigener Pipe mit simuliertem Auftrag. `ownRunsOnly` schließt fremde Läufe aus. Beim eigenen Lauf bleiben ursprüngliche Revision, IDs, Referenz, Algorithmus und Zweck erhalten. Ablehnung vor dem Reader-Aufruf der isolierten Aufgabe. Kein Schlüssel über diese Pipe. Der vollständige Einzelauftrag fragt vorher das Kartenverzeichnis ab. |
| Lokale Spezialaufgaben | 3 | Original-Lader verweigert den unbekannten Namen. Nur den Namen im Kontrollprojekt ändern und erneut laden funktioniert. Keine Ausführung. |
| Alle zwölf Vorlagen sowie bisheriges Referenzformat | 2 | Namen lesbar. Ein altes Verweisfeld allein erzeugt keine Anbieterbindung. |
| **Summe je Quellstand** | **24** | **24 bestanden, 0 fehlgeschlagen, 0 übersprungen.** |

In diesen 24 Fällen sind die .NET-8-Statusprüfung und der .NET-10-Test des Schlüsselkontexts
getrennte Versuche. Der zweite Test hält einen Lauf des Original-Testhosts
offen und setzt dessen Kontext für eine geladene Aufgabe. Der Testclient
verweigert jede Anfrage. Die positiven Aufgabenprüfungen verwenden
ausschließlich den lokalen Testanbieter des Originalprojekts und dessen
simulierten Reader. Ein kompletter Auftrag vom Studio-Fenster bis zur
physischen Karte ist weiterhin offen.

Zusätzlich bestanden **841 von 841** ausgewählten Originaltests aus 30
Klassen der Version v2.1.1 zu Bridge, Journal, Auftrags- und Projektbindung,
Kartenfreigabe, UID, Schlüsselanfragen und Vergleichsergebnissen. Der
[frühere Test auf master](RFIDGEAR-ORIGINAL-2026-12-26.md) hatte einen
anderen Umfang. Die Zahlen werden wegen möglicher Überschneidungen getrennt
geführt. Der Originalbuild gab unter anderem Compiler- und SDK-Warnungen aus.

### Softwaretest wiederholen

Windows, PowerShell ab 7.4, SDK 8 für Studio, SDK 10 für das Original sowie
die Paketabhängigkeiten des Originals werden benötigt. Im Studio-Quellordner
mit einer eigenen, sauberen Arbeitskopie des Originals auf genau einem der
beiden dokumentierten Commits ausführen.

```powershell
./tools/Test-OfficialBridgeInterop.ps1 -OriginalDirectory '..\RFiDGear-Lab' -Verbose
```

[Das Skript](../../tools/Test-OfficialBridgeInterop.ps1) unterstützt über
`-OriginalDotnet` einen eigenen SDK-Pfad zur `dotnet.exe` und über
`-OriginalNuGetConfig` die Paketkonfiguration für den Originalbuild. Es
kontrolliert den Git-Stand, nutzt ein temporäres Buildverzeichnis und
verlangt inzwischen 35 verschiedene erfolgreich abgeschlossene Fälle. Die lokale
`interop.trx` enthält Diagnosepfade und bleibt außerhalb des Repositorys.
Für andere Versionen zuerst den Testhost, die Reader-Simulation und den
Vertrag prüfen. Die lokale Prüfung benötigt weder eine installierte Anwendung
noch SieTask. Die reguläre Studio-CI läuft ohne Original-Checkout.

### Separate Diagnose einer laufenden Originalinstallation

Nur im freigegebenen, inaktiven Testsystem, ohne Karte, mit demselben
Windows-Benutzer und ohne weiteren Bridge-Client verwenden. Die
[offizielle Bridge](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear.Bridge.Contracts/README.md)
muss für diese Instanz verfügbar sein, etwa über das einmalige
Startargument `EXTERNALCONTROL=1`. Das Beispiel setzt eine bereits laufende
Instanz und den Release-Build der Studio-CLI voraus. Den Beispielpfad
durch den vollständigen lokalen Installationspfad ersetzen.

```powershell
dotnet ./src/RFiDGear.Builder.Cli/bin/Release/net8.0/RFiDGear.Builder.Cli.dll inspect-official-bridge 'C:\Lab\RFiDGear\RFiDGear.exe'
```

[Der Client](../../src/RFiDGear.Builder.Runtime/OfficialBridgeInspector.cs)
gleicht den Prozess der Benutzer-Pipe über
[GetNamedPipeServerProcessId](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeserverprocessid)
mit dem ausgewählten EXE-Pfad ab. Die drei SHA-256-Werte betreffen Dateien
auf dem Datenträger. Sie bestätigen weder den Herausgeber noch die tatsächlich
geladenen Module. [Der Protokollteil](../../src/RFiDGear.Builder.Runtime/OfficialBridgeProtocol.cs)
abonniert keine Ereignisse und sendet nur die beiden Statusanfragen. Bei
fremder Instanz, uneindeutiger Antwort oder Zeitüberschreitung bricht er ab.

| Exitcode | Bedeutung |
| --- | --- |
| 0 | Status verfügbar, Instanz im Leerlauf, erforderliche Grundfunktionen gemeldet. Die Fähigkeiten für die Einzelfreigabe werden separat ausgegeben. |
| 2 | Status erhalten, aber Instanz beschäftigt, noch im Start, veraltet, ohne reagierende Oberfläche oder mit fehlenden Grundfunktionen. |
| 1 | Zuordnung, Dateien, Verbindung oder Protokoll konnten nicht bestätigt werden. |

Auch bei Exitcode 0 bleiben `productiveBridgeApproved` und
`productiveWritingApproved` auf `false`. Die vorhandene
[PowerShell-Vorprüfung](RFIDGEAR-BRIDGE-ABNAHMEVORSCHLAG.md) hat einen
anderen Prüfumfang. Die neue Diagnose wurde am isolierten Server und im
Fehlerfall mit fehlender Installation geprüft. Die spätere Beobachtung
der [installierten Original-EXE](RFIDGEAR-LESELAUF-2026-12-26.md) ist getrennt dokumentiert.

### Lokale Prüfsummen und Studio-Regression

Die Prüfsummen gehören zu den lokalen Softwaretests mit SDK 8.0.428 und
10.0.404. Sie beschreiben keine heruntergeladenen Installer.

| Prüfdatei | SHA-256 |
| --- | --- |
| Studio-Testclient `RFiDGear.Builder.Tests.dll` in beiden Originaltests | `2A7274C305F68430F32B33087C5C080338BCDD024128D5DBFD46EDEE20631C07` |
| `RFiDGear.dll` im Testverzeichnis für v2.1.1 | `8A36B341879EB2FEDCD361DE6689A1B95A510B5A411663073CAC6E8F455DC8F0` |
| `RFiDGear.dll` im Testverzeichnis für master | `0CC01BC18B3FA4D3559F80D657ECDBF2AAE942CB812279A9710C855EACC14B34` |
| `RFiDGear.Builder.Cli.dll` aus dem anschließenden Studio-Release-Build | `50AD98D06F743CA00E54ABC813E8B7BD7C23309554B12C07EE4B608E50D94277` |

Lokal bestanden mit `Test-CI.ps1` 90 von 90 Regressionstests, 13 Phasen der
Schlüsselbibliothek unter einem Windows-Profil und der lokale HTTPS-Test
ohne SieTask. Die Prüfungen der Verteilungshinweise und Paketeingaben bestanden
mit acht bzw. 25 Negativfällen. Die Studio-Builds meldeten keine Warnungen
oder Fehler. Der isolierte Starttest endete mit Code 0. Die Bedienprüfung
meldete 126 erfolgreiche Prüfungen mit fünf synthetischen Szenarien.
Kein MSI, keine Änderung an der vorhandenen Installation.

## Vor einer Umstellung

1. Der [Leselauf und die Gegenprobe an der Installation](RFIDGEAR-LESELAUF-2026-12-26.md)
   belegen den Status einer vom Bediener gestarteten Instanz, die drei
   Dateiprüfsummen und den Vergleich mit dem GitHub-Paket. Der [Start durch Studio](RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md)
   wurde inzwischen mit der installierten Version 2.1.1 ohne Reader geprüft.
   Die Vertrauensentscheidung für die Weitergabe von Schlüsseln steht aus.
2. Der Testclient belegt den lesenden Einzelauftrag und den Wiederanlauf
   nach einer unterbrochenen Schlüsselanfrage. Die [Folgeprüfung vom
   27.12.](RFIDGEAR-UID-PRUEFUNG-2026-12-27.md) ordnet im Labor die
   Kartenpräsenz, Revision, Sitzung und den Lauf auch bei einer zweiten
   Freigabe einander zu. Das Verhalten bei schnellem Kartenwechsel mit
   dem vorgesehenen Reader bleibt zu prüfen.
3. Die beiden Inventurergebnisse ergänzen oder die bisherige Runtime für die
   Analyse erhalten. Die Bedienoberfläche darf eine verweigerte oder teilweise
   Inventur niemals als leere Karte anzeigen.
4. Eine dafür freigegebene Testkarte und den vorgesehenen Reader für die
   unabhängige Hardwareabnahme verwenden. Erst nach Klärung der Herkunfts-
   und Weitergabefragen über den Lieferumfang entscheiden.
