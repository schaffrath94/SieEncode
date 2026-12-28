# SieEncode und RFiDGear 2.3.0 im Kodiertest

Stand vom 28.12.2026 auf `codex/offline-vault-groups`.
[Erster Prüflauf](https://github.com/schaffrath94/SieEncode/commit/a684a4fb38f229c831d6773b69718859ad974972).

Die erweiterte Prüfung mit mehreren Anwendungen bezieht sich auf
[4d66bcb](https://github.com/schaffrath94/SieEncode/commit/4d66bcbdbfe6fc4f555bf0a259466958c892b656).

**Ausschließlich Softwaretest.** Der Test verwendet die vier
[geprüften Originalbibliotheken](RFIDGEAR-230-2026-12-28.md) aus dem
x64-Setup 2.3.0 und einen simulierten Reader im Testprozess. Studio hat
keinen Kartenauftrag an die installierte Anwendung geschickt. Der
Schreibbetrieb in der Station bleibt gesperrt.

## Was tatsächlich zusammenläuft

1. Im temporären Ordner entstehen ein synthetisches Projekt, zwei
   Geräteidentitäten für Mitglied und Recovery sowie eine signierte
   Gruppenrichtlinie und eine verschlüsselte Schlüsselbibliothek.
   Die Projektdatei enthält Verweise mit fester Version. Der Test öffnet
   die Bibliothek mit der Mitgliedsidentität und baut aus den aufgelösten
   Projektwerten eine eigene, gesperrte Sitzung. Alle Schlüssel entstehen
   im Test. Es werden keine persönlichen Identitäten geladen.
2. Der .NET-8-Testclient liest die generierten Aufgaben und kontrolliert
   Reihenfolge, Bedingungen, Pfade und Schlüsselverweise. Für jeden Schritt
   erzeugt er ein eigenes Archiv mit einer vorgeschalteten UID-Prüfung.
   Die Studio-Seite führt die Bedingungen zwischen den Schritten fort.
   Es wird kein unverändertes Komplettarchiv in einem Durchgang gestartet.
3. Der .NET-10-Testhost lädt das Archiv über die reguläre Schnittstelle.
   Vor jedem Start speichert der Client eine eindeutige Auftragskennung.
   Er ordnet jede Schlüsselanfrage der Verbindung, der Hostinstanz, der
   Projektrevision, dem Auftrag, dem Lauf, der Karte, der Aufgabe und dem
   konkreten Schlüsselplatz zu. Er prüft die gespeicherte Projektquelle,
   die Sitzungsdateien, den lokalen Bibliotheksstand und die Mitgliedschaft
   erneut. Die Antwort gilt nur für den angeforderten Platz.
4. Der Originalcode führt die Aufgaben mit dem Schlüsselanbieter
   `bridge-client` und dem künstlichen Reader aus. Der Reader merkt sich
   die geschriebenen Bytes und die Änderungen der Schlüsselplätze.
   Nach dem Schreiben muss der erste Vergleich mit der vorbereiteten
   Nutzlast stimmen, bevor die Schlüssel wechseln dürfen.
5. Die simulierte Entnahme muss einen leeren, betriebsbereiten Reader
   ergeben. Erst danach wird dieselbe Testkarte erneut präsentiert.
   Der Client verlangt eine neue Verifikation mit dem Zielschlüssel
   und ein zweites Ergebnis aus dem unabhängigen Leseprojekt. Beide
   Dateien müssen neu entstanden sein. Zuletzt werden die Anwendung,
   die Anzahl ihrer Schlüssel und sieben numerische Dateiwerte geprüft.

Der Vergleich umfasst Dateityp, Größe, Kommunikationsmodus sowie die
Rechte für Lesen, Schreiben, Lesen und Schreiben und Rechteänderung.
Die Anwendungsprüfung und Schlüsselanzahl liefern einen Vergleichsstatus.
Daraus lässt sich kein eigenständig ausgelesenes Einstellungsbyte ableiten.

## Prüfmatrix für die drei Kartenstände

| Ausgangslage | Kontrollierter Ablauf |
| --- | --- |
| Vorbereitete Karte | Leere Transportdatei lesen, Nutzdaten schreiben, direkt vergleichen, Anwendungsschlüssel und Kartenschlüssel wechseln, nach erneuter Vorlage unabhängig prüfen. |
| Neue Karte | Im Modell ist das Verzeichnis nachweislich leer. Anwendung und Datei anlegen, mit Nullen initialisieren, kontrollieren, Dateirechte ändern. Anschließend den vollständigen Kodierweg durchlaufen. |
| Bestehende Karte | Eine neue Anwendung mit einer Backup-Datei ergänzen. Inhalt der vorhandenen Anwendung und Kartenschlüssel bleiben im Modell unverändert. Kein Formatieren und kein Rückbau. |

Die drei Fälle verwenden ein festes Testprofil mit acht Byte Nutzdaten,
drei AES-Anwendungsschlüsseln und einem DES-Kartenschlüssel im
Ausgangszustand. Der Test prüft Standard- und Backup-Datei sowie beide
ausgewählten Verfahren zum Wechsel der Anwendungsschlüssel. Er ersetzt
keinen Nachweis zur Transaktionsbestätigung des realen Readeranbieters.

Jeder Kartenstand wird zusätzlich mit **zwei Zielanwendungen und drei
Dateien** ausgeführt. Beide Anwendungen haben eine Datei mit der Nummer 3
und derselben Größe. Inhalt und Rechte unterscheiden sich. Die zweite
Anwendung enthält zusätzlich eine kürzere Datei mit der Nummer 7.
Ein Vergleich nach Dateinummer oder Größe allein würde hier nicht
ausreichen. Insgesamt gibt es sechs erfolgreiche Abläufe und 18 Fälle
mit erwartetem Stopp.

## Abbruchfälle

| Testfall | Erwarteter Stopp |
| --- | --- |
| `flow-collision` | Zielanwendung bereits vorhanden. Keine Anlage. |
| `flow-occupied` | Die vermeintlich leere Transportdatei enthält Daten. Kein Überschreiben. |
| `flow-swapped` | Karte nach dem Scan ausgetauscht. Keine Schlüsselanfrage für die Schreibaufgabe und kein Schreiben. |
| `flow-denied` | Der Client verweigert den Schreibschlüssel. Keine Datenänderung. |
| `flow-project-edit` | Die Projektquelle wurde geändert. Keine Auskunft für den Schreibauftrag. |
| `flow-uncertain` | Daten übernommen, anschließend Transportfehler. Genau ein Schreibversuch, kein Schlüsselwechsel. |
| `flow-immediate` | Das direkte Rücklesen weicht um ein Byte ab. Kein Schlüsselwechsel. |
| `flow-revoked` | Signierter Mitgliedsentzug während der ersten Wechselaufgabe. Kein neuer Schlüssel ausgegeben. |
| `flow-revision` | Eine gültig signierte neue Bibliotheksrevision liegt vor. Die alte Sitzung erhält keinen neuen Schlüssel. |
| `flow-partial-key` | Entzug nach genau einem verifizierten Wechsel. Keine weiteren Wechsel und keine automatische Rücknahme. |
| `flow-held` | Reader war nie leer. Keine unabhängige Prüfung. |
| `flow-other` | Andere Karte nach Entnahme. Kein Prüflauf auf dieser Karte. |
| `flow-independent` | Erstes Rücklesen nach erneuter Vorlage weicht ab. Kein Erfolg. |
| `flow-second` | Abweichung erst im separaten Leseprojekt. Kein Erfolg. |
| `flow-metadata` | Nutzdaten stimmen, Dateigröße weicht ab. Kein Erfolg. |
| `flow-multi-occupied` | Die zweite Anwendung enthält bereits Daten. Vor dem ersten Nutzdatenschreiben stoppen. |
| `flow-multi-crossed` | Beim Rücklesen liefert Datei 3 der zweiten Anwendung die Daten der ersten. Kein Erfolg. |
| `flow-multi-revoked` | Entzug nach der Bearbeitung der ersten Anwendung. Die zweite wird nicht beschrieben. Der erste Teil bleibt geändert. |

## Im Studio korrigiert

- Die berechtigte Vorbereitung erzeugte `Letzte_Kodierung.json`.
  Der nächste Abgleich stufte die neue Datei als fremde Änderung ein.
  Der Fehler wurde im Test reproduziert. Nur der schreibende Vorgang
  unter der zugehörigen exklusiven Projektsperre darf jetzt den genauen
  neuen Inhalt hinterlegen. Studio prüft den bisherigen Dateistand
  und die aus den vorbereiteten Bytes berechnete Prüfsumme. Eine fremde
  Datei oder nachträgliche Änderung sperrt die Sitzung weiter.
- Die bisherige Fehlerdiagnose enthielt die Soll- und Ist-Bytes im
  Klartext. Sie nennt jetzt nur die betroffene Datei. Steht ein anderer
  Rücklesewert noch aus, hat eine festgestellte Abweichung Vorrang.
- Die neue Auftragsprüfung akzeptiert nur ein abschließendes Ergebnis.
  Eine bereits vorhandene, fehlende, fremde, gesperrte oder unvollständige
  Rücklesedatei belegt keinen Erfolg. Die gesonderten Studio-Tests prüfen
  unter anderem veränderte Auftragsfelder, falsche Schlüsselplätze,
  wiederverwendete Antworten und verspätet angelegte Dateien.

### Ergänzungen für mehrere Anwendungen

- Die Initialisierung bleibt bei der Erweiterung auf die ausgewählten
  Anwendungen begrenzt. Studio und CLI benutzen dieselbe Regel.
  Aufgaben sind an Zielanwendung und Dateinummer gebunden, auch wenn
  die Anmeldung an anderer Stelle erfolgt.
- Inhalt und Pfad der vorbereiteten Dateien sind festgelegt. Eine
  nachträgliche Änderung in Speicher und Datei zusammen, verwechslungsfähige
  Ausgabenamen oder doppelte Zuordnungen sperren den Ablauf.
- Die Transportprüfung weist bereits belegte Dateien zurück. Sie prüft
  die gespeicherten Werte und den gegenwärtigen Inhalt am vorgesehenen
  Pfad. Gleiche Lesezugänge lassen sich nicht durch abweichende Groß-
  und Kleinschreibung als unterschiedliche Zugänge ausgeben.
- Bei einer Erweiterung muss mindestens eine bestehende Anwendung
  nachgewiesen sein. Ziele und Rechte müssen eindeutig zusammenpassen.
  Unbekannter Speicher oder höchstens die reine Nutzdatengröße genügen
  nicht. Die untere Schranke ersetzt keine Berechnung des zusätzlichen
  Verwaltungs- und Speicherbedarfs des Chips.
- Ein einziger erfolgreicher Vergleich von drei erwarteten Dateien
  konnte zuvor für einen positiven Bericht genügen. Jetzt muss jede
  erwartete Datei im passenden Prüfverzeichnis eindeutig und nach
  der Vorbereitung neu entstanden sein. Ein lokaler Dateivergleich allein
  belegt noch keine unabhängige Kartenabnahme.

## Erster Prüflauf mit einer Zielanwendung

Der vollständige lokale Lauf auf Windows x64 umfasste folgende Prüfungen.

| Prüfschritt | Ergebnis |
| --- | --- |
| `Test-CI.ps1` | 114/114 Studio-Tests bestanden, davon 24 zur Originalschnittstelle. Build von Tests, CLI, WPF und SyncServer ohne Warnungen. |
| Projektbuild und geschützte Bibliothek | Sieben Archive aus drei CLI-Builds, drei Ablehnungen, 13 Laborphasen unter einem Windows-Konto und lokaler HTTPS-Test erfolgreich. Keine SieTask-Verbindung. |
| Eingaben für die Paketierung | 24 Negativtests der Hinweise und 37 der Paketquellen bestanden. Keine MSI erstellt. |
| `Test-OfficialBridgeInterop.ps1` ohne Filter | 104/104 bestanden, keine übersprungen. Darin enthalten sind 85 bisherige Schnittstellenfälle, der Vergleich der geladenen Bibliotheken und alle 18 neuen Kodierfälle. |
| Ergänzende Originaltests | 45/45 zu Erweiterungen, Zusammensetzung und Oberfläche bestanden. Im Originaltestbuild 134 Warnungen, keine in den eingebundenen Studio-Quellen. |

Die SHA-256-Werte bezeichnen genau diesen Lauf. Die vollständigen
Testprotokolle verbleiben lokal. Sie sind keine freizugebenden Pakete.

| Objekt | SHA-256 |
| --- | --- |
| Isolierter .NET-8-Testclient | `0880E5EB22F5BFC3951BFFC7E5378AC47172134F1541780461669E1B07507A0F` |
| Studio-Laufzeitbibliothek in beiden Testprozessen | `650962FE24001D5FEFA7B904EFCAFA2F59F4B78B36ABE6CBE22FD07982CA1038` |
| Geladene `RFiDGear.dll` | `384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE` |
| `interop.trx` | `9238A955DF1A8864FCDE2F2636D869BDADBC3BFB93E8563D9D4EE8C6C6C79E58` |
| `extensions.trx` | `AF982F3B303391B1CCF4342411911758F533B8C08E85A970C46C627B1ACB820E` |

Der integrierte Oberflächentest des ersten Builds bestand 133 Prüfungen
in fünf Szenarien. SHA-256 des Ergebnisberichts
`22DA5898B1BD1E3F5B1D94FEF2B7D37DD99AC84B582DCFE9A14DBEA6F8CB51FE`.
Der [erste GitHub-Lauf](https://github.com/schaffrath94/SieEncode/actions/runs/52205555058)
bestätigte 114 Studio-Tests. Diese Zahlen beschreiben den früheren Stand.

## Gesamtprüfung mit einer und zwei Zielanwendungen

[Geprüfter Code](https://github.com/schaffrath94/SieEncode/commit/4d66bcbdbfe6fc4f555bf0a259466958c892b656).
Der Windows-Lauf umfasst 473 bestandene Tests in vier getrennten Gruppen.
Die Kodierfälle sind Teil des Schnittstellenlaufs. Der erste Prüflauf und
gezielte Wiederholungen sind nicht zusätzlich gezählt.

| Bereich | Ergebnis |
| --- | --- |
| Studio | 119/119, davon 27 zur Originalschnittstelle. Builds ohne Warnungen. |
| Schnittstelle mit den vier Originalbibliotheken | 110/110, davon 24 Kodierfälle und ein Abgleich der geladenen Bibliotheken |
| Erweiterungen und Oberfläche des Originals | 45/45 |
| Reader und Dateieinstellungen im Original | 199/199, davon 57 ELATEC, 40 PC/SC-Auswahl, 52 Kartenart und ATR, 50 Dateivergleich |

Alle drei TRX-Dateien enthalten je Lauf eindeutige Testnamen und keine
übersprungenen Tests. Der Build der Originaltests meldete 134 Warnungen.
Beim ersten Studio-Durchlauf hielt eine frühere Testerwartung eine leere
Karte ohne Speicherbefund für erweiterbar. Sie wurde getrennt von der
Erkennung eines leeren Verzeichnisses geprüft. Ein zusätzlicher Positivfall
belegt die Erweiterung einer bereits belegten Karte mit bekanntem Speicher.

Zusätzlich bestanden die CLI-Prüfung mit sieben Archiven, vier erfolgreichen
Builds und drei Ablehnungen, die 13 Phasen des lokalen Bibliothekstests mit
einem Windows-Profil, die lokale HTTPS-Prüfung samt Neustart und
Wiederherstellung sowie 24 Negativtests der Hinweise und 37 der
Paketquellen. Keine Verbindung zu SieTask, keine Installation.

| Objekt | SHA-256 |
| --- | --- |
| Isolierter .NET-8-Testclient | `5BFE0EEE253014676EBE06E4E1155CE8249FE31C4EBA580B55182818C4797210` |
| Studio-Laufzeitbibliothek in beiden Testprozessen | `ACA52A274173387CAED14DD0FFCC8C0296E41A19D525D2D5AD33612337F718C5` |
| Geladene `RFiDGear.dll` | `384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE` |
| Lokaler Mitschnitt von `Test-CI.ps1` | `2322E98967617B01640FB9F018047D97BD717A73761BF812544E3EFA06A6B4CB` |
| `interop.trx` | `35FE20109A678875186640C90C28ADF3F82A99257462EA0BD95287569D55484F` |
| `extensions.trx` | `53B4A4E7E078716E0BE348FDFF7B26533DC609D8C5E5D551EFFE55524CBF9424` |
| `readers.trx` | `3C534DD50B56940C3B197CB92B04B98B106663A2E56BAEA15C43C496E972B8FD` |

## Grenzen

Die Ablaufsteuerung, der simulierte Reader und der Anbieter für die
Testschlüssel sind Teile des Testaufbaus. Das eingesetzte
`AppExistCheck` kann keine vollständige Inventur belegen. Eine negative
Antwort genügt nur zusammen mit dem unabhängig bekannten Zustand des
Testmodells. Ein Kartenwechsel ist im Test eine veränderte UID. Die UID
allein authentifiziert keine Karte. Die beiden Leseprojekte verwenden
dieselbe Software und denselben simulierten Reader.

Der [Readervergleich](RFIDGEAR-READER-1.0.md) beschreibt die noch offenen
Nachweise für ELATEC und FEIG einschließlich der Backup-Dateien.
Für die Weitergabe gilt die [Abnahme für den Kartenbetrieb](FREIGABE-KARTENBETRIEB-1.0.md).
Die [Testanleitung](../AUTOMATISCHE-PRUEFUNGEN.md#originales-rfidgear-im-isolierten-softwaretest)
enthält den Aufruf einschließlich der erforderlichen Originaldateien.
