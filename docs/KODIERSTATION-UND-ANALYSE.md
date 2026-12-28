# Kodierstation und Transponderanalyse

Interne Entwicklungsprüfung · 28.12.2026 · Noch keine Weitergabe an Kollegen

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
2. Falls der Zugang fehlt, das Testprojekt entsperren. „Projekt prüfen“
   wählen und etwaige Hinweise zu Vorlage oder Berechtigung bearbeiten.
   Eine fehlende Readerinstallation hindert Sie nicht an der lokalen Prüfung.
3. Unter „Kartendaten lokal prüfen“ die Pflichtfelder ausfüllen. Bei sechs
   Stellen eignet sich zum Beispiel **000123**. „Daten lokal prüfen (Enter)“
   drücken.
4. Bei „DATEN LOKAL GEPRÜFT“ die Anzahl der Nutzdatenblöcke und Bytes ablesen.
   Studio hat weder eine Datei für den Reader bereitgestellt noch eine
   Seriennummer verbraucht. Eine Änderung der Werte hebt das Ergebnis auf.
5. Ändern Sie eine Stelle. Prüfen Sie, ob „EINGABEN PRÜFEN“ erscheint.
   Stellen Sie den alten Wert wieder her und prüfen Sie erneut.

## Prüfumfang anzeigen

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
   nutzt dieselbe Abfrage.
3. Die Rückfrage lesen. „Nein“ bricht vor der Abfrage ab. „Ja“ erlaubt
   einen einzelnen Scan. Studio kann dafür das geprüfte RFiDGear sichtbar
   mit externer Steuerung starten. Es sendet kein Projekt und keine Schlüssel.
4. Ergebnis ablesen und **RFiDGear selbst schließen**. Die externe
   Steuerung für diesen Start bleibt bis zum Schließen aktiv.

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
