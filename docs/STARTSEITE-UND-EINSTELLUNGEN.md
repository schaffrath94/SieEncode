# In SieEncode den Arbeitsplatz einrichten und weiterarbeiten

SieEncode Studio · Entwicklungsstand für 1.0

Diese Anleitung finden Sie auch unter „Einstellungen“ → „Mein Zugang“ → „Anleitungen für meinen Arbeitsplatz“ → „Übersicht und Einrichtung“.

Zum Üben führt [Das erste Projekt in SieEncode prüfen](ERSTES-PROJEKT.md) von der Einrichtung über die Schlüsselwahl bis zur Station und wieder zurück. In den Arbeitsplatzanleitungen heißt die Schaltfläche „Erstes Projekt ohne Karte prüfen“.

## Was möchten Sie tun?

| Aufgabe | So geht es |
| --- | --- |
| Ein Projekt aus der Liste wählen | Auf der „Übersicht“ direkt „Projekt auswählen“ anklicken. Ein bereits geöffneter Entwurf bleibt im Editor. |
| Einen Entwurf wieder aufnehmen | „Entwurf fortsetzen“ öffnet den laufenden Editor mit seinen Eingaben. Der Entwurf ist nur in der laufenden Sitzung verfügbar. Vor dem Schließen speichern. |
| Ein Projekt anlegen | „Neues Projekt“ führt zur [Profilwahl](GRUNDPROFILE.md). Fehlt ein Grundprofil, in der Standardansicht zuerst den Profilordner auswählen und speichern. |
| Ein gemeinsames Projekt öffnen | Den eigenen Zugang und den Gruppenstand unter „Mein Zugang“ prüfen. Eine Einladung allein erteilt keine Berechtigung. Bei einem ausgewählten Bibliotheksprojekt führt „Bibliotheksprojekt öffnen“ zum Editor. |
| Einen Kodierauftrag laden | „Projekt in Station laden“ öffnet das ausgewählte, geeignete Projekt, wenn noch keine Station geladen ist. „Kodierstation öffnen“ bringt Sie zur vorhandenen Station. Die Kartenaktion erfolgt separat. |
| Eine Karte untersuchen | „Transponderanalyse öffnen“ führt direkt zur [Analyse](KODIERSTATION-UND-ANALYSE.md). Das Öffnen startet keine Kartenaktion. |
| Schlüssel suchen | „Schlüsselbibliothek“ öffnet die [Bibliothek](SCHLUESSELBIBLIOTHEK-1.0.md). Der Zugriff wird in der Anwendung geprüft. |

## Zurück zur richtigen Stelle

- „Projekte“ und „Karten untersuchen“ in der Seitenleiste öffnen die zuletzt besuchte Unterseite des jeweiligen Bereichs. „Projekt auswählen“ führt auch bei offenem Editor direkt in die Bibliothek.
- „Einstellungen“ merkt sich den zuletzt gewählten Reiter in der laufenden Sitzung. „← Zurück“ folgt dem tatsächlichen Seitenverlauf. Der Hinweis am Zurück-Knopf nennt das Ziel. Das Wechseln eines Reiters innerhalb der Einstellungen erzeugt keinen weiteren Verlaufseintrag.
- Mit dem Schalter oben rechts wechseln Sie zwischen „Standardansicht“ und „Erweiterte Ansicht“. Eine bereits geöffnete Fachansicht bleibt beim Umschalten erreichbar. Der Wechsel übernimmt keine vorgemerkten Ordner oder Programmdateien.

## Ordner und Leser einrichten

1. Auf der Übersicht „Ordner und Leser“ wählen. Für die Projektbibliothek über „Ordner wählen“ den übergeordneten Projektordner auswählen. In der zweiten Zeile den gemeinsamen Profilordner festlegen. Diese Einstellungen gelten für das aktuelle Windows-Konto.
2. Vor dem Mastering unter „Sicherungsordner für Projekt-Vaults · bei Mastering erforderlich“ einen unabhängigen Ort außerhalb der Projektbibliothek vorsehen. Der Speicherort ersetzt keine getrennte Recovery-Sicherung.
3. „Einstellungen speichern“ übernimmt die Eingaben. Der Zusatz „ungespeichert“ am Reiter bleibt auch beim Wechsel der Seite erhalten. „Eingaben zurücksetzen“ verwirft nur die noch ungespeicherten Pfade. Bei einem unerreichbaren Projektordner die Verbindung wiederherstellen und „Projektbibliothek neu laden“ wählen. Unbekannte oder nicht erreichbare Bestände zuerst mit der zuständigen Person klären.
4. Fehlt RFiDGear, unter „RFiDGear-Integration“ die dafür vorgesehene Programmdatei über „Datei wählen“ auswählen. Falls vorhanden, lässt sie sich über „Gebündelte SieEncode Runtime verwenden“ übernehmen. Die Vorschau lässt die aktive Station unverändert. Erst speichern, dann den Leser einrichten.
5. „Reader-Einstellungen in RFiDGear öffnen“ wählen. In RFiDGear Anbieter und bei Bedarf den Port auswählen, dort speichern und RFiDGear schließen. „Leserkonfiguration neu prüfen“ liest die Einstellungen. Die Verbindung zu Leser und Karte muss separat geprüft werden.
6. Bei einem laufenden Vorgang oder bereitgestellten Datensatz bleiben Änderungen der Ordner und der aktiven Programmdatei bis zum Abschluss gesperrt. Zur [Kodierstation](KODIERSTATION-UND-ANALYSE.md) zurückkehren und den Status prüfen.

## Separates RFiDGear prüfen

Der optionale Test ist für die x64-Standardinstallation von RFiDGear 2.1.1 bestimmt. Für die tägliche Arbeit oder die Einrichtung des Readers ist er nicht erforderlich. Beide Kartenstationen verwenden weiter SieEncode.Runtime.

1. Den Schalter oben rechts auf „Erweiterte Ansicht“ stellen und „Hilfe“ öffnen.
2. Unter „Werkzeuge · Experten“ auf „Separates RFiDGear prüfen“ klicken. Studio prüft 281 Programmdateien und 22 Dateien im gemeinsamen Erweiterungsordner. Zum reinen Dateiabgleich können Sie das Fenster jetzt schließen.
3. Für den Statustest RFiDGear schließen, den Reader abziehen und sicherstellen, dass RFiDGear beim Öffnen kein Projekt automatisch lädt. Erst danach das Bestätigungsfeld markieren.
4. „RFiDGear zum Statustest starten“ anklicken. Das separat installierte Programm öffnet sich sichtbar. Warten Sie auf „Statustest bestanden“. Der Test überträgt weder Schlüssel noch ein Projekt.
5. **RFiDGear selbst schließen.** Die externe Steuerung für diesen Start endet erst dann. Danach können Sie das Studio-Prüffenster schließen und den Reader wieder anschließen.

Bei „Installation nicht bestätigt“ unterbleibt der Start. Lassen Sie vorhandene Dateien und Erweiterungen unverändert. Eine andere Version oder zusätzliche Erweiterungen müssen vor einem solchen Test geprüft werden. Bei „Statustest nicht bestanden“ das geöffnete RFiDGear schließen. Weitere Hinweise enthält der [Prüfbericht](design/RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md).

### Lokale Projektvorschau

Für diese Vorschau brauchen Sie weder ein installiertes RFiDGear noch einen Reader oder einen entsperrten Vault. Sie ist im Entwicklungsstand verfügbar.

1. Unter „Projekte“ ein gespeichertes, bearbeitbares Projekt wählen. Änderungen im Editor zuerst speichern.
2. „Erweiterte Ansicht“ einschalten. **Hilfe → Werkzeuge · Experten → Separates RFiDGear prüfen** öffnen.
3. „Lokale Projektvorschau“ aufklappen. Das Bestätigungsfeld für den Statustest bleibt frei. Auch bei „Installation nicht bestätigt“ ist die Vorschau nutzbar.
4. Die Anzahl der Anwendungen, Dateien und Prüfaufgaben prüfen. Bei einer Erweiterung zählt Studio nur neu hinzukommende Anwendungen. Eine Anwendung mit zwei Dateien ergibt fünf Aufgaben. Dazu gehören die UID-Prüfung, zwei Prüfungen der Anwendung und je eine Prüfung pro Datei.
5. Den Dialog schließen. Weder der Inhalt der Karte noch eine Zugriffsberechtigung wurde geprüft.

Bei einer veralteten Auswahl die Projektliste aktualisieren, das Projekt neu wählen und den Dialog erneut öffnen. Stimmen die Profilstände nicht überein, zuerst im Projekteditor die gebundenen Versionen prüfen. [Technische Grenzen und Prüfergebnisse](design/RFIDGEAR-PRUEFUMFANG-2026-12-27.md)

## Zugang und Zuständigkeit

- **Teammitglied** – Unter „Mein Zugang“ den persönlichen Zugang einrichten oder den vorhandenen verwenden. Die [Anleitung für Offline-Gruppen](OFFLINE-GRUPPEN-SCHNELLSTART.md) beschreibt den sicheren Abgleich von Einladung und signiertem Gruppenstand.
- **Hauptverwaltung** – Unter „Verwaltung und Recovery“ mit „Schlüssel, Kunden und Gruppen verwalten“ die [Teamverwaltung](design/TEAMVERWALTUNG-ABNAHME-1.0.md) öffnen.
- **Bevollmächtigte Person** – Unter „Verwaltung und Recovery“ mit „Meinen Gruppenverwaltungsplatz öffnen“ die Vollmacht anfordern oder im freigegebenen Umfang arbeiten. Eine sichtbare Schaltfläche erteilt keine Rechte.

## Kurze Bedienprobe ohne Karte

Nur in einem isolierten Testprofil mit einem synthetischen Grundprofil und Testordnern durchführen. Die Probe erfordert weder eine Anmeldung am Server noch echte Schlüssel.

1. Den gespeicherten Projektordner merken. Im Reiter „Ordner und Leser“ einen anderen Testpfad eintragen. **Nicht speichern.**
2. „Übersicht“ anklicken und über „Einstellungen“ zurückkehren. Die Eingabe muss noch da sein. „Eingaben zurücksetzen“ muss den ursprünglichen Pfad wiederherstellen.
3. „Verwaltung und Recovery“ wählen, „Hilfe“ öffnen und „← Zurück“ drücken. Prüfen, ob derselbe Reiter angezeigt wird. Keine Verwaltungsaktion auslösen.
4. Über „Übersicht“ ein neues Projekt mit Testprofil beginnen. Einen erfundenen Projektnamen eintragen. Zur Übersicht gehen und „Entwurf fortsetzen“ wählen. Der Name muss unverändert sein.
5. Über die Übersicht die Transponderanalyse öffnen. Es darf keine Abfrage anlaufen. Über „Projekte“ zum Entwurf zurückkehren. Ergebnis, Ansichtsmodus, Fenstergröße und Windows-Skalierung dokumentieren. Rückmeldungen nur mit synthetischen Daten und ohne Schlüssel oder Passphrasen abgeben.
