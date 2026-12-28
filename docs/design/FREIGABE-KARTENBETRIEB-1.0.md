# Freigabe für den Kartenbetrieb von SieEncode 1.0

**Ziel für den Kollegenkreis** ist die vollständige Kodierung mit
unabhängigem Rücklesen. Das umfasst neue Karten, vorbereitete Karten
und das Ergänzen neuer Anwendungen auf bereits genutzten Karten.
Am 28.12.2026 ist die Weitergabe gesperrt. Die [Softwareprüfung](RFIDGEAR-KODIERLAEUFE-2026-12-28.md)
lief mit einem simulierten Reader. Für keine der drei Ausgangslagen liegt
auf diesem Stand eine Hardwarefreigabe vor. Die [Readermatrix](RFIDGEAR-READER-1.0.md)
führt ELATEC TWN4, FEIG ID CPR30pro und das zu bestätigende Vorgängermodell
getrennt. Es wird jeweils ein Reader pro Arbeitsplatz geprüft.

## Was bis zum ersten echten Durchlauf fehlt

| Bereich | Erforderlicher Nachweis |
| --- | --- |
| Originalhost | Aus der eingesetzten Originalversion kommen vollständige Anwendungslisten, Dateilisten je Anwendung und der Speicherbefund. Eine leere vollständige Liste, eine Teilliste und ein Fehler bleiben unterscheidbar. Siehe [#232](https://github.com/c3rebro/RFiDGear/issues/232), [#427](https://github.com/c3rebro/RFiDGear/issues/427) und [#480](https://github.com/c3rebro/RFiDGear/issues/480). |
| Herkunft und Laufzeit | Exakter Paketstand, vertrauenswürdige Herkunft und erlaubte Module sind geprüft. Die [Dateiübereinstimmung von 2.3.0](RFIDGEAR-230-2026-12-28.md) allein genügt dafür nicht. |
| Station | Der geprüfte Einzelauftrag ist in die tatsächliche Station integriert. Berechtigungen, Nutzlast, Projektversion und Kartenvorlage bleiben bis zur Auskunft gebunden. Bei unklarem Ausgang sind weitere Schreibaufträge gesperrt. |
| Testplatz | Für den konkreten Versuch sind Reader, Testkarte, Zustand und erlaubter Umfang bestätigt. Testdaten, separates Testprojekt und Sollwerte sind vorbereitet. Keine Kundenmedien, produktiven Schlüssel oder produktiven Vaults verwenden. |

Die Reihenfolge ist eine Prüfhilfe für den später freigegebenen
Testplatz. Im aktuellen Studio belegt „Transponder erkennen“ nur die
Readerabfrage. „Daten lokal prüfen (Enter)“ prüft ausschließlich die
lokale Eingabe. Beide Befunde reichen für eine Kartenfreigabe nicht aus.

## Abnahme am Testplatz

Vor jedem Fall das Releasepaket, den Host und die verwendete
Profilversion festhalten. Eine zweite, vorab festgelegte Referenz
für Nutzdaten und erwartete Einstellungen bereithalten. Sie muss
unabhängig vom Ergebnis des gerade ausgeführten Schreibauftrags sein.

1. **Ausgangszustand bestätigen.** Bei uneindeutiger Zuordnung, mehreren
   Karten, unvollständiger Inventur oder fehlender Berechtigung abbrechen.
   Den betreffenden Testfall offenlassen.
2. **Genau eine Karte bearbeiten.** Nur den ausdrücklich genehmigten
   Testfall wählen. Den Endstatus und alle zugehörigen Aufgaben prüfen.
   Übersprungene, fehlende oder nicht zuordenbare Aufgaben klären.
3. **Karte vollständig entnehmen.** Den leeren betriebsbereiten Reader
   bestätigen. Dieselbe Testkarte erneut auflegen. Für den neuen
   Leseauftrag frische Ergebnisse mit eigener Auftragskennung und
   passendem Projektstand verlangen.
4. **Unabhängig prüfen.** Die Daten mit den freigegebenen Zielschlüsseln
   zurücklesen. Je freigegebener Datei Inhalt, Größe, Typ,
   Kommunikationsmodus und Zugriffsrechte mit der vorher festgelegten
   Referenz vergleichen. Die Zielberechtigungen und die erwartete
   Schlüsselanzahl der Anwendungen prüfen. Nicht verfügbare Istwerte als
   offen dokumentieren. Eine Erfolgsmeldung der Schreibaufgabe ersetzt
   keine dieser Prüfungen.

| Fall | Voraussetzung | Zusätzlich zu bestätigen |
| --- | --- | --- |
| A · Neue Karte | Bestätigter Ausgangszustand, vollständiges leeres Verzeichnis, ausreichender Speicher | Mastering, Initialisierung und endgültige Dateirechte erfolgreich. Alle erwarteten Anwendungen, Dateien, Nutzdaten und Zielberechtigungen vorhanden. |
| B · Vorbereitete Karte | Erwartete Struktur und freigegebener Transportzustand, keine unerwarteten Nutzdaten | Keine erneute Anlage. Nur die vorgesehenen Daten, Schlüssel und Einstellungen wurden geändert. |
| C · Erweiterung | Bestehende Anwendungen und geschützte Vergleichswerte vorab erfasst. Zielanwendung fehlt. Ausreichender Speicher bestätigt. | Nur die genehmigte Erweiterung wurde angelegt. Bestehende Anwendungen, deren Inhalte, Rechte und der Kartenschlüssel sind unverändert. Backup-Datei nach erneuter Vorlage persistent. |

Bei einer Abweichung die betroffene Testkarte getrennt aufbewahren.
Nach einem Verbindungsverlust den Status zum vorhandenen Auftrag prüfen.
Ein unklarer oder teilweise geänderter Stand erfordert eine unabhängige
Bestandsaufnahme. Keinen Schreibvorgang still wiederholen. Formatieren,
Rückbau und Karten-Recovery gehören nicht zu diesen drei Fällen.

## Speicherprüfung bei einer Erweiterung

Die [Softwareprüfung vom 28.12.2026](https://github.com/schaffrath94/SieEncode/commit/70a3e1a23a222dda9bdf13031b115ad859cedebb)
betrifft den Erkennungsbericht mit synthetischen Inventurdaten. Vor der
Korrektur genügte eine zu kleine Angabe im Abnahmeplan. Im Test sollte
eine sechs Byte große Datei hinzukommen. Der Abnahmeplan nannte ein Byte.
Bei sechs freien Byte wurde die Vorprüfung irrtümlich als bestanden gemeldet.

Für eine positive Vorprüfung müssen Projektname und Erstellungszeit in
`project.definition.json`, `card-recognition.plan.json` und
`acceptance.plan.json` zusammenpassen. Jede Zielanwendung muss in der
Projektdefinition eindeutig vorkommen. Für das Ziel müssen Dateinummer,
Dateityp und Größe in Definition und Abnahmeplan übereinstimmen. Fehlen
die Angaben in einem alten Projekt, bleibt der Bericht lesbar und die
Erweiterung gesperrt. In diesem Fall die erzeugten Dateien anhand der
geprüften Projektquelle in einem getrennten Ausgabeordner neu erstellen.

Im zweiten Test belegt eine bestehende Datei 4.096 Byte. Die beiden neuen
Anwendungen haben je eine Datei mit der Nummer 3. Die Standarddatei hat
acht Byte, die Backup-Datei zwölf. Die Untergrenze für neue Daten beträgt
20 Byte. Bei genau 20 freien Byte stoppt die Vorprüfung. Ein Vertauschen
der Dateien wird auch bei unveränderter Summe erkannt.

Eine bestandene Vorprüfung sagt weder aus, dass der Chip genügend Platz
für Verwaltungsdaten und Transaktionen hat, noch dass die Karte beschrieben
werden darf. Der Test ersetzt keine vollständige Inventur im Originalhost.

## Protokoll zum Ausfüllen

Je Testkonfiguration ein eigenes Protokoll führen. Nur anonymisierte
Referenzen verwenden. Keine Schlüsselwerte, UIDs, Kartendaten,
personenbezogenen Pfade oder ungefilterten Protokolle veröffentlichen.

| Merkmal | Ergebnis |
| --- | --- |
| Datum, verantwortliche Testrolle, lokale Belegnummer | offen |
| Studio-Commit, MSI-Version und SHA-256 | offen |
| RFiDGear-Version und geprüfter Dateisatz | offen |
| Reader-Modell, Anbieter, Anschluss, Treiber und Firmware | offen |
| Testkartentyp, Standard- und Backup-Datei nach erneuter Vorlage | offen |
| Synthetisches Testprofil, Version und unabhängige Referenz | offen |
| A · Anlage, Kodierung und erneutes Lesen | offen |
| B · Kodierung und erneutes Lesen | offen |
| C · Ergänzung, erneutes Lesen und Bestandsschutz | offen |
| Störungen, offene Befunde und Freigabeentscheidung | offen |

## Vor der Weitergabe

Zusätzlich gelten die [übrigen Abnahmen](../ROADMAP.md#vor-einem-kollegentest).
Dazu gehören die lizenzierte Windows-Testumgebung, Installation und
Upgrade, zwei getrennte Windows-Profile, Recovery und Entzug,
die [SieTask-Integration](SIETASK-FARGATE-HOSTING-1.0.md) sowie die
[Rechte für das konkrete Paket](RFIDGEAR-RECHTE-2026-12-26.md).
Die Anleitung für Kollegen wird an der tatsächlich freigegebenen
Oberfläche abgeglichen. Der PDF-Umbau bleibt zurückgestellt.
