# Karten kodieren und Transponder untersuchen

SieEncode Studio · Entwicklungsstand für 1.0

| Aufgabe | So beginnen Sie | Was geprüft wird |
| --- | --- | --- |
| Ein Projekt vor dem Einsatz prüfen | „Projekte“ → „Bibliothek“. Eine Projektzeile markieren und „Zur Kodierstation“ → „Projekt prüfen“ wählen. | Die Projektdateien. Dafür wird keine Karte benötigt. |
| Eine Testkarte ohne Projekt untersuchen | „Karten untersuchen“ → „Transponderanalyse“ → „Transponder analysieren“ | Die lesbare Kartenstruktur. Ein ausgewähltes Projekt dient hier nicht als Prüfvorlage. |
| Die Struktur mit einem Projekt abgleichen | „Mit einem Projekt vergleichen“ öffnen, Prüfvorlage kontrollieren und „Struktur mit Projekt vergleichen“ wählen. | Eine neue lesende Prüfung mit dem angegebenen Projekt. |
| Einen freigegebenen Kodierauftrag ausführen | Unter „Karten kodieren“ das geladene Projekt kontrollieren und „Transponder erkennen“ wählen. | Zunächst eine lesende Inventur. Ein Schreibvorgang braucht einen eigenen Auftrag. |

## Erste Bedienprobe ohne Karte

Falls noch kein Projekt vorhanden ist, zuerst [ein Testprojekt anlegen und prüfen](ERSTES-PROJEKT.md). Bei derselben unveränderten Projektzeile führt „Zur Kodierstation“ zurück zu den vorhandenen Eingaben. Wer bewusst von vorn beginnen möchte, findet in der Bibliothek unter „Weitere Projektaktionen · untersuchen, Ordner und Löschen“ die Schaltfläche „Auftrag neu laden“. SieEncode fragt vor dem Verwerfen der Eingaben nach.

1. Im Bereich „Projekte“ die „Bibliothek“ öffnen. Eine einsatzbereite synthetische Projektzeile markieren und „Zur Kodierstation“ wählen. Falls nötig, den persönlichen Zugang oder die Testpassphrase nur lokal verwenden.
2. Projektname prüfen. Unter „Weitere Projektaktionen“ stehen technische Angaben zum geladenen Stand. „Projekt prüfen“ wählen. Ein bestätigter Projektstand sagt noch nichts über den Inhalt einer Karte aus.
3. Im Feld für die Kartennummer einen passenden erfundenen Testwert eintragen. Im Einzelbetrieb kann „Einzelkarte · Serienmodus ändern“ geschlossen bleiben. **Bei dieser Probe weder Enter drücken noch den Datensatz bereitstellen.**
4. „Karten untersuchen“ öffnen. Falls eine andere Unterseite erscheint, „Transponderanalyse“ wählen. „Mit einem Projekt vergleichen“ aufklappen, „Projekt wählen“ drücken und dieselbe Projektzeile markieren. Mit „← Zurück“ zur Prüfvorlage zurückkehren. Es startet keine Kartenaktion. Beim Wechsel zu „Karten kodieren“ muss die Eingabe noch vorhanden sein.
5. Wenn eine zweite Testvorlage vorhanden ist, diese in der Bibliothek nur markieren und über „Karten kodieren“ zurückkehren. Die bisherige Station muss die geänderte Auswahl melden und neue Starts sperren. Die vorherige unveränderte Zeile erneut markieren oder das gewünschte Projekt mit „Zur Kodierstation“ laden. Vor einem Projektwechsel eine laufende Sitzung abschließen.
6. Unter „Karten untersuchen“ zwischen „Standardansicht“ und „Erweiterte Ansicht“ wechseln. Nur in der erweiterten Ansicht ist „Wartung · verändert den Transponder“ sichtbar. Geschlossen lassen. Für die Bedienprobe genügt die Sichtkontrolle.

## Lesende Untersuchung mit freigegebenem Testmedium

**Voraussetzung ist ein ausdrücklich autorisierter Lesetest mit dem richtigen Reader und genau einer bekannten Testkarte.** Für eine reine Softwareprobe endet der Ablauf im vorigen Abschnitt.

1. Fehlt die Reader-Einstellung, „Einstellungen“ → „Ordner und Leser“ → „Reader-Einstellungen in RFiDGear öffnen“ wählen. Anbieter und gegebenenfalls Port konfigurieren. Die Einstellung speichern und RFiDGear schließen. Dann „Leserkonfiguration neu prüfen“ wählen. Damit wird die gespeicherte Konfiguration gelesen. Die Verbindung zur Karte bleibt ungeprüft.
2. Für die unabhängige Inventur „Transponder analysieren“ wählen und den Lesedialog prüfen. Die Karte bis zum Ergebnis liegen lassen. Maßgeblich ist die Auswertung in SieEncode. Das Öffnen oder Schließen eines RFiDGear-Fensters belegt keinen Erfolg.
3. Herkunft, Zeitpunkt und Ergebnis kontrollieren. Die Anzeige ist eine Momentaufnahme. Nach einem Kartenwechsel erneut prüfen. Nur die vollständige, bestätigte Inventur darf null Anwendungen melden. **Bei ungeklärtem Zustand anhalten.** Weder formatieren noch vorbereiten oder kodieren.
4. Bei Bedarf „Kartendetails und technischer Nachweis“ aufklappen. Eine Anwendung im Baum auswählen. „Application genauer lesen“ übernimmt die gewählte Kennung in den Dialog, sofern die Runtime die Detailprüfung unterstützt. Nur für einen freigegebenen Lesetest fortfahren. Geschützte oder unlesbare Inhalte bleiben unbekannt.
5. Für den Vergleich „Mit einem Projekt vergleichen“ öffnen und die Prüfvorlage prüfen. „Struktur mit Projekt vergleichen“ startet nach Bestätigung einen **neuen** Lesevorgang. Vergleichen Sie die Zahl gefundener und zusätzlicher Anwendungen. Gleiche Kennungen belegen weder gleiche Inhalte noch passende Schlüssel.
6. Weitere Einzelprüfungen stehen unter „Dateien, Einstellungen und Abnahmeplan“. Den passenden Schlüsselstand fachlich klären. Der technische Gesamtbericht kann eine frühere Prüfung mit dem jeweils anderen Schlüsselstand enthalten. Für die aktuelle Prüfung zählen Prüfart, Zeitpunkt und Ergebnis des gerade gestarteten Laufs. Der letzte Bericht ist über „Letzten Lesebericht öffnen“ erreichbar, wenn der aktuelle Vorgang einen Bericht erstellt hat. „Berichte und weitere Auswertungen“ enthält die vorhandenen PDF-Funktionen.

### Was das Ergebnis belegt

- **KARTENZUSTAND UNGEKLÄRT** kann auch bei fehlender Liste, widersprüchlicher Anzahl oder doppelter Anwendungskennung erscheinen. Ein erfolgreich beendeter Prozess allein reicht für eine Erkennung nicht aus. Bei diesem Befund keine Erweiterung ausführen.
- **DATEILISTE VOLLSTÄNDIG** bestätigt die Dateinummern der gewählten Anwendung. Die Lesbarkeit steht bei jeder Datei. Eine Liste mit drei Einträgen kann beispielsweise eine gesperrte Datei und einen nur teilweise lesbaren Inhalt enthalten.
- **DATEILISTE UNVOLLSTÄNDIG** bedeutet, dass weitere Dateien vorhanden sein können. Unter „Kartendetails und technischer Nachweis“ die einzelnen Rückmeldungen prüfen. Die Anzeige trennt die Anmeldung, die Auflistung und das Lesen der Einstellungen.

## Freigegebener Schreibauftrag

Die folgenden Schritte sind **keine allgemeine Schreibfreigabe**. Für Testläufe gilt die [separate Hardwareabnahme](HARDWARE-ABNAHME.md). Im Betrieb dürfen nur freigegebene Abläufe ausgeführt werden. Keine unbekannte oder fremde Karte verwenden.

1. In der Kodierstation Projekt und Auftrag prüfen. „Transponder erkennen“ liest die aufgelegte Karte im Projektkontext. „Altprojekt · Kartenstand prüfen“ ist eine eingeschränkte Dateiprüfung. Bei Abweichungen oder unklarem Status stoppen. Die optionale Vorbereitung verändert die Karte und erfordert einen eigenen Auftrag.
2. Gegebenenfalls den Serienmodus vor dem ersten Datensatz wählen. „Fortlaufend“ verwendet Nummer und Schrittweite, „Liste“ eine Datei über „TXT / CSV laden“. Im Einzelbetrieb die Kartendaten direkt eintragen.
3. „1 · Daten prüfen und bereitstellen (Enter)“ wählen. Enter gilt als Abkürzung nur im Karteneingabefeld. Die Eingaben sind nun bis zum Abschluss gesperrt. Das Bereitstellen schreibt keine Karte.
4. Projekt, Karte und Eingaben erneut abgleichen. Nur wenn alles stimmt und der Schreibauftrag autorisiert ist, „2 · Kodierung ausdrücklich starten“ wählen. Bei falscher Eingabe vor dem Start unter „Abschluss und Sitzungsverlauf“ den Datensatz als Fehler abschließen.
5. Karte liegen lassen. SieEncode prüft Laufstatus und Rücklesungen automatisch. „Ergebnis aktualisieren (F8)“ aktualisiert einen gestarteten Lauf. Nur die ausdrückliche Erfolgsbestätigung mit abgeschlossenem Lauf ist maßgeblich. Solange RFiDGear noch offen ist, weder Karte noch Datensatz wechseln.
6. Bei unklarem Ausgang anhalten, den Laufstatus klären und den technischen Nachweis prüfen. „Unklaren Lauf als Fehler abschließen (F9)“ protokolliert einen Fehler. Die Aktion macht Änderungen auf der Karte nicht rückgängig. Bei Serien bleibt die Nummer stehen. „Fehlernummer erneut versuchen“ stellt den bisherigen Datensatz erneut bereit. Der Start bleibt getrennt. „Fehlernummer überspringen“ setzt die Serie erst nach Bestätigung fort.
7. Unter „Abschluss und Sitzungsverlauf“ die Ergebnisse prüfen und „Sitzung abschließen und Bericht speichern“ wählen. Erst danach den Modus wechseln.

## Rückmeldung

Version, Ansicht, letzte Schaltfläche, erwartetes und tatsächliches Ergebnis sowie Fenstergröße und Windows-Skalierung angeben. Nur synthetische Beispiele verwenden. Keine Passphrasen, Schlüssel, Kundendaten, Karteninhalte oder Diagnosepakete in öffentliche Rückmeldungen aufnehmen.
