# Teamverwaltung prüfen

Für den Entwicklungszweig `codex/offline-vault-groups`, Stand 26.12.2026.
Die früheren Prüfungen der Kandidaten 4 bis 7 beschreiben andere Dialoge.
Der Test hier prüft die geänderten Schritte. Reader, Karte und echte
Kundendaten werden dafür nicht benötigt.

## Vorbereitung

- Nur Testdaten in einem getrennten Labor verwenden. A hat die private
  Hauptverwaltung einer Testbibliothek. B arbeitet unter einem zweiten
  Windows-Konto mit eigener Testidentität. Für den Gerätewechsel eine zweite
  unabhängige Testidentität verwenden. Die [Anleitung zur Schlüsselbibliothek](../SCHLUESSELBIBLIOTHEK-1.0.md)
  beschreibt die einmalige Einrichtung und die getrennten Sicherungen.
- Bei jedem Durchlauf den tatsächlich getesteten Commit, Paket- und
  DLL-Prüfsummen, Windows-Skalierung und die Ausgangsrevision festhalten.
  Als Ergebnis pro Abschnitt genügen bestanden, Fehler oder offen mit
  dem betreffenden Schritt. Keine Schlüssel, Passphrasen, Einladungsdateien
  oder fremden Identitäten in das Protokoll übernehmen.
- Für den lokalen Rollentest gibt es das [Profiltestskript](SCHLUESSELBIBLIOTHEK-PROFILTEST.md).
  Es prüft die Bibliothek. Für die folgenden Bedienproben die Rollen ausdrücklich
  auf getrennten Windows-Profilen ausführen.

## A prüft die Zuordnung

1. **Einstellungen** → **Verwaltung und Recovery** →
   **Ich verwalte Personen und Gruppen · Hauptverwaltung** →
   **Schlüssel, Kunden und Gruppen verwalten**. Bibliothek prüfen.
   Ist die Auswahl leer, erst die Testverwaltung einrichten oder wiederherstellen.
2. Unter **Personen und Geräte** acht Personen mit **Person hinzufügen**
   anlegen. Für den Test Person 7 und 8 denselben Namen geben und die
   unterschiedlichen IDs prüfen. Person 3 gehört zu B.
3. B wählt **Einstellungen** → **Mein Zugang** → **1 · Mein persönlicher Vault-Zugang** →
   **Persönlichen Zugang einrichten** bzw. **Eigenen Zugang ansehen / Einladung
   exportieren**. **Öffentliche Einladung exportieren** wählen. Nur die
   öffentliche Testdatei an A geben. A markiert Person 3 und wählt
   **Geräteeinladung zur Person hinzufügen**. Fingerabdruck über einen
   unabhängigen Weg vergleichen. Dasselbe mit der zweiten Testidentität tun.
4. Über **Gruppen** → **Gruppe hinzufügen** nacheinander Lokal, Lokal 2 und
   Lokal 3 anlegen. Jeweils **Mitglieder zuordnen** öffnen. Für Lokal alle
   acht anhaken, für Lokal 2 zunächst 3, 4 und 5, für Lokal 3 zunächst
   1, 2, 3, 6 und 7. Mit **In Entwurf übernehmen** bestätigen.
5. In Lokal die achte Person anhand der ID wählen. Über **Person öffnen** →
   **Gruppen zuordnen** auch Lokal 2 anhaken, nach Lokal 3 suchen und diese
   Gruppe anhaken. **Filter löschen** zeigt drei Haken. **In Entwurf übernehmen**.
   Erneut öffnen, einen Haken entfernen und **Abbrechen**. Alle drei müssen bleiben.
6. **Kunden und Schlüsselrechte** bei einer neu angelegten Person prüfen.
   **Klartext anzeigen** und **Klartext kopieren** sind aus. Im Entwurf zuerst
   Anzeige, dann Kopieren anhaken. Anzeige abwählen. Beide Haken müssen weg
   sein, Kopieren ist gesperrt. Keine Freigabe für diesen Test speichern.
7. **Änderungen signiert speichern**. Schließen und die Testbibliothek
   erneut öffnen. Die Mitgliedszahlen müssen **8 / 4 / 6** lauten. Person 3
   gehört zu allen drei Gruppen, Person 4 nur zu Lokal und Lokal 2.
8. A wählt **Aktuellen Gruppenstand für Kollegen exportieren**. B öffnet
   **Einstellungen** → **Mein Zugang** → **2 · Teamzugriff und Offline-Gruppen** →
   **Ersten Gruppenstand registrieren**. Bibliotheks-ID und Verwaltungsfingerabdruck
   über einen zweiten Weg prüfen. Bei unvollständiger Eingabe ist **Verwaltung
   registrieren** gesperrt. Abgleich bestätigen, ein Zeichen ändern und prüfen,
   dass die Bestätigung erlischt. Den richtigen Testfingerabdruck wieder einsetzen,
   erneut bestätigen und **Verwaltung registrieren** wählen.
9. B öffnet **Meine Geräte und Gruppen**. Bei Person 3 müssen das eigene Gerät,
   die drei Gruppen und dieselbe Bibliotheks-ID und Revision wie bei A sichtbar
   sein. **Status neu prüfen** darf den Gruppenstand nicht ändern. Die Ansicht
   bestätigt noch keinen Zugriff auf einzelne Projektdateien.

## A und B prüfen eine begrenzte Vollmacht

1. B öffnet **Einstellungen** → **Verwaltung und Recovery** →
   **Ich bearbeite Gruppen mit einer Vollmacht** →
   **Meinen Gruppenverwaltungsplatz öffnen**. Bei mehreren Bibliotheken
   **Bibliothek laden**, Person 3 auswählen, **Meine Person laden**.
   Die drei Mitgliedschaften dürfen keine bearbeitbare Gruppe ergeben.
2. B wählt **Einladung an Hauptverwaltung exportieren**. A erhält die
   öffentliche Verwaltungseinladung und den Fingerabdruck über getrennte Wege.
   Das ist eine eigene Einladung für die Vollmacht, unabhängig vom Gerät.
3. A öffnet **Vollmachten** → **Verwaltungseinladung freigeben**. Keine Gruppe
   ist markiert. Nur Lokal 2 anhaken, **Auswahl prüfen**, Person und Gruppe
   prüfen. Erst nach unabhängigem Fingerabdruckabgleich bestätigen.
   Den aktualisierten Gruppenstand an B geben. B öffnet unter **Mein Zugang**
   **Aktualisierten Gruppenstand importieren**. Erst die Revision und die eigene
   Zuordnung prüfen, dann unter **Alle Personen und Rechte** die neue Vollmacht.
   **Abbrechen** wählen und die bisherige Revision prüfen. Dieselbe Datei erneut
   öffnen, die Übernahme bestätigen und **Geprüften Stand übernehmen** wählen.
4. B öffnet den Gruppenverwaltungsplatz erneut. Nur Lokal 2 ist bearbeitbar.
   Eine Zeile in der Mitgliederliste markieren. Die Anzahl bleibt vier.
   **Mitglieder zuordnen** → Person 6 hinzufügen → **In Entwurf übernehmen** →
   **Änderung signieren und exportieren**. Der gültige Stand hat noch vier.
5. A öffnet unter **Vollmachten** → **Signierte Gruppenänderung prüfen und übernehmen**
   den Antrag. Zuerst ablehnen. Revision und Mitglieder bleiben gleich.
   Erneut prüfen und nur die erwartete Änderung akzeptieren. Jetzt **8 / 5 / 6**.
   Dieselbe Datei nochmals öffnen. Der veraltete Antrag muss ohne weitere
   Änderung abgewiesen werden. Der Fehler bleibt auch beim Scrollen sichtbar.
6. A markiert die Vollmacht und wählt **Ausgewählte Vollmacht entziehen**.
   B importiert den neuen Stand und öffnet die Verwaltung erneut. Die Gruppe
   ist nicht mehr bearbeitbar. Die Mitgliedschaft von B bleibt erhalten.

## Gerätewechsel und Anzeige

- A sucht unter **Personen und Geräte** nach dem zweiten Gerätenamen oder
  dessen Fingerabdruck. Nur dieses Gerät markieren und **Gerät deaktivieren**
  wählen. **Änderungen signiert speichern**. Bei der Warnung zum Offline-Entzug
  zunächst **Nein** wählen. Prüfen, dass der signierte Stand unverändert blieb.
  Erst beim zweiten Versuch für die synthetischen Testdaten **Ja** wählen.
  Nach erneutem Öffnen ist ein Gerät aktiv, eines inaktiv. Die Gruppen von
  Person 3 bleiben erhalten. Den neuen Gruppenstand an den betroffenen
  Testarbeitsplatz geben. Beim Import vor der Übernahme die Deaktivierung und
  danach **Meine Geräte und Gruppen** prüfen. Das deaktivierte Gerät darf keine
  aktive Zuordnung mehr anzeigen. Ist es das einzige Gerät, muss stattdessen
  ein Hinweis auf die Deaktivierung erscheinen. Die Wirkung auf verschlüsselte
  Bestände getrennt mit dem Profiltest prüfen.
- Bei 100, 125 und 150 Prozent Windows-Skalierung die kleinste unterstützte
  Ansicht prüfen. Listen, volle Fingerabdrücke, Auswahlsummen, Abbrechen und
  Speichern müssen per Tastatur erreichbar sein. Fehler dürfen beim Scrollen
  nicht verschwinden. Dafür genügt je Skalierung eine kurze Stichprobe.
- Der Test belegt weder rückwirkende Sperrung alter Offline-Kopien noch die
  Funktionsfähigkeit einer realen Zentrale, eines Installers oder eines Readers.
