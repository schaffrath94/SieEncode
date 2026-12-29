# Kodierstation und Transponderanalyse

Interne Entwicklungsprüfung · 29.12.2026 · Noch keine Weitergabe an Kollegen

| Ziel | Einstieg | Was das Ergebnis aussagt |
| --- | --- | --- |
| Eingaben prüfen | „Karten kodieren“ | Studio kann die Daten lokal aufbereiten. |
| Projekt untersuchen | „Karten untersuchen“ → „Projektvorgaben“ | Die geplanten Anwendungen, Dateien, Größen und Rechte. |
| Testkarte erkennen | „Transponder erkennen“ nach ausdrücklicher Bestätigung | Eine Momentaufnahme des Readers mit Kartentyp und optionaler UID-Anzeige. |
| Zwei Abfragen vergleichen | „Als Referenz übernehmen“ und erneut „Transponder erkennen“ | Stimmen Kennung und Typcode der beiden Abfragen überein? |

**Ein Lesebefund ist keine Schreibfreigabe.** Die vollständige Auflistung von
Anwendungen und Dateien, der Vergleich mit den Projektvorgaben, die Schlüsselübergabe und das
Schreiben sind in diesem Stand gesperrt. Verwenden Sie für die beiden ersten
Schritte ausschließlich erfundene Daten. Lassen Sie den Reader abgezogen.

Die Bilder stammen aus der automatischen Bedienprüfung mit erfundenem
Projekt und simuliertem Reader. Die Versionszeile im Testfenster ist keine
Releasebezeichnung. Sie können [das Projekt](#prüfumfang-anzeigen),
[die Karteninfo](#karteninfo-und-kennung-ansehen) und
[den Vergleich](#zwei-abfragen-vergleichen) getrennt nachschlagen.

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

1. „Karten untersuchen“ → „Transponderanalyse“ öffnen. Links
   **„Projektvorgaben“** auswählen. Dafür brauchen Sie weder Reader noch Vault-Zugang.
2. Bei Bedarf **„Projekt wählen“** anklicken, ein gespeichertes Testprojekt
   markieren und mit „← Zurück“ zu den Vorgaben zurückkehren.
3. **„Prüfumfang anzeigen“** wählen. Prüfen Sie Projektname, Anzahl der
   Anwendungen, Dateien und geplanten Aufgaben. Bei einer Erweiterung werden
   nur die hinzukommenden Anwendungen angezeigt.
4. Links eine Anwendung über ihre Kennung (AID) auswählen. Sie sehen
   Schlüsseltyp, Anzahl der Schlüsselplätze und Berechtigungsbits.
   Oben rechts über **„Standardansicht“** zur erweiterten Ansicht wechseln.
   Jetzt sind die vier Berechtigungen einzeln aufgeschlüsselt.
5. Die AID aufklappen und eine Datei auswählen oder direkt rechts auf ihre
   Dateischaltfläche klicken. Prüfen Sie Dateinummer, Dateityp, Größe in Byte,
   Kommunikation und die vier Rechte. „Platz“ bezeichnet die Nummer eines
   Schlüssels in dieser Anwendung.
6. Nach einer Änderung wieder **„Projektvorgaben“** und **„Vorgaben aktualisieren“**
   wählen. Bei einer veralteten Auswahl die Projektliste aktualisieren und
   das Projekt erneut wählen. Die Vorschau zeigt nur den gespeicherten Stand.

**„PROJEKT · SOLLWERTE“** gilt auch dann, wenn oben ein Readerbefund steht.
Es wurden keine Dateien auf der Karte gesucht. Auf zwei Anwendungen darf
es dieselbe Dateinummer geben. Prüfen Sie immer auch die AID im Titel.

<details>
<summary>Anwendung und Dateischaltflächen im Testprojekt</summary>

![Unter Projektvorgaben ist eine AID ausgewählt. Rechts stehen die drei Dateischaltflächen.](images/analysis/02-anwendung.png)

</details>

<details>
<summary>Größe, Kommunikation und vier Zugriffsrechte der ausgewählten Datei</summary>

![Unter PROJEKT · SOLLWERTE stehen die vier Schlüsselplätze für die gewählte Datei.](images/analysis/03-datei.png)

</details>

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
| MEHRERE KENNUNGEN GEMELDET | Genau eine Testkarte auflegen. Auch ein einzelner Transponder kann mehrere Kennungen melden. Studio wählt keine davon aus. |
| INSTALLATION NICHT BESTÄTIGT | RFiDGear gegebenenfalls schließen. Unter „Ordner und Leser“ den Hinweis über den Schaltflächen prüfen. Nach der Korrektur erneut „Installation prüfen“ wählen. |
| KEIN READER | Verbindung prüfen und den Reader im Originalprogramm einrichten. |
| READER BELEGT | Laufenden Vorgang abwarten. Bei Bedarf anschließend selbst erneut prüfen. |
| KARTE NICHT BEURTEILBAR | Kartenlage und Reader überprüfen. Es liegt kein sicherer Befund vor. |
| ABFRAGE NICHT BESTÄTIGT | RFiDGear schließen und vor der nächsten Abfrage sicherstellen, dass kein Projekt automatisch startet. |
| READER NICHT VERFÜGBAR | Installation, laufende Instanzen und Reader-Einrichtung prüfen. Keinen Ersatzpfad wählen. |

## Karteninfo und Kennung ansehen

1. Nach der [einzelnen Readerabfrage](#einzelne-readerabfrage-am-freigegebenen-testplatz)
   links **„Karteninfo“** wählen. Oben stehen Zeitpunkt und Ergebnis.
   Die Anzeige bleibt nach dem Abnehmen der Karte als letzte Abfrage
   stehen. Sie aktualisiert sich nur auf Anforderung.
2. **„Chip und Speicher“** trennt die Größenklasse aus dem Typcode vom
   freien Speicher. Die Angabe „4K“ sagt nichts darüber aus, wie viele Byte
   noch verfügbar sind. **„Anwendungen und Dateien“** zeigt, ob Angaben
   zur Belegung vorliegen. „Nicht ausgelesen“ lässt die Belegung offen.
3. Nur vor Blicken geschützt unter „Karteninfo“ **„UID 15 s anzeigen“**
   wählen. „Reader“ zeigt die empfangene Reihenfolge in Hexadezimal.
   **„Bytefolge umkehren“** dreht nur die Darstellung um. So können Sie
   Serviceprogramme vergleichen, die dasselbe Feld anders herum anzeigen.
   Führende Nullen bleiben erhalten. Nicht abfotografieren oder weitergeben.
4. **„UID ausblenden“** oder eine andere Ansicht wählen. Beim Wechsel in
   ein anderes Fenster verschwindet die Anzeige ebenfalls. Die UID steht
   nach der Abfrage bis zu zwei Minuten zum Einblenden zur Verfügung.
   Beim Verlassen der Seite wird sie verworfen. Die Abfrage aus der
   Kodierstation bietet keine UID-Anzeige.

![Synthetische Karteninfo mit Typcode und Länge. Die UID bleibt verdeckt.](images/analysis/01-karteninfo.png)

## Zwei Abfragen vergleichen

1. Nach der ersten Einzelabfrage unter **„Karteninfo“** auf
   **„Als Referenz übernehmen“** klicken. Die Kennung darf verdeckt bleiben.
2. Auf „Abfragen vergleichen“ wird eine zweite Abfrage angefordert.
   Dieselbe oder eine andere freigegebene Testkarte auflegen. Oben
   **„Transponder erkennen“** auswählen, bestätigen und RFiDGear nach der
   Abfrage wieder schließen. Es gibt keine automatische Wiederholung.
3. Unter **„Abfragen vergleichen“** Kennung, Typcode und Länge prüfen.
   Bleibt das Lesefeld leer, gibt es mehrere Kennungen oder scheitert die
   Abfrage, bleibt die Referenz erhalten. Es gibt dann kein Vergleichsergebnis.
   Die Bytefolge des Readers zählt auch nach einer umgekehrten Anzeige.
4. **„Referenz ersetzen“** macht den neuesten Einzelbefund zur Grundlage
   des nächsten Vergleichs. **„Referenz entfernen“** behält den letzten
   Befund. **„Befund verwerfen“** entfernt beides aus der aktuellen Sitzung.
   Auch das Verlassen der Transponderanalyse beendet den Vergleich.

Gleiche UIDs belegen weder die Echtheit noch den Inhalt einer Karte.
Ein Transponder kann bei erneuter Vorlage auch eine andere Kennung melden.
Ein Vergleich mit den Sollwerten des Projekts und ein unabhängiges Rücklesen
stehen noch aus.

<details>
<summary>Vergleich zweier unterschiedlicher Testantworten</summary>

![Eine abweichende UID und ein unbekannter Typ werden getrennt angezeigt.](images/analysis/04-vergleich.png)

</details>

## Fehler melden

Bitte nur Build, Prüfschritt, Schaltfläche, erwartete und tatsächliche
Meldung festhalten. Keine Kartenkennungen, Projektdateien, Passphrasen,
Vaults oder Schlüssel weitergeben.

[Technischer Prüfstand](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md) ·
[Arbeitsplatz](STARTSEITE-UND-EINSTELLUNGEN.md) ·
[Erstes Projekt](ERSTES-PROJEKT.md)
