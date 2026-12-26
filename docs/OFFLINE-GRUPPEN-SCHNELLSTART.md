# Offline-Gruppen einrichten

Interner Entwicklungsstand auf `codex/offline-vault-groups`. Die praktische
Mehrbenutzerabnahme dieser Fassung steht aus. Die aktuelle
[Anleitung zur Schlüsselbibliothek](SCHLUESSELBIBLIOTHEK-1.0.md) enthält
zusätzlich die Kundenzuordnung und ein Beispiel mit drei überlappenden Gruppen.

## Wer macht was?

Zum Öffnen von Teamprojekten bleiben Sie in Ihrem eigenen Windows-Profil.
**Ersten Gruppenstand registrieren** und **Aktualisierten Gruppenstand importieren**
finden Sie in **Einstellungen** → **Mein Zugang** unter **2 · Teamzugriff und Offline-Gruppen**.
Für besondere Aufgaben wählen Sie **Einstellungen** → **Verwaltung und Recovery**.

- **Ich verwalte Personen und Gruppen · Hauptverwaltung** → **Schlüssel, Kunden und Gruppen verwalten**. Verwenden Sie für bestehende Bibliotheken das Windows-Profil mit dem zugehörigen privaten Verwaltungsschlüssel.
- **Ich bearbeite Gruppen mit einer Vollmacht** → **Meinen Gruppenverwaltungsplatz öffnen**. Hier können Sie eine Vollmacht beantragen.
- **Recovery und Wechsel der Hauptverwaltung · Spezialfälle** enthält die Einrichtung des Recovery-Zugangs und die Vorbereitung einer Nachfolge.

| Rolle | Aufgabe |
| --- | --- |
| Teammitglied | Eigene Identität verwenden, öffentliche Einladung weitergeben, Gruppenstand registrieren/aktualisieren und berechtigte Projekte öffnen. |
| Hauptverwalter | Personen, Geräte, Gruppen, Recovery-Zugänge und Verwaltungsvollmachten pflegen; Änderungen signieren und öffentlich verteilen. |
| Beauftragter Gruppenverwalter | Änderungen für ausdrücklich freigegebene Gruppen vorbereiten. Die Hauptverwaltung bestätigt sie vor der Verteilung. |
| Recovery-Verantwortlicher | Separate private Recovery-Sicherung verwahren und nur bei Bedarf auf einem vertrauenswürdigen Arbeitsplatz wiederherstellen. |

Verwaltungsrechte allein erlauben kein Entschlüsseln. Auch der Hauptverwalter
benötigt für normale Projektarbeit eine eigene Gruppenmitgliedschaft.

## Einmalig durch den Hauptverwalter

1. Unter **Einstellungen** → **Ordner und Leser** gemeinsame Projekt- und Profilordner auswählen und **Einstellungen speichern** wählen.
2. In der Hauptverwaltung nur für ein neues Team unter **Recovery und Verwaltung**
   den Abschnitt **Nur bei Neugründung · eigene Hauptverwaltung anlegen** öffnen.
   **Neue unabhängige Hauptverwaltung erstellen** erzeugt die Bibliotheks-ID
   und registriert den öffentlichen Stand lokal. Für bestehende Teams die
   ursprüngliche Verwaltung verwenden.
3. Unter **Erweitert · Schlüssel sichern, Wiederherstellung und Nachfolge**
   auf **Privaten Schlüssel sichern** klicken. Die Sicherung und ihre
   Passphrase getrennt und außerhalb des Projektordners aufbewahren.
4. Unter **Personen und Geräte** auf **Person hinzufügen** klicken, den Namen
   eingeben und **Geräteeinladung zur Person hinzufügen** wählen. Die
   Fingerabdrücke unabhängig mit den Personen vergleichen. Eine Person kann
   mehrere Geräte haben und mehreren Gruppen angehören. Jeder Gerätezugang
   braucht einen eigenen Schlüssel. Ein neues Zertifikat für denselben Schlüssel
   ersetzt keine neue Geräteidentität und wird auch bei deaktiviertem Altzugang abgewiesen.
5. Unter **Gruppen** über **Gruppe hinzufügen** eine Gruppe benennen.
   **Mitglieder zuordnen** öffnen und die Personen anhaken. Alternativ unter
   **Personen und Geräte** eine Person wählen und über **Gruppen zuordnen**
   mehrere Gruppen auf einmal auswählen. In beiden Fällen **In Entwurf übernehmen**
   und nach Prüfung **Änderungen signiert speichern** wählen.
6. Unter **Separate Recovery-Identität einrichten** für die registrierte Bibliothek
   einen eigenen Recovery-Schlüssel erzeugen und verschlüsselt sichern. Die
   öffentliche Recovery-Einladung exportieren. Die Hauptverwaltung nimmt diese
   unter **Recovery und Verwaltung** → **Separate Recovery-Zugänge** nach
   unabhängigem Fingerabdruckabgleich auf. Wiederherstellung getrennt prüfen.
   Der private Recovery-Schlüssel muss für die normale Einrichtung nicht installiert werden.
7. **Aktuellen Gruppenstand für Kollegen exportieren**. Nur diese öffentliche
   Registrierung an Kollegen verteilen. Bibliotheks-ID und Verwaltungsfingerabdruck
   zusätzlich über einen unabhängig bestätigten Weg abgleichen, beispielsweise persönlich.

Beispiel für die gewünschte Zuordnung:

| Gruppe | Personen |
| --- | --- |
| Lokal | 1, 2, 3, 4, 5, 6, 7, 8 |
| Lokal 2 | 3, 4, 5, 8 |
| Lokal 3 | 1, 2, 3, 6, 7, 8 |

Eine Verwaltung mit drei Gruppen genügt. Separate Recovery-Zugänge gelten für
die ganze Bibliothek; sie sind nicht auf eine dieser Gruppen begrenzt.

## Einmalig auf jedem Arbeitsplatz

1. In **Einstellungen** → **Mein Zugang** unter **1 · Mein persönlicher Vault-Zugang**
   auf **Persönlichen Zugang einrichten** klicken. Nur wenn noch kein Zugang
   existiert, **Neue persönliche Identität anlegen** wählen. Ansonsten über
   **Eigenen Zugang ansehen / Einladung exportieren** den passenden Zugang wählen.
2. **Öffentliche Einladung exportieren** wählen und die öffentliche Datei an
   die Hauptverwaltung geben. Eigenen Gerätefingerabdruck separat bestätigen.
3. Nach Aufnahme durch die Hauptverwaltung **Ersten Gruppenstand registrieren**
   wählen und deren öffentliche Datei laden. Bibliotheks-ID vergleichen und
   den unabhängig erhaltenen **Fingerabdruck der Hauptverwaltung** einfügen.
   Nach dem Abgleich bestätigen und **Verwaltung registrieren** wählen.
4. Unter **Meine Geräte und Gruppen** die Geräte und Gruppen prüfen. Fehlt
   eine Zuordnung, den Fingerabdruck des Geräts mit der Hauptverwaltung
   vergleichen. **Status neu prüfen** liest den lokalen Stand erneut.
5. Über **Ordner und Leser einrichten** dieselben gemeinsamen Projekt- und
   Profilordner einstellen. **Einstellungen speichern** wählen. Unter
   **Mein Zugang** → **Zu meinen Projekten** das Teamprojekt auswählen.
6. Spätere Stände über **Aktualisierten Gruppenstand importieren** prüfen.
   **Mein Zugang** zeigt die eigene Zuordnung vor und nach dem Wechsel.
   Unter **Alle Personen und Rechte** den gesamten Stand prüfen. Erst dann
   die Übernahme bestätigen und **Geprüften Stand übernehmen** wählen.
   Ein gemeinsamer Projektordner ersetzt diesen lokalen Import nicht.

Die Registrierung allein erteilt keine Mitgliedschaft. Jede neue Geräteidentität
muss zentral der richtigen Person zugeordnet werden. Updates der Anwendung
benötigen keine neue persönliche Identität.

## Wie bekommt das Projekt seine Schlüssel?

**Neues Projekt** öffnen. Bei mehreren Grundprofilen die Eingaben je Karte
vergleichen, die gewünschte Zeile markieren und **Mit dieser Variante starten**
wählen. **Projektname** und **Kartenvorgang** prüfen. Unter **2 · Profile** die
[Variante](GRUNDPROFILE.md) prüfen und bei Bedarf Zusatzprofile auswählen.
Die geforderten Projektdaten ergänzen. **Zu den Schlüsseln** führt zur Wahl
der Quelle.

- Vorhandene Bibliothek nutzen → **Schlüssel aus Bibliothek wählen**,
  Transportschlüssel und Zielschlüssel je Platz festlegen. **Auswahl prüfen**
  → **Schlüsselzuordnung übernehmen** → **Projekt sicher prüfen**.
  Die [Anleitung zur Zuordnung](SCHLUESSELBIBLIOTHEK-1.0.md#ich-verwende-die-bibliothek-in-einem-projekt)
  erläutert Kunden, Versionen und die Prüfung ohne Kartenaktion.
- Eigene Schlüssel im Team verwenden → **Neue Schlüssel erzeugen** →
  **Gruppen-Vault für dieses Projekt einrichten**. Im Dialog die vorgesehene
  Gruppe und den neuen Projektnamen prüfen. **Zwischenspeichern** allein
  sichert die Schlüssel nicht.
- Vorhandenes Gruppenprojekt weiterbearbeiten → **Vault entsperren**.
  Bei einer fehlenden Datei den ursprünglichen Speicherort klären.

## Einer Person die Verwaltung von „Lokal“ übertragen

Für diesen Ablauf ist die Person bereits im Verzeichnis angelegt und hat die Bibliothek auf ihrem Arbeitsplatz registriert. Wer Projekte lediglich öffnen oder bearbeiten soll, braucht hierfür keine Verwaltungsvollmacht.

1. **Am Arbeitsplatz der beauftragten Person** unter **Einstellungen** → **Verwaltung und Recovery** → **Ich bearbeite Gruppen mit einer Vollmacht** auf **Meinen Gruppenverwaltungsplatz öffnen** klicken. Bei mehreren Bibliotheken zuerst die richtige wählen und **Bibliothek laden** drücken. Eigene Person prüfen und bei Bedarf **Meine Person laden** wählen. Über **Einladung an Hauptverwaltung exportieren** die öffentliche `.group-delegate.json` an die Hauptverwaltung geben. Den Fingerabdruck unabhängig übermitteln, etwa telefonisch.
2. **Bei der Hauptverwaltung** unter **Schlüssel, Kunden und Gruppen verwalten** die bestehende Bibliothek öffnen. Zuerst offene Änderungen signiert speichern. Dann **Vollmachten** → **Verwaltungseinladung freigeben** wählen und die Einladungsdatei öffnen. Nur **Lokal** markieren. Bei gleichnamigen Gruppen die Gruppen-ID prüfen. **Auswahl prüfen** wählen, Person und Gruppen prüfen und den unabhängig erhaltenen Verwaltungsfingerabdruck bestätigen. Die Freigabe wird dabei signiert gespeichert.
3. **Bei der Hauptverwaltung:** **Aktuellen Gruppenstand für Kollegen exportieren** wählen und die exportierte Datei an die beauftragte Person geben.
4. **Am Arbeitsplatz der beauftragten Person** über **Einstellungen** → **Mein Zugang** → **Aktualisierten Gruppenstand importieren** die Datei übernehmen. Unter **Verwaltung und Recovery** wieder **Meinen Gruppenverwaltungsplatz öffnen** wählen, Bibliothek und Person prüfen. Jetzt muss unter **Meine freigegebene Gruppe** ausschließlich **Lokal** stehen.
5. Die beauftragte Person wählt **Lokal**. Die Mitgliederliste zeigt die aktuellen Zuordnungen. Eine Zeile anzuklicken ändert sie nicht. Für Änderungen **Mitglieder zuordnen** öffnen, Haken prüfen und **In Entwurf übernehmen** wählen. Zum Umbenennen den Gruppennamen doppelt anklicken. **Änderung signieren und exportieren** erzeugt einen Antrag. Die Hauptverwaltung öffnet ihn unter **Vollmachten** über **Signierte Gruppenänderung prüfen und übernehmen**, prüft die Unterschiede und entscheidet. Nach Freigabe den neuen Stand wie in Schritt 3 und 4 verteilen und importieren.

**Vollmacht entziehen:** In **Vollmachten** den Eintrag mit der richtigen Person und Gruppe markieren, **Ausgewählte Vollmacht entziehen** wählen und bestätigen. Nach Export und Import des neuen Standes die Person erneut laden. Bei dieser einzigen Vollmacht muss die Liste der freigegebenen Gruppen jetzt leer sein. Ein offline gebliebener Arbeitsplatz kann bis zur Aktualisierung noch die alte Vollmacht anzeigen.

## Projekte und Änderungen im Alltag

Im Projekteditor **Gruppen-Vault für dieses Projekt einrichten** wählen,
Bibliothek und Gruppe auswählen und einen neuen Projektnamen angeben. Der
Ersteller benötigt normalen Gruppenzugang und die Bibliothek einen aktiven
Recovery-Zugang. Bestehende Projekte bleiben unverändert.

Gruppenprojekte öffnen mit der persönlichen Windows-Identität. Eine
Recovery-Passphrase je Gruppenprojekt entfällt. Die Passphrasen privater
Verwaltungs-/Recovery-Sicherungen werden weiterhin für deren Wiederherstellung gebraucht.
Bei bisherigen Team-Vaults gelten deren bisherige Recovery-Regeln weiter.

Nach Mitgliedschafts- oder Geräteänderungen verteilt die Hauptverwaltung den
neuen signierten Stand. Betroffene Arbeitsplätze importieren ihn. Bestehende
Gruppen-Vaults müssen anschließend im Projekteditor kontrolliert mit den neuen
Empfängern abgeglichen werden. Dafür ist neben dem aktuellen Gruppenstand ein
berechtigter Entschlüsselungszugang erforderlich; die Vorschau vor dem Bestätigen prüfen.

Offline-Zugriff verwendet den zuletzt lokal übernommenen Stand. Ein offline
gebliebener Rechner kennt spätere Entzüge nicht. Alte Vaultkopien bleiben mit
damals berechtigten Schlüsseln entschlüsselbar. Weder eine neue Gruppenliste
noch ein Empfängerabgleich kann solche Kopien aus der Ferne sperren.

## Angekündigter Wechsel der Hauptverwaltung (Entwicklungsstand)

Am Arbeitsplatz des Nachfolgers unter **Einstellungen** → **Verwaltung und Recovery** →
**Recovery und Wechsel der Hauptverwaltung · Spezialfälle** den Punkt
**Verwaltungsnachfolge vorbereiten** öffnen. Die bisherige Bibliothek muss
bereits registriert und aktuell sein.

1. Bibliothek auswählen und einmalig **Neuen Nachfolgeschlüssel vorbereiten** wählen.
   Bei erneutem Öffnen wird die vorhandene Vorbereitung verwendet.
2. **Private Sicherung erstellen** wählen, eine getrennte Passphrase vergeben und
   die verschlüsselte Datei außerhalb des gemeinsamen Projektordners aufbewahren.
   Den Sicherungsdialog anschließend schließen.
3. **Öffentliche Anfrage exportieren** wählen. Nur diese `.group-successor.json`
   weitergeben und den angezeigten neuen Fingerabdruck separat bestätigen.

Nach einem Neustart verlangt der Dialog vor erneutem Anfrageexport eine neue
Sicherungsdatei. Bei geändertem registriertem Stand wird die Anfrage abgewiesen;
die bestehende Vorbereitung bleibt für eine private Sicherung verfügbar.
Keine Vorbereitung löschen, um diese Prüfung zu umgehen.

Die bisherige Hauptverwaltung prüft und autorisiert die öffentliche Anfrage:

1. In der Gruppenverwaltung die betreffende Bibliothek auswählen und offene
   Änderungen zuerst signiert speichern.
2. Unter **Recovery und Verwaltung** → **Erweitert · Schlüssel sichern, Wiederherstellung und Nachfolge**
   auf **Nachfolgeranfrage prüfen und autorisieren** klicken und die öffentliche
   `.group-successor.json` öffnen. Keine private Sicherung entgegennehmen.
3. Den neuen Fingerabdruck separat mit dem Nachfolger abgleichen und eingeben.
   Die Anzeige aus der Datei allein genügt nicht als unabhängige Bestätigung.
4. Die Übergabe ausdrücklich bestätigen. Personen, Geräte, Gruppen, Recovery
   und vorhandene Vollmachten bleiben dabei unverändert.
5. Die öffentliche `.group-transition.json` unter einem neuen Dateinamen speichern
   und verteilen. Jeder Arbeitsplatz muss den angekündigten Wechsel ausdrücklich
   importieren; der Export aktiviert ihn auf keinem Arbeitsplatz automatisch.

Beim Nachfolger anschließend:

1. Den Vorbereitungsdialog schließen und unter **Einstellungen** → **Verwaltung und Recovery** → **Recovery und Wechsel der Hauptverwaltung · Spezialfälle**
   **Bestätigten Verwaltungswechsel importieren** wählen. Die zurückerhaltene
   Übergabedatei und Bibliothek prüfen, den unabhängig bestätigten Fingerabdruck
   eingeben und den Import bestätigen.
2. **Verwaltungsnachfolge vorbereiten** erneut öffnen und dieselbe
   Bibliothek auswählen. Der Dialog erkennt den bereits registrierten neuen Schlüssel.
3. **Nach importierter Übergabe lokal aktivieren** wählen und bestätigen.
   Eine passende bisherige lokale Verwaltung wird zuerst geschützt archiviert;
   eine fremde Verwaltung wird nicht ersetzt. Bei einem abgebrochenen Versuch den
   Schritt erneut ausführen, vorhandene Dateien nicht manuell löschen.
4. Dialog schließen und die Gruppenverwaltung öffnen. Dort wird nun mit dem neuen
   Schlüssel gearbeitet. Vorbereitung und gegebenenfalls Vorgängerarchiv bleiben
   erhalten. Das lokale Archiv ersetzt keine portable private Sicherung.

Offline-Arbeitsplätze vertrauen bis zum Import weiterhin dem alten Schlüssel.
Das Vorgängerarchiv enthält weiterhin einen nutzbaren alten Schlüssel; weder
Archivierung noch Aktivierung sperren bereits vorhandene Kopien aus der Ferne.

Hat ein noch nicht umgestellter Arbeitsplatz inzwischen weitere Änderungen der
alten Verwaltung importiert, passt die ursprüngliche Übergabe möglicherweise
nicht mehr zu seinem Stand. SieEncode weist sie dann ab. Die lokale Registrierung
nicht löschen oder zurücksetzen, sondern die abweichenden Stände mit der
Hauptverwaltung klären. Es gibt dafür keine automatische Zusammenführung.

Beauftragte Gruppenverwalter behalten beim reinen Verwaltungswechsel ihre
bisherigen Vollmachten und ihren separaten Delegatenschlüssel. Nach dem eigenen
Import der Übergabe müssen sie offene Änderungsanträge auf dem neuen Stand erneut
erstellen. Anträge vom alten Stand werden von der neuen Hauptverwaltung abgewiesen.
Weiterhin sind nur die ausdrücklich freigegebenen Gruppen bearbeitbar; ein späterer
Vollmachtsentzug wird wirksam, sobald der neue Stand am Arbeitsplatz übernommen ist.
Die Hauptverwaltung lehnt eingereichte Änderungen bereits anhand ihres eigenen
aktuellen Stands ab.
