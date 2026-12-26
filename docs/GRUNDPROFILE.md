# SieEncode · Grundprofile und Varianten

## Ein Projekt anlegen

1. Auf der Übersicht „Neues Projekt“ wählen.
2. Bei mehreren Grundprofilen in „Suche“ einen Namen, eine ID, einen Code,
   eine Version, eine Anwendung oder ein Eingabefeld eingeben. Mehrere
   Suchwörter lassen sich kombinieren. Die Liste zeigt nur Grundprofile.
   Die Zeile auswählen, auch wenn nur ein Treffer übrig bleibt.
3. ID und Version mit dem Auftrag vergleichen. Unter „Eingaben je Karte“ steht
   zum Beispiel, ob eine Ausweisnummer vier oder sieben Ziffern hat. Die
   Vorschau unter der Liste unterscheidet zusätzlich die einmaligen Projektdaten
   von den Eingaben für jede Karte. Sie zeigt an, ob es eine Vorgabe gibt.
   Die angegebene Länge gilt für die Eingabe. Das Kodierrezept regelt die
   Ausgabe und gegebenenfalls das Auffüllen.
4. „Mit dieser Variante starten“ wählen. „Abbrechen“ lässt einen geöffneten
   Entwurf unverändert. Bei genau einem verfügbaren Grundprofil öffnet
   SieEncode den Projekteditor direkt.
5. „Projektname“ und „Kartenvorgang“ prüfen. Unter „2 · Profile“ die Kennung
   bei „Grundprofil · Variante“ kontrollieren. Zusatzprofile nach Bedarf
   anklicken. Ein zweiter Klick entfernt den Haken. Bei einer doppelten
   Anwendungs-ID oder widersprüchlichen Felddefinition bleibt die bisherige
   Auswahl erhalten. Für „Bestehende Karte um Zusatzprofil erweitern“ braucht
   es mindestens ein Zusatzprofil mit einer neuen Anwendung.
6. Bei einer geänderten Auswahl die angezeigten Stände prüfen und dann
   „Aktuelle Profilstände verbindlich übernehmen“ wählen. „3 · Projektdaten“
   ausfüllen und über „Zu den Schlüsseln“ die
   [Schlüsselquelle festlegen](SCHLUESSELBIBLIOTHEK-1.0.md#ich-verwende-die-bibliothek-in-einem-projekt).
   Nach einem Wechsel die Schlüsselplätze und die Zuordnung erneut prüfen.

Wenn ungesicherte Schlüssel beim Wechsel entfallen würden, zuerst die
Schlüssel im bisherigen Projekt sichern. Die Projektdatei allein enthält
keine Schlüsselwerte. Die Profilwahl löst keinen Kartenvorgang aus.

Hat jemand den ausgewählten Profilstand seit dem Öffnen geändert, zeigt
der Projekteditor „Profile neu laden“ an. Vor der Übernahme Version und
Inhalt vergleichen. Bei unerwarteten Änderungen den Verantwortlichen für
die gemeinsame Bibliothek einbeziehen. Auch eine unveränderte Versionsnummer
bei abweichendem Inhalt erfordert eine Entscheidung.

## Wenn noch kein Grundprofil vorhanden ist

SieEncode liefert keine fachlichen Profile mit. In der Standardansicht führt
„Neues Projekt“ bei fehlendem Grundprofil zu „Einstellungen“ → „Ordner und Leser“.
Unter „Gemeinsame Profilbibliothek“ mit „Ordner wählen“ den gemeinsamen
**übergeordneten Ordner** auswählen und „Einstellungen speichern“ drücken.
Er enthält `base` für Grundprofile, `customer` für Zusatzprofile und `history`
für archivierte Stände. Bei einem getrennten Netzlaufwerk zuerst die
Verbindung prüfen.

Wer die Profile pflegt, öffnet in der erweiterten Ansicht „Profile und Historie“.
Unter „Profile anlegen und importieren“ stehen drei Wege zum Grundprofil bereit.

- „Neues Grundprofil“ öffnet den leeren Editor.
- „Aus JSON importieren“ erwartet ein SieEncode-Profil mit `profile.kind = base`.
- „Aus rfPrj ableiten“ analysiert eine vorhandene Datei schreibgeschützt
  und erstellt einen Vorschlag ohne Schlüsselwerte.

Bei beiden Importwegen vor der Übernahme ID, Name, Version, Anwendungen
und den gekürzten Inhaltsfingerabdruck prüfen. Für ein Zusatzprofil gibt es
„Neues Zusatzprofil“ und „Bestehendes rfPrj importieren“. Unter „Profilordner und
Historie“ lassen sich die drei Ordner öffnen. In der Bibliothek dürfen
weder produktive Schlüsselwerte noch private Sicherungen liegen.

## Eine Variante oder eine neue Version?

| Gewünschtes Ergebnis | Vorgehen unter „Profile und Historie“ |
| --- | --- |
| Zwei unterschiedliche Nummernformate parallel verwenden | Das Grundprofil auswählen und „Neue Variante erstellen“ wählen. Die Kopie erhält eine eigene Profil-ID und beginnt bei Version 1.0. |
| Ein bestehendes Profil fachlich korrigieren | „Ausgewähltes Profil bearbeiten“ wählen. Die ID bleibt gleich. Eine bisher unbenutzte Version eintragen. |
| Ein Zusatzprofil als Vorlage nutzen | Das Zusatzprofil auswählen und „Zusatzprofil duplizieren“ wählen. |
| Ein vorhandenes Grundprofil direkt verwenden | Zeile prüfen und „Projekt mit dieser Variante“ wählen. |

Eine Kopie darf keine bereits verwendete ID ersetzen. Schreibgeschützte
Vorlagen lassen sich kopieren. Für die Pflege einer Version ist ein
verwalteter Profilstand erforderlich.

### Die Eingabe einer neuen Variante einstellen

1. Die vorgeschlagene „Profil-ID“ und den „Code“ prüfen. Einen aussagekräftigen
   Namen vergeben, etwa **Testausweis kurz**.
2. Unter „Variablen“ ein vorhandenes Feld auswählen oder „Neu“ wählen.
   „Im Projekt“ gilt einmal je Projekt, „Je Karte“ bei jeder Kodierung.
   Den „Datentyp“ festlegen.
3. Unter „Längenregel“ genau eine Regel auswählen. „Feste Länge“ nimmt eine
   Zeichenanzahl, „Mehrere Längen“ eine Liste wie `4,7` und „Von / bis“
   eine Untergrenze, eine Obergrenze oder beides.
4. „Variable übernehmen“ aktualisiert den Entwurf. „Eingaben zurücksetzen“
   verwirft die noch offenen Eingaben dieses Bereichs. Bis zur Entscheidung
   bleiben die anderen Bereiche und „Speichern“ gesperrt.
5. Die Verwendungsorte unter dem Eingabefeld beachten. Bei Bedarf unter
   „Applications und Dateien“ die Anwendung und die Datei auswählen.
   Nach einer Bearbeitung „Application übernehmen“ bzw. „Datei übernehmen“
   wählen. Unter „Kodierrezept“ die Ausgabebreite und die Vorschau zur
   Dateigröße prüfen. Geänderte Schritte mit „Baustein übernehmen“ bestätigen.
6. „Prüfen“ und anschließend „Speichern“ wählen. Vor dem Speichern liegt
   die Änderung nur im Entwurf.

## Einen früheren Stand prüfen oder wiederherstellen

1. Die Zeile auswählen und „Historie / Wiederherstellen“ öffnen.
2. Den archivierten Vorgänger markieren und den Vergleich zum aktuellen
   Stand prüfen. Bei einem Integritätsfehler bleibt die Wiederherstellung
   gesperrt.
3. Eine noch freie Version eintragen, „Als neue Version wiederherstellen“
   wählen und nach erneutem Vergleich bestätigen. SieEncode legt eine neue
   Version derselben ID und desselben Profiltyps an. Der bisherige Stand wird
   archiviert. Eine zwischenzeitliche Änderung durch eine andere Person
   erfordert eine neue Prüfung.
4. Mit „Profile neu laden“ die Ansicht aktualisieren. Bestehende Projekte
   bleiben an ihre bisherige Version und den Inhaltsfingerabdruck gebunden.
   Abweichungen sperren den Build bis zur bewussten Übernahme im Projekt.

Profile enthalten Struktur, Rechte, Schlüsseltypen, Anzahl der Schlüsselplätze
und Kodierrezepte. Schlüsselwerte gehören in die Schlüsselbibliothek oder in
einen geschützten Projekt-Vault. Das Anlegen einer Profilvariante vergibt
keine Zugriffsrechte auf einen dieser Bestände.
