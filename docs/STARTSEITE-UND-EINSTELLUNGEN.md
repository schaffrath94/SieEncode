# In SieEncode den Arbeitsplatz einrichten und weiterarbeiten

SieEncode Studio · Entwicklungsstand für 1.0

Diese Anleitung finden Sie auch unter „Einstellungen“ → „Mein Zugang“ → „Anleitungen für meinen Arbeitsplatz“ → „Übersicht und Einrichtung“.

„Hilfe & Tour“ oben rechts führt zum passenden Schritt. In der Kodierstation
erklären Schritt 8 und 9 die [Einzelkarte und die Serienprüfung](KODIERSTATION-UND-ANALYSE.md#eingaben-lokal-prüfen).
Für die ersten zehn Schritte benötigen Sie weder Reader noch Testkarte.

Zum Üben führt [Das erste Projekt in SieEncode prüfen](ERSTES-PROJEKT.md) von der Einrichtung über die Schlüsselwahl bis zur Station und wieder zurück. In den Arbeitsplatzanleitungen heißt die Schaltfläche „Erstes Projekt ohne Karte prüfen“.

## Was möchten Sie tun?

| Aufgabe | So geht es |
| --- | --- |
| Ein Projekt aus der Liste wählen | Auf der „Übersicht“ direkt „Projekt auswählen“ anklicken. Ein bereits geöffneter Entwurf bleibt im Editor. |
| Einen Entwurf wieder aufnehmen | „Entwurf fortsetzen“ öffnet den laufenden Editor mit seinen Eingaben. Der Entwurf ist nur in der laufenden Sitzung verfügbar. Vor dem Schließen speichern. |
| Ein Projekt anlegen | „Neues Projekt“ führt zur [Profilwahl](GRUNDPROFILE.md). Fehlt ein Grundprofil, in der Standardansicht zuerst den Profilordner auswählen und speichern. |
| Ein gemeinsames Projekt öffnen | Den eigenen Zugang und den Gruppenstand unter „Mein Zugang“ prüfen. Eine Einladung allein erteilt keine Berechtigung. Bei einem ausgewählten Bibliotheksprojekt führt „Bibliotheksprojekt öffnen“ zum Editor. |
| Einen Kodierauftrag laden | „Projekt in Station laden“ öffnet das ausgewählte, geeignete Projekt, wenn noch keine Station geladen ist. „Kodierstation öffnen“ bringt Sie zur vorhandenen Station. „Daten lokal prüfen (Enter)“ prüft Projekt und Eingaben zusammen. |
| Eine Karte untersuchen | „Transponderanalyse öffnen“ führt direkt zur [Analyse](KODIERSTATION-UND-ANALYSE.md). Das Öffnen startet keine Kartenaktion. |
| Schlüssel suchen | „Schlüsselbibliothek“ öffnet die [Bibliothek](SCHLUESSELBIBLIOTHEK-1.0.md). Der Zugriff wird in der Anwendung geprüft. |

## Zurück zur richtigen Stelle

- „Projekte“ und „Karten untersuchen“ in der Seitenleiste öffnen die zuletzt besuchte Unterseite des jeweiligen Bereichs. „Projekt auswählen“ führt auch bei offenem Editor direkt in die Bibliothek.
- „Einstellungen“ merkt sich den zuletzt gewählten Reiter in der laufenden Sitzung. „← Zurück“ folgt dem tatsächlichen Seitenverlauf. Der Hinweis am Zurück-Knopf nennt das Ziel. Das Wechseln eines Reiters innerhalb der Einstellungen erzeugt keinen weiteren Verlaufseintrag.
- Mit dem Schalter oben rechts wechseln Sie zwischen „Standardansicht“ und „Erweiterte Ansicht“. Eine bereits geöffnete Fachansicht bleibt beim Umschalten erreichbar. Der Wechsel übernimmt keine vorgemerkten Ordner oder Programmdateien.

## Ordner und Leser einrichten

1. Auf der Übersicht „Ordner und Leser“ wählen. Für die Projektbibliothek über „Ordner wählen“ den übergeordneten Projektordner auswählen. In der zweiten Zeile den gemeinsamen Profilordner festlegen. Diese Einstellungen gelten für das aktuelle Windows-Konto.
2. Falls ein Sicherungsordner vorgesehen ist, einen unabhängigen Ort außerhalb der Projektbibliothek vorsehen. Der Speicherort ersetzt keine getrennte Recovery-Sicherung. Mastering ist in diesem Stand gesperrt.
3. „Einstellungen speichern“ übernimmt die Eingaben. Der Zusatz „ungespeichert“ am Reiter bleibt auch beim Wechsel der Seite erhalten. „Eingaben zurücksetzen“ verwirft nur die noch ungespeicherten Pfade. Bei einem unerreichbaren Projektordner die Verbindung wiederherstellen und „Projektbibliothek neu laden“ wählen. Unbekannte oder nicht erreichbare Bestände zuerst mit der zuständigen Person klären.
4. Im Abschnitt „RFiDGear-Integration“ auf „Installation prüfen“ klicken. Studio prüft die unterstützte separate x64-Installation im Standardordner. Es startet dabei kein Programm. Der Pfad ist schreibgeschützt. Frühere Einstellungen zur gebündelten Runtime werden ignoriert. Für Projektarbeit und lokale Vorschauen können Sie ohne RFiDGear weiterarbeiten.
5. RFiDGear schließen. Am freigegebenen Testplatz ohne Karte und ohne automatischen Projektstart „Reader-Einstellungen in RFiDGear öffnen“ wählen. „Ja“ startet RFiDGear. Folgen Sie dort der [Einrichtung für Ihren Reader](#elatec-oder-feig-in-rfidgear-einrichten).
6. Der Dateiabgleich bestätigt weder eine Verbindung zum Reader noch eine Karte. Für den getrennten Versuch gilt die [Anleitung zur einmaligen Readerabfrage](KODIERSTATION-UND-ANALYSE.md#einzelne-readerabfrage-am-freigegebenen-testplatz).

### ELATEC oder FEIG in RFiDGear einrichten

Diese Schritte beziehen sich auf die deutsche Oberfläche von RFiDGear 2.3.0.
Verwenden Sie **einen Reader pro Arbeitsplatz**. Lassen Sie das Lesefeld leer.

1. Im RFiDGear-Hauptfenster **„Extras“ → „Einstellungen...“** wählen.
   Im Reiter **„Kartenleser Einstellungen“** das Feld
   **„Verfügbare Kartenleseranbieter“** öffnen.
2. Wählen Sie die passende Zeile der Tabelle. Der Eintrag „SAM-Leser“
   ist für ein separates Sicherheitsmodul bestimmt. Lassen Sie ihn und
   die Schlüsselvorgaben unverändert.
3. **„Verbinden“** wählen und „Kartenleser Status“ prüfen. Ist die
   Verbindung nicht eindeutig, **„Abbrechen“** wählen und die Zuordnung
   klären. Bei der Einrichtung keine Karte auflegen.
4. Bei korrekter Zuordnung **„Speichern + Schließen“** wählen. Dann das
   RFiDGear-Hauptfenster schließen. Die [einzelne Readerabfrage](KODIERSTATION-UND-ANALYSE.md#einzelne-readerabfrage-am-freigegebenen-testplatz)
   ist ein eigener Test. Die Einrichtung erlaubt noch keine Kodierung.

| Gerät | Anbieter | Worauf Sie achten sollten |
| --- | --- | --- |
| ELATEC TWN4 | „Elatec TWN4“ | Nur bei Bedarf die für dieses Gerät hinterlegten Werte für „Com Port“ und „Baudrate“ verwenden. |
| FEIG ID CPR30pro oder unterstützter Vorgänger | „PCSC“ | Unter „Gefundene PC/SC-Lesegeräte“ genau den Eintrag des Kartenlesers wählen. Windows muss das Gerät über den zugehörigen PC/SC-Treiber anbieten. |

**FEIG fehlt oder der falsche Reader ist ausgewählt.** Prüfen Sie die Auswahl
auch nach einem Gerätewechsel. RFiDGear kann den ersten Listeneintrag
vorauswählen. Fehlt der FEIG, die Einrichtung abbrechen und Treiber und
Betriebsart prüfen lassen. Bei einer PC/SC-Warnung im Remotedesktop die
Einrichtung direkt am Testrechner vornehmen.

Die Hardwareabnahme für SieEncode 1.0 steht für alle drei Reader aus.

## Separates RFiDGear prüfen

Dieser zusätzliche Statustest ist für das geprüfte Original RFiDGear 2.3.0 (x64) bestimmt. Beide Stationen nutzen ausschließlich die separate Installation. Bei einem anderen oder geänderten Paket bleibt der Zugriff gesperrt.

1. Den Schalter oben rechts auf „Erweiterte Ansicht“ stellen und „Hilfe“ öffnen.
2. Unter „Werkzeuge · Experten“ auf „Separates RFiDGear prüfen“ klicken. Studio prüft alle 149 Programmdateien und kontrolliert, ob zusätzliche Erweiterungen vorhanden sind. Zum reinen Dateiabgleich können Sie das Fenster jetzt schließen.
3. Für den Statustest RFiDGear schließen, den Reader abziehen und sicherstellen, dass RFiDGear beim Öffnen kein Projekt automatisch lädt. Erst danach das Bestätigungsfeld markieren.
4. „RFiDGear zum Statustest starten“ anklicken. Das separat installierte Programm öffnet sich sichtbar. Warten Sie auf „Statustest bestanden“. Der Test überträgt weder Schlüssel noch ein Projekt.
5. **RFiDGear selbst schließen.** Die externe Steuerung für diesen Start endet erst dann. Danach können Sie das Studio-Prüffenster schließen und den Reader wieder anschließen.

Bei „Installation nicht bestätigt“ unterbleibt der Start. Unter „Ordner und Leser“ steht der Grund direkt über den Schaltflächen für den Reader. Lassen Sie vorhandene Dateien und Erweiterungen unverändert. Das Originalpaket 2.3.0 enthält keine Erweiterungen. Auch der separat angebotene „Card Check Assistant“ gehört derzeit nicht zum geprüften Umfang. Bei einer Abweichung die zuständige Betreuung um Prüfung bitten. Nach der Korrektur unter „Ordner und Leser“ wieder „Installation prüfen“ wählen. Diese Prüfung startet weder RFiDGear noch den Reader. Bei „Statustest nicht bestanden“ das geöffnete RFiDGear schließen. Weitere Hinweise enthält der [Prüfbericht](design/RFIDGEAR-230-2026-12-28.md).

### Lokale Projektvorschau

Für diese Vorschau brauchen Sie weder ein installiertes RFiDGear noch einen Reader oder einen entsperrten Vault. Sie ist im Entwicklungsstand verfügbar.

1. Unter „Projekte“ ein gespeichertes, bearbeitbares Projekt wählen. Änderungen im Editor zuerst speichern.
2. „Erweiterte Ansicht“ einschalten. **Hilfe → Werkzeuge · Experten → Separates RFiDGear prüfen** öffnen.
3. „Lokale Projektvorschau“ aufklappen. Das Bestätigungsfeld für den Statustest bleibt frei. Auch bei „Installation nicht bestätigt“ ist die Vorschau nutzbar.
4. Die Anzahl der Anwendungen, Dateien und Prüfaufgaben prüfen. Bei einer Erweiterung zählt Studio nur neu hinzukommende Anwendungen. Eine Anwendung mit zwei Dateien ergibt fünf Aufgaben. Dazu gehören die UID-Prüfung, zwei Prüfungen der Anwendung und je eine Prüfung pro Datei.
5. Den Dialog schließen. Weder der Inhalt der Karte noch eine Zugriffsberechtigung wurde geprüft.

Bei einer veralteten Auswahl die Projektliste aktualisieren, das Projekt neu wählen und den Dialog erneut öffnen. Stimmen die Profilstände nicht überein, zuerst im Projekteditor die gebundenen Versionen prüfen.

Über „Karten untersuchen“ → „Projektvorgaben“ lässt sich derselbe
[Prüfumfang mit Anwendungen und Dateien](KODIERSTATION-UND-ANALYSE.md#prüfumfang-anzeigen)
durchsehen. Im Standardmodus öffnet sich die Transponderanalyse direkt.
In der erweiterten Ansicht können Sie zusätzlich zu „Prüfung und Abnahme“ wechseln.

## Zugang und Zuständigkeit

- **Teammitglied** – Unter „Mein Zugang“ den persönlichen Zugang einrichten oder den vorhandenen verwenden. Die [Anleitung für Offline-Gruppen](OFFLINE-GRUPPEN-SCHNELLSTART.md) beschreibt den sicheren Abgleich von Einladung und signiertem Gruppenstand.
- **Hauptverwaltung** – Unter „Verwaltung und Recovery“ mit „Schlüssel, Kunden und Gruppen verwalten“ die [Teamverwaltung](SCHLUESSELBIBLIOTHEK-1.0.md#ich-ordne-personen-und-gruppen-zu) öffnen.
- **Bevollmächtigte Person** – Unter „Verwaltung und Recovery“ mit „Meinen Gruppenverwaltungsplatz öffnen“ die Vollmacht anfordern oder im freigegebenen Umfang arbeiten. Eine sichtbare Schaltfläche erteilt keine Rechte.

## Kurze Bedienprobe ohne Karte

Nur in einem isolierten Testprofil mit einem synthetischen Grundprofil und Testordnern durchführen. Die Probe erfordert weder eine Anmeldung am Server noch echte Schlüssel.

1. Den gespeicherten Projektordner merken. Im Reiter „Ordner und Leser“ einen anderen Testpfad eintragen. **Nicht speichern.**
2. „Übersicht“ anklicken und über „Einstellungen“ zurückkehren. Die Eingabe muss noch da sein. „Eingaben zurücksetzen“ muss den ursprünglichen Pfad wiederherstellen.
3. „Verwaltung und Recovery“ wählen, „Hilfe“ öffnen und „← Zurück“ drücken. Prüfen, ob derselbe Reiter angezeigt wird. Keine Verwaltungsaktion auslösen.
4. Über „Übersicht“ ein neues Projekt mit Testprofil beginnen. Einen erfundenen Projektnamen eintragen. Zur Übersicht gehen und „Entwurf fortsetzen“ wählen. Der Name muss unverändert sein.
5. Über die Übersicht die Transponderanalyse öffnen. Es darf keine Abfrage anlaufen. Über „Projekte“ zum Entwurf zurückkehren. Ergebnis, Ansichtsmodus, Fenstergröße und Windows-Skalierung dokumentieren. Rückmeldungen nur mit synthetischen Daten und ohne Schlüssel oder Passphrasen abgeben.
