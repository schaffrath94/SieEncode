# SieEncode 1.0 · Schlüsselbibliothek bedienen

Entwicklungsstand für interne Tests. Verwenden Sie nur erfundene Kunden und
Testschlüssel. Für die folgenden Schritte brauchen Sie weder Reader noch Karte.

## Welchen Einstieg brauche ich?

- Einen Schlüssel finden oder eine freigegebene Version nachsehen
  → Links „Schlüsselbibliothek“ öffnen. Ein Projekt ist dafür nicht nötig.
- Kunden oder Schlüssel anlegen und Versionen pflegen
  → „Schlüsselbibliothek“ → „Kunden und Schlüssel verwalten“.
- Personen, Geräte, Gruppen oder Kundenrechte ändern
  → „Einstellungen“ → „Verwaltung und Recovery“ →
  „Ich verwalte Personen und Gruppen · Hauptverwaltung“ →
  „Schlüssel, Kunden und Gruppen verwalten“.
- Schlüssel einem neuen Projekt zuordnen
  → „Neues Projekt“ → bei mehreren Grundprofilen „Mit dieser Variante starten“
  → „Schlüssel aus Bibliothek wählen“.

Bei einer leeren Bibliotheksauswahl hilft „Zugang einrichten“ dem Teammitglied.
Nur wer das Team verwaltet, wählt „Hauptverwaltung öffnen“.

## Ich trete einem bestehenden Team bei

1. Öffnen Sie „Einstellungen“ → „Mein Zugang“. Auch „Zugang einrichten“ in
   der Schlüsselbibliothek führt hierher. Der Projektordner darf noch fehlen.
2. Unter „1 · Mein persönlicher Vault-Zugang“ wählen Sie „Persönlichen Zugang
   einrichten“ und einmalig „Neue persönliche Identität anlegen“. Haben Sie
   bereits einen Zugang, wählen Sie „Eigenen Zugang ansehen / Einladung
   exportieren“. Bei mehreren gleichnamigen Einträgen den vollständigen
   Fingerabdruck des vorgesehenen Zugangs vergleichen.
3. Über „Öffentliche Einladung exportieren“ die Datei `.recipient.json`
   speichern und nur diese an die Hauptverwaltung geben. Den Fingerabdruck
   über einen zweiten Weg bestätigen. Die Hauptverwaltung ordnet das Gerät
   Ihrer Person und den Gruppen zu, speichert signiert und sendet Ihnen
   den öffentlichen Gruppenstand `.group-enrollment.json`.
4. Unter „2 · Teamzugriff und Offline-Gruppen“ → „Ersten Gruppenstand
   registrieren“ diese Datei auswählen. Bibliotheks-ID und **Fingerabdruck
   der Hauptverwaltung** unabhängig bestätigen lassen. Der Fingerabdruck
   aus Schritt 3 gehört zu Ihrem Gerät. Hier brauchen Sie die 64 Hex-Zeichen
   der Verwaltung. Bei einem Widerspruch abbrechen und mit der Verwaltung klären.
5. „Zentrale Schlüsselbibliothek · einmalige Verbindung“ nur mit einer
   bereitgestellten HTTPS-Adresse und dem unabhängig bestätigten Fingerabdruck
   des Serverzertifikats ausfüllen. Den Abgleich bestätigen und „Verwaltung
   registrieren“ wählen. Eine spätere Änderung des Fingerabdrucks im Dialog
   erfordert eine neue Bestätigung.
6. Öffnen Sie „Meine Geräte und Gruppen“. Prüfen Sie mit dem Team, ob Person,
   Gerät, Gruppen, Kundenfreigaben und Rechte stimmen. Für die Schlüsselbibliothek
   braucht der Arbeitsplatz zusätzlich den verschlüsselten Bestand. Weder Registrierung
   noch gemeinsamer Projektordner liefern diesen automatisch.
7. „Schlüsselbibliothek öffnen“ wählen. Gruppe und bei mehreren Geräten den
   eigenen Zugang wählen. „Aktualisieren“ prüft den verfügbaren Bestand.
   Erst bei sichtbarem Katalog ist der lokale Zugriff nachgewiesen.

### Wenn sich die Gruppen oder ein Gerät ändern

Für dieselbe Bibliotheks-ID unter „Mein Zugang“ → „Aktualisierten Gruppenstand
importieren“ die neue signierte Datei öffnen. Im Vergleich „Mein Zugang“ den
bisherigen und den vorgeschlagenen Stand je Gerät prüfen. „Alle Personen und
Rechte“ zeigt auch Vollmachten, Recovery und Kundenfreigaben. Bei Unklarheiten
„Abbrechen“ wählen. Andernfalls die Übernahme bestätigen und „Geprüften Stand
übernehmen“ wählen. Das ändert die lokale Registrierung. Alte Offline-Kopien
bleiben möglicherweise zugänglich. Die Verwaltung muss betroffene Bestände
und Projekt-Vaults gesondert prüfen.

„Status neu prüfen“ liest die vorhandenen lokalen Daten erneut. Fehlt das
Gerät, zuerst Fingerabdruck und Zuordnung mit der Hauptverwaltung klären.
Eine neue Hauptverwaltung oder ein weiterer persönlicher Zugang hilft dabei
nicht. Bei einer **anderen** Bibliotheks-ID „Weitere Gruppenbibliothek“ →
„Weitere Bibliothek registrieren“ verwenden.

### Wie öffne ich das erste Teamprojekt?

1. „Ordner und Leser einrichten“ führt zum Reiter „Ordner und Leser“.
   Gemeinsamen Projekt- und Profilordner einstellen und „Einstellungen
   speichern“ wählen. Ist das Netzlaufwerk vorübergehend getrennt, nach
   Wiederverbindung „Projektbibliothek neu laden“ wählen.
2. Die Schlüsselbibliothek funktioniert ohne Reader. Für eine gesonderte
   Testabfrage zuerst [„Installation prüfen“](STARTSEITE-UND-EINSTELLUNGEN.md#ordner-und-leser-einrichten)
   wählen. „Reader-Einstellungen in RFiDGear öffnen“ startet das separate
   Original nach Bestätigung. Nach dem Speichern RFiDGear schließen.
   Die Prüfung einer Testkarte ist ein eigener Schritt.
3. Unter „Mein Zugang“ → „Zu meinen Projekten“ das Projekt auswählen und
   „Projekt bearbeiten“ wählen. Auf der Übersicht führt bei einem ausgewählten
   Bibliotheksprojekt auch „Bibliotheksprojekt öffnen“ zum Entwurf. Die
   Schlüsselversionen sind im Projekt festgelegt. Für diesen Weg brauchen
   Sie keinen zusätzlichen Projekt-Vault.

### Ich habe die Verbindung bei der Registrierung ausgelassen

1. Links „Schlüsselbibliothek“ öffnen. Eine Gruppe mit dem Zusatz
   „nur registriert“ hat noch keinen Katalog auf diesem Rechner. Die
   Hauptverwaltung kann Ihnen sagen, welche Gruppe die Bibliothek enthält.
   Wählen Sie die passende Gruppe und gegebenenfalls Ihr persönliches Gerät.
2. „Zentralverbindung einrichten oder ändern“ wählen. Die Angaben gelten
   für alle Gruppen dieser Bibliothek in Ihrem Windows-Profil. Nur die
   HTTPS-Adresse und den SHA-256-Fingerabdruck des **Serverzertifikats**
   eingeben. Der Fingerabdruck der Gruppenverwaltung gehört zur Registrierung.
3. Beide Angaben über einen zweiten vertrauenswürdigen Weg prüfen.
   „HTTPS-Adresse und Serverzertifikat unabhängig bestätigt.“ markieren.
   Jede Änderung einer der Angaben erfordert eine neue Bestätigung.
4. „Bestätigte Zentralverbindung speichern“ wählen. Bibliotheks-ID, Adresse
   und Fingerabdruck nochmals prüfen und nur bei Übereinstimmung bestätigen.
   SieEncode versucht den Abruf. Bei einem Konflikt „Aktualisieren“ wählen
   und die zuletzt gespeicherten Angaben mit der Hauptverwaltung prüfen.

Bis zum ersten bestätigten Abruf steht noch kein lokaler Katalog für das
Projekt bereit. Wenn die Zentrale noch nicht bereitgestellt ist, können Sie
abbrechen und später weitermachen. Ihre Registrierung bleibt erhalten.
Keine neue Identität anlegen. Keine privaten Sicherungen, Zertifikate oder
Passphrasen an Kollegen senden.

## Ich suche einen Schlüssel

1. Oben Gruppe, eigenen Zugang und den Stand des Katalogs prüfen. Bei mehreren
   Geräten zeigt die Auswahl den Namen der Person, das Gerät und den Anfang
   des Fingerabdrucks. Bei unklarer Zuordnung zuerst den vollständigen
   Fingerabdruck mit der Verwaltung prüfen.
2. Unter „Kunde“ einen Kunden auswählen. Mit Strg+F im Suchfeld nach Name,
   Zweck, Host oder ID suchen. „Nur aktive“ blendet abgelöste und
   kompromittierte Versionen aus. „Zurücksetzen“ entfernt alle Filter.
3. Zeile markieren. Unter der Tabelle stehen Kunde, Name, Version, Status und ID.
   Bei gleichnamigen Schlüsseln immer ID und Version prüfen.
4. „Schlüsselwert anzeigen“ benötigt eine eigene Freigabe und eine bewusste
   Bestätigung. „Für Hostkonfiguration kopieren“ im folgenden Dialog benötigt
   zusätzlich das Kopierrecht. Beide Anforderungen werden lokal protokolliert.
   Die Zwischenablage kann über das Schließen hinaus lesbar bleiben.
   SieEncode ändert durch diese Aktionen weder Karten noch Leser oder SIPORT.

Sind die Schaltflächen gesperrt, hilft kein anderes Projekt. Die Hauptverwaltung
prüft „Klartext anzeigen“ und „Klartext kopieren“ für die gewählte Person.
Diese Bedienrechte sind von der Verschlüsselung der Kundenbereiche getrennt.

## Ich richte eine neue Bibliothek als Hauptverwaltung ein

1. In der Hauptverwaltung die richtige Bibliothek auswählen. Nur bei echter
   Neugründung „Recovery und Verwaltung“ öffnen und dort
   „Nur bei Neugründung · eigene Hauptverwaltung anlegen“ →
   „Neue unabhängige Hauptverwaltung erstellen“ verwenden. Unter „Erweitert ·
   Schlüssel sichern, Wiederherstellung und Nachfolge“ den privaten
   Verwaltungsschlüssel über „Privaten Schlüssel sichern“ getrennt sichern.
2. Unter „Personen und Geräte“ mit „Person hinzufügen“ die zuständige Person
   anlegen. „Geräteeinladung zur Person hinzufügen“ wählen, öffentliche Datei
   öffnen und den vollständigen Fingerabdruck unabhängig prüfen. Auch die
   Hauptverwaltung braucht ein eigenes freigegebenes persönliches Gerät.
3. Unter „Gruppen“ mit „Gruppe hinzufügen“ eine Gruppe benennen oder eine
   vorhandene wählen. „Mitglieder zuordnen“ öffnen, die vorgesehenen Personen
   anhaken und „In Entwurf übernehmen“ wählen. Danach
   „Änderungen signiert speichern“ und die bestätigte Revision prüfen.
   „Aktuellen Gruppenstand für Kollegen exportieren“ liefert die öffentliche
   Registrierung für die Teammitglieder.
4. Eine getrennte Recovery-Identität für dieselbe Verwaltung einrichten.
   Dafür „Einstellungen“ → „Verwaltung und Recovery“ → „Recovery und Wechsel
   der Hauptverwaltung · Spezialfälle“ → „Separate Recovery-Identität einrichten“ wählen.
   „Neuen Recovery-Schlüssel erzeugen und privat sichern“ wählen. Die Sicherung
   getrennt aufbewahren und die Wiederherstellung vor der Verwendung prüfen.
   Dann „Öffentliche Recovery-Einladung exportieren“ verwenden. In der
   Hauptverwaltung unter „Recovery und Verwaltung“ → „Separate Recovery-Zugänge“
   die „Separate Recovery-Einladung freigeben“. Fingerabdruck
   unabhängig prüfen und den signierten Stand kontrollieren.
   Die Freigabe gilt bibliotheksweit. Nach der Änderung den aktuellen
   öffentlichen Stand erneut exportieren und im Team aktualisieren.
5. „Schlüsselbibliothek verwalten“ öffnen. Die Gruppe und den persönlichen
   Zugang mit vollständigem Kundenzugriff wählen. „Bibliothek anlegen“ nur
   für einen neuen lokalen Bestand bestätigen. Es gibt je Verwaltung einen
   Bibliotheksbestand für die gewählte Gruppe. Bei einem existierenden
   Zentralbestand zuerst die bestätigte Verbindung prüfen.
6. „Kunde anlegen“ → Testnamen eingeben → „OK“. Der Kunde ist nun ausgewählt.
   Bei „Alle Kunden“ ist die Neuanlage eines Schlüssels bewusst gesperrt.
7. „Schlüssel erzeugen“ für einen neuen Wert oder „Schlüssel importieren“ für
   einen vorhandenen Testwert wählen. Bezeichnung, DESFire-Typ, Zweck und ggf.
   Host angeben. Beim Import die angezeigte Länge beachten. „Übernehmen“
   speichert lokal. Eine Bestätigung der Zentrale wird gesondert angezeigt.

Ein Verwaltungsschlüssel allein erlaubt weder die Nutzung sämtlicher
Kundendaten noch die Anzeige oder das Kopieren eines Werts.

## Ich ordne Personen und Gruppen zu

Eine Person nur einmal anlegen. Ein zweiter Rechner ist ein weiteres Gerät
derselben Person. Ein weiteres Team ist eine zusätzliche Gruppenmitgliedschaft.

- **Eine Person, mehrere Gruppen**. Unter „Personen und Geräte“ die Person
  suchen und markieren. „Gruppen zuordnen“ öffnen, alle gewünschten Gruppen
  anhaken und „In Entwurf übernehmen“ wählen. Vorhandene Haken bleiben erhalten.
- **Eine Gruppe, mehrere Personen**. Unter „Gruppen“ die Gruppe auswählen,
  „Mitglieder zuordnen“ öffnen und die Personen anhaken. „Filter löschen“
  zeigt die ganze Liste. Die Suche behält auch ausgeblendete Haken bei.
  Unten die Anzahl neuer und entfernter Zuordnungen prüfen. „Abbrechen“
  verwirft nur diese Auswahl.
- **Gleicher Name**. Namen allein reichen zur Identifikation nicht aus.
  Die vollständige Personen-ID abgleichen. „Person öffnen“ führt aus der
  Mitgliederliste direkt zur ausgewählten Person. Für ein Gerät die Zeile
  markieren und den vollständigen Fingerabdruck unter der Tabelle abgleichen.
- **Änderung abschließen**. „Änderungen signiert speichern“ wählen. Nach der
  Bestätigung die Revision prüfen, „Aktuellen Gruppenstand für Kollegen
  exportieren“ wählen und den Stand durch die Kollegen importieren lassen.
  Vorhandene Projekt-Vaults mit geändertem Empfängerkreis separat abgleichen.

### Beispiel für den Test mit acht Personen

| Gruppe | Angehakte Personen | Anzahl |
| --- | --- | ---: |
| Lokal | 1, 2, 3, 4, 5, 6, 7, 8 | 8 |
| Lokal 2 | 3, 4, 5, 8 | 4 |
| Lokal 3 | 1, 2, 3, 6, 7, 8 | 6 |

Zur Gegenprobe Person 3 öffnen. Sie muss alle drei Gruppen sehen, Person 4
nur Lokal und Lokal 2. Wer noch kein aktives Gerät hat, kann zugeordnet
werden, braucht zum Arbeiten aber zusätzlich den passenden privaten Zugang.
Kundenfreigaben und der tatsächlich verfügbare Bestand bleiben maßgeblich.

### Wer kann ein Projekt mit der Schlüsselbibliothek verwenden?

Für den Bibliotheksbestand wird eine Gruppe ausgewählt. Bei aktiver
Kundentrennung braucht eine Person zusätzlich die Freigabe für jeden im
Projekt verwendeten Kunden. Auch ein einzelner Schlüssel aus einem zweiten
Kundenbestand zählt. Die Projektdatei kann bereits lesbar sein, obwohl der
Zugriff auf die zugehörigen Schlüssel fehlt.

Zur Gegenprobe wird „Lokal“ als Bibliotheksgruppe gewählt. Im Beispiel
erhalten die acht Personen die folgenden Kundenfreigaben ausdrücklich.
Andere Gruppenmitgliedschaften erteilen diese Rechte nicht automatisch.

| Kunden im Projekt | Welche der acht Personen können die Schlüssel verwenden? |
| --- | --- |
| A | 1, 2, 3, 4, 5, 6, 7, 8 |
| B | 3, 4, 5, 8 |
| C | 1, 2, 3, 6, 7, 8 |
| B und C zusammen | 3, 8 |
| D, nur für einen separaten Vollzugang freigegeben | niemand |

Wenn etwa Person 4 mit B arbeiten kann, beim gemeinsamen Projekt aber
keinen Zugang bekommt, zuerst die Freigabe für C prüfen. Alle benötigten
Rechte müssen mit demselben persönlichen Gerätezugang vorliegen.
Die Rechte zum Anzeigen und Kopieren von Schlüsselwerten werden getrennt
vergeben. Eine Recovery-Identität ersetzt keinen persönlichen Projektzugang.

### Was soll entzogen werden?

- Nur eine Gruppe entfällt. Unter „Gruppen“ das betreffende Mitglied markieren
  und „Mitglied aus Gruppe entfernen“ wählen. Die übrigen Gruppen bleiben erhalten.
- Nur ein Rechner entfällt. Unter „Personen und Geräte“ die richtige Person
  und das Gerät prüfen, dann „Gerät deaktivieren“ wählen.
- Der persönliche Zugang entfällt für alle Gruppen. „Person deaktivieren“
  wählen. Die Zuordnungen bleiben für eine spätere Aktivierung bestehen.
  Verwaltungsvollmachten gesondert prüfen und bei Bedarf entziehen.

Auch hier die Änderung signieren und verteilen. Historische Offline-Kopien
können lesbar bleiben. Bei Verdacht auf einen Schlüsselverlust müssen auch
die betroffenen Karten- und Leserschlüssel kontrolliert gewechselt werden.

**Wer darf was verwalten?**

Mitgliedschaft allein erteilt keine Vollmacht. Für eine begrenzte Vollmacht
erst offene Änderungen signieren. Dann unter „Vollmachten“ auf
„Verwaltungseinladung freigeben“ klicken und die öffentliche Datei
`.group-delegate.json` der beauftragten Person wählen. Die Gruppen sind
zunächst leer. Nur die ausdrücklich beauftragten Gruppen markieren,
„Auswahl prüfen“ wählen, Person und Umfang prüfen und den unabhängig
erhaltenen Verwaltungsfingerabdruck bestätigen. Den neuen signierten Stand
verteilen. Spätere Anträge über „Signierte Gruppenänderung prüfen und übernehmen“
einzeln prüfen. Für einen Entzug „Ausgewählte Vollmacht entziehen“ verwenden.

Unter „Personen und Geräte“ → „Kunden und Schlüsselrechte“ gehören
„Klartext anzeigen“ und „Klartext kopieren“ zur markierten Person.
Beide sind bei neuen Personen aus. Kopieren setzt die Anzeige voraus.
Wird die Anzeige abgewählt, entfällt auch die Kopierfreigabe.

## Ich ändere Versionen oder Freigaben

- „Neue Version erzeugen“ oder „Neue Version importieren“ legt die nächste
  Version derselben ID an. Bestehende Versionen und Projektverweise bleiben
  erhalten. Prüfen Sie vor der Umstellung, wer die bisherige Version benötigt.
- „Status ändern ▾“ → „Version ablösen“ oder „Als kompromittiert sperren“
  betrifft die markierte Version. Die Änderung ist dauerhaft. Sie ändert
  keinen bereits verwendeten Kartenschlüssel und entwertet keine alten Kopien.
- In der Hauptverwaltung unter „Recovery und Verwaltung“ die Aktion
  „Kundentrennung vorbereiten“ nur mit vollständig
  zentral abgeglichenem Bestand verwenden. Der erste Entwurf gibt bisherigen
  aktiven Gruppenmitgliedern mit aktivem Gerät zunächst alle Kunden, auch
  künftige. Für jede Person „Personen und Geräte“ → „Kunden und Schlüsselrechte“
  → „Kundenfreigabe der Person bearbeiten“ öffnen.
  „Nur ausgewählte Kunden“ oder „Keine Kundenfreigabe“ bewusst wählen, dann
  „In Entwurf übernehmen“. Mindestens einen vollständig befugten Zugang
  erhalten. „Änderungen signiert speichern“ öffnet die letzte Prüfung.
- In „Kundenfreigaben prüfen“ stehen Vollzugänge oben. Bei jeder Person
  bisherigen Stand und Entwurf abgleichen. Auch bei gleichem Namen zählen
  die Personen- und Kunden-IDs. Bei deaktivierten Personen prüfen, welche
  Rechte bei erneuter Aktivierung gelten würden. „Zurück zum Entwurf“ erlaubt
  Korrekturen. Erst nach der Prüfung bestätigen und „Signieren und zentral
  übernehmen“ wählen. Hat sich der Bestand inzwischen geändert, neu abgleichen
  und die Vorschau erneut prüfen. Eine Rückkehr zur gemeinsamen Entschlüsselung
  ist nicht vorgesehen.
- Ändert ein signierter Antrag eines Gruppenverwalters die Mitgliedschaft
  der Bibliotheksgruppe, erscheint bei aktiver Kundentrennung dieselbe
  Prüfung. Prüfen Sie beim Hinweis „Zugang neu“ besonders die bereits
  hinterlegten Kundenrechte und die Fingerabdrücke der aktiven Geräte.
- „Aktivitätsprotokoll ansehen“ öffnet die lokalen und verfügbaren zentralen
  Nachweise. Eine ausstehende Nachmeldung ist noch keine zentrale Bestätigung.

## Ich verwende die Bibliothek in einem Projekt

1. Auf der Startseite „Neues Projekt“ wählen. Gibt es mehrere Grundprofile,
   die Eingaben je Karte mit dem Auftrag vergleichen und die passende Zeile
   auswählen. Mit „Mit dieser Variante starten“ bestätigen. Bei nur einem
   Grundprofil öffnet sich der Entwurf direkt. [Grundprofile und Varianten](GRUNDPROFILE.md)
   erklärt auch den Einstieg bei einer leeren Bibliothek.
2. Unter „1 · Projekt“ einen eindeutigen Namen im Feld „Projektname“ eintragen
   und den „Kartenvorgang“ prüfen. „Neue Karte vollständig aufbauen“ und
   „Bestehende Karte um Zusatzprofil erweitern“ benötigen unterschiedliche
   Schlüsselplätze. Unter „2 · Profile“ die Kennung bei „Grundprofil · Variante“
   kontrollieren. Für eine Erweiterung ein Zusatzprofil mit neuer Anwendung
   auswählen. Ein Konflikt lässt die bisherige Auswahl bestehen.
   Bei einer Änderung die angezeigten Stände vergleichen und erst dann
   „Aktuelle Profilstände verbindlich übernehmen“ wählen. Unter
   „3 · Projektdaten“ die Pflichtfelder ausfüllen. Die separat aufgeführten
   Daten je Karte gehören zur späteren Kodierung.
3. Der Hinweis oben führt zum nächsten offenen Abschnitt. „Zu den Schlüsseln“
   springt zu „4 · Schlüssel“. Für gemeinsam gepflegte Schlüssel „Schlüssel
   aus Bibliothek wählen“ öffnen. Bei einem bereits gebundenen Projekt heißt
   der Einstieg „Bibliotheksschlüssel zuordnen“. Fehlt noch der Zugang,
   öffnet „Zugang einrichten“ die Einstellungen. Der Entwurf bleibt offen.
4. Die vorgesehene Gruppe und bei Bedarf das persönliche Gerät wählen.
   Mit „Kunde, Name oder ID“ die Liste einschränken. „Filter löschen“
   zeigt wieder alle passenden aktiven Versionen. Eine frühere Auswahl
   bleibt beim Filtern erhalten. „Zum nächsten offenen Platz“ führt zur
   ersten fehlenden Zuordnung.
5. Unter „Vor dem Lauf · bisherige Schlüssel“ die aktuell geltenden
   Transportschlüssel auswählen. Unter „Nach dem Lauf · Zielschlüssel“
   die gewünschten Zielversionen zuordnen. Anwendungsname, Kennung und
   Schlüsselnummer vergleichen. „Rechte je Datei“ zeigt die im Profil
   vorgesehenen endgültigen Dateirechte je Schlüssel. Die Berechtigungen
   der Person in der Bibliothek sind davon unabhängig.
6. „Auswahl prüfen“ öffnet die Zusammenfassung. Über „Bibliothek und Gerät
   prüfen“ die Quelle vergleichen. „Vollständige IDs“ oder „Vollständige IDs
   und Dateirechte“ zeigt die Einzelheiten. Sind mehrere Kunden beteiligt
   oder ändert sich eine bestehende Zuordnung, die betroffenen Plätze
   ausdrücklich bestätigen. Für Korrekturen „Auswahl bearbeiten“ wählen.
   „Abbrechen“ lässt den Entwurf unverändert.
7. „Schlüsselzuordnung übernehmen“ übernimmt die Verweise in den Entwurf.
   Unter „Festgelegte Schlüsselversionen“ sind sie nachlesbar. Unter
   „5 · Speichern und prüfen“ speichert „Projekt speichern“ die Verweise.
   „Projekt sicher prüfen“ speichert offene Änderungen und prüft den
   versionsgenauen Zugriff in einer temporären Sitzung ohne Kartenaktion.
   Das Projekt enthält keine Schlüsselwerte und erhält keinen zweiten Vault.

8. Nach erfolgreicher Prüfung „Projekt schließen“ wählen, in der Bibliothek den
Projektnamen prüfen und „Zur Kodierstation“ wählen. „Projekt prüfen“ steht für
dieses Projekt in der geöffneten geschützten Sitzung zur Verfügung.
[Die Bedienprobe ohne Karte](ERSTES-PROJEKT.md#4--vom-projekt-zur-station) zeigt den Rückweg aus der Analyse.

Eine neue Bibliotheksversion ändert bestehende Zuordnungen nicht. Fehlt
eine Version, den freigegebenen Stand mit der Verwaltung klären. Bei
bewusstem Wechsel über „Bibliotheksschlüssel zuordnen“ erneut prüfen und
speichern. Jede Person benötigt für die Nutzung ihren eigenen freigegebenen
Bibliothekszugriff. Im Alltag braucht sie keine Recovery-Passphrase.

**Bei eigenen Projektschlüsseln** in einem neuen Entwurf unter „4 · Schlüssel“
„Neue Schlüssel erzeugen“ wählen. Das erzeugt die Zielschlüssel. Den
Ausgangszustand der Karte separat prüfen. Für ein Team „Gruppen-Vault für
dieses Projekt einrichten“ wählen. Für einen persönlichen Vault zuerst
„Zwischenspeichern“ und dann „Mehrbenutzerzugriff“ öffnen. Die gespeicherte
Definition allein sichert keine Schlüssel. Einen vorhandenen Projekt-Vault
über „Vault entsperren“ öffnen. Bei einem fehlenden Vault zuerst den
ursprünglichen Speicherort klären. Neue Schlüssel stellen ihn nicht wieder her.

## Wenn etwas nicht passt

- Keine Auswahl nach einem Gerätewechsel → Zugang neu wählen und die Plätze
  prüfen. Eine frühere Auswahl wird nicht auf ein anderes Gerät übertragen.
- Bibliothek während der Zuordnung geändert → „Neu laden“, anschließend
  Kunde, Schlüssel-ID und Version erneut prüfen. In der Bibliotheksübersicht
  heißt die Aktion „Aktualisieren“.
- Zwei Schlüsselquellen am Projektpfad → Projektordner und Stand mit der
  Verwaltung abgleichen. Beide Dateien erhalten und das richtige Projekt
  erneut öffnen.
- Zentrale nicht erreichbar → bei einem erkannten Netzausfall vor dem
  ersten Abruf kann der bestätigte lokale Bestand verfügbar bleiben. Der
  angezeigte Stand kann älter als der Zentralstand sein.
- Bei einer abgelehnten Verbindung, falschem Server-Fingerabdruck oder
  abgebrochenem Abruf wechselt SieEncode nicht automatisch in den
  Offlinebetrieb. Lassen Sie Server-Fingerabdruck und Gerätefreigabe von
  der Verwaltung prüfen. Behalten Sie die registrierte Verbindung bei.
- Zentraler Konflikt → „Abgleich und Verbindung“ → „Verschlüsselte Bestände
  vergleichen“. Unterschiede prüfen. Bei offenem Vorgang „Zusammenführung
  fortsetzen“ nutzen. Niemals eine Datei auf Verdacht überschreiben.
- Bei unbekanntem Fingerabdruck oder einer abgelehnten Signatur abbrechen.
  Für Rückmeldungen genügen Programmversion, Schaltfläche und bereinigter
  Meldungstext. Keine Schlüsselwerte, Passphrasen oder Kundendaten mitschicken.
