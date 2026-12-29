# Kodierstation und Transponderanalyse

Interne Entwicklungsprüfung · 29.12.2026 · Noch keine Weitergabe an Kollegen

| Ziel | Einstieg | Was das Ergebnis aussagt |
| --- | --- | --- |
| Eingaben prüfen | „Karten kodieren“ | Studio kann die Daten lokal aufbereiten. |
| Prüfumfang ansehen | „Karten untersuchen“ | Das gespeicherte Projekt sieht diese Prüfungen vor. |
| Testkarte erkennen | „Transponder erkennen“ nach ausdrücklicher Bestätigung | Das separat installierte RFiDGear meldet eine Karte und deren Typ. |

**Ein Lesebefund ist keine Schreibfreigabe.** Die vollständige Auflistung von
Anwendungen und Dateien, der Kartenvergleich, die Schlüsselübergabe und das
Schreiben sind in diesem Stand gesperrt. Verwenden Sie für die beiden ersten
Schritte ausschließlich erfundene Daten. Lassen Sie den Reader abgezogen.

## Eingaben lokal prüfen

1. In „Projekte“ ein [gespeichertes Testprojekt](ERSTES-PROJEKT.md)
   mit Kartennummer wählen. „Zur Kodierstation“ öffnen. Prüfen Sie oben
   den Projektnamen.
2. Falls nötig das Testprojekt entsperren. Unter „Kartendaten lokal prüfen“
   die Pflichtfelder ausfüllen. Für ein Feld mit sechs Ziffern eignet sich
   **000123**.
3. **„Daten lokal prüfen (Enter)“** wählen. Die Schaltfläche prüft bei jedem
   Versuch auch das Projekt. „Projekt prüfen“ können Sie zusätzlich nutzen,
   wenn Sie nur die Projektdateien und Zuordnungen kontrollieren möchten.
   Beide Prüfungen funktionieren ohne Reader.
4. Bei „DATEN LOKAL GEPRÜFT“ die Anzahl der Nutzdatenblöcke und Bytes ablesen.
   Studio hat weder eine Datei für den Reader bereitgestellt noch eine
   Seriennummer verbraucht. Damit ist die lokale Prüfung abgeschlossen.
5. Ändern Sie eine Stelle. Jetzt muss „EINGABEN PRÜFEN“ erscheinen.
   Stellen Sie den alten Wert wieder her und prüfen Sie erneut.

**Wenn die Prüfung abbricht**, lesen Sie den Hinweis oben neben „Als Nächstes“.
Bei „EINGABE UNGÜLTIG“ das genannte Feld korrigieren und erneut prüfen.
Bei „PROJEKT NICHT GEPRÜFT“ den Projektordner und den Zugang kontrollieren.
Nach einer Unterbrechung denselben Stand erneut prüfen. Hat sich das Projekt
geändert, zuerst in „Projekte“ die Liste aktualisieren und den Auftrag
neu laden. Beim Neuladen gehen ungespeicherte Eingaben verloren.

## Seriennummer oder Liste ausprobieren

Unter „Einzelkarte · Serienmodus ändern“ den Modus auswählen. Für diese
Probe genügt ein Testprojekt mit einem Nummernfeld für sechs Ziffern.

| Modus | Eingabe | Erwartung nach „Daten lokal prüfen (Enter)“ |
| --- | --- | --- |
| Einzel | **000123** direkt in das Feld eintragen. | Die Nummer bleibt bearbeitbar. |
| Fortlaufend | Nummernfeld wählen. „Aktuelle Nummer“ **000234** und „Schrittweite“ **2** eintragen. | Das Feld zeigt **000234**. Die Nummer wird nicht erhöht. |
| Liste | Nummernfeld wählen. „TXT / CSV laden“ anklicken. Eine Textdatei mit **000345** und **000346** in getrennten Zeilen öffnen. | Das Feld zeigt **000345**. Nur der erste Datensatz wurde geprüft. |
| Wieder Einzel | Unter „Modus“ die Option „Einzel“ wählen. | Die manuelle Eingabe **000123** ist wieder da. Erneut prüfen. |

Werte aus einer Serie oder Liste sind im Eingabefeld schreibgeschützt.
Zum Korrigieren „Aktuelle Nummer“ ändern oder die korrigierte Liste
neu laden. Für eine mehrspaltige CSV müssen die Spaltenüberschriften
den Feldkennungen entsprechen. Das gewählte Nummernfeld muss vorhanden sein.
Eine doppelte Zuordnung wird abgewiesen. Schlägt das Laden fehl,
wird die frühere Liste verworfen. Nach einem Wechsel des Nummernfelds
die Liste erneut laden.

## Prüfumfang anzeigen

Für ein geladenes, bearbeitbares Projekt direkt in „Karten kodieren“
unter „Weitere Projektaktionen“ auf „Prüfumfang anzeigen“ klicken.
Für die Vorschau aus der Analyse gehen Sie wie folgt vor.

1. „Karten untersuchen“ → „Transponderanalyse“ öffnen und „Prüfumfang im Projekt
   ansehen“ aufklappen.
2. Bei Bedarf über „Projekt wählen“ ein gespeichertes Testprojekt markieren
   und mit „← Zurück“ zur Analyse zurückkehren.
3. „Prüfumfang anzeigen“ wählen. Kontrollieren Sie die Anzahl der vorgesehenen
   Anwendungen, Dateien und Aufgaben. Bei einer Erweiterung werden nur neu
   hinzukommende Anwendungen gezählt. Der Karteninhalt bleibt unbekannt.

Die [Vorschau unter Hilfe](STARTSEITE-UND-EINSTELLUNGEN.md#lokale-projektvorschau)
funktioniert ebenfalls ohne Reader. Bei fehlender Vorschau Projekt und
Profilstände kontrollieren und die Liste neu laden.

## Einzelne Readerabfrage am freigegebenen Testplatz

Nur für eine gesondert zugelassene Prüfung. Ohne geeigneten Testplatz
diesen Abschnitt auslassen. Weder Kundenkarten noch fremde Karten verwenden.

1. Unter [„Ordner und Leser“](STARTSEITE-UND-EINSTELLUNGEN.md#ordner-und-leser-einrichten)
   „Installation prüfen“ wählen. Eine unerwartete Version oder geänderte Datei
   zuerst klären. RFiDGear muss ohne automatischen Projektstart eingerichtet sein.
2. Nach der [Auswahl von ELATEC oder FEIG](STARTSEITE-UND-EINSTELLUNGEN.md#elatec-oder-feig-in-rfidgear-einrichten)
   RFiDGear schließen. Genau eine freigegebene Testkarte
   auflegen. Unter „Karten untersuchen“ → „Transponderanalyse“ auf
   „Transponder erkennen“ klicken. Derselbe Befehl in der Kodierstation
   steht unter „Readerabfrage · optional“. Fehlt die Installation oder
   ist sie gesperrt, öffnet „Ordner und Leser“ die Einrichtung. Mit „← Zurück“
   kommen Sie wieder zu den Eingaben.
3. Die Rückfrage lesen. „Nein“ bricht vor der Abfrage ab. „Ja“ erlaubt
   einen einzelnen Scan. Studio kann dafür das geprüfte RFiDGear sichtbar
   mit externer Steuerung starten. Es sendet kein Projekt und keine Schlüssel.
4. Ergebnis ablesen und **RFiDGear selbst schließen**. Die externe
   Steuerung für diesen Start bleibt bis zum Schließen aktiv.
5. In der Kodierstation steht die letzte Abfrage mit Datum und Uhrzeit
   unter den Eingaben. Sie ist eine Momentaufnahme. Eine neue Abfrage
   ersetzt den vorigen Befund auch dann, wenn der Versuch fehlschlägt.
   Studio wiederholt sie nur nach erneutem Klick und Ihrer Bestätigung.
   Das Ergebnis der lokalen Eingabeprüfung bleibt davon unabhängig.

| Anzeige | Nächster Schritt |
| --- | --- |
| EINE KARTE ERKANNT | Den gemeldeten Typ prüfen. Ob die Karte leer, vollständig lesbar oder für das Projekt geeignet ist, bleibt offen. |
| KEINE KARTE GEMELDET | Verbindung und Kartenlage kontrollieren. Auch ein Lesefehler kann diese Anzeige verursachen. |
| MEHRERE KARTEN GEMELDET | Alle Karten entfernen und anschließend nur die freigegebene Testkarte auflegen. |
| INSTALLATION NICHT BESTÄTIGT | RFiDGear gegebenenfalls schließen. Unter „Ordner und Leser“ den Hinweis über den Schaltflächen prüfen. Nach der Korrektur erneut „Installation prüfen“ wählen. |
| KEIN READER | Verbindung prüfen und den Reader im Originalprogramm einrichten. |
| READER BELEGT | Laufenden Vorgang abwarten. Bei Bedarf anschließend selbst erneut prüfen. |
| KARTE NICHT BEURTEILBAR | Kartenlage und Reader überprüfen. Es liegt kein sicherer Befund vor. |
| ABFRAGE NICHT BESTÄTIGT | RFiDGear schließen und vor der nächsten Abfrage sicherstellen, dass kein Projekt automatisch startet. |
| READER NICHT VERFÜGBAR | Installation, laufende Instanzen und Reader-Einrichtung prüfen. Keinen Ersatzpfad wählen. |

## Fehler melden

Bitte nur Build, Prüfschritt, Schaltfläche, erwartete und tatsächliche
Meldung festhalten. Keine Kartenkennungen, Projektdateien, Passphrasen,
Vaults oder Schlüssel weitergeben.

[Technischer Prüfstand](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md) ·
[Arbeitsplatz](STARTSEITE-UND-EINSTELLUNGEN.md) ·
[Erstes Projekt](ERSTES-PROJEKT.md)
