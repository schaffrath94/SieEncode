# Das erste Projekt in SieEncode prüfen

Interne Bedienprüfung · Standardansicht · Stand 27.12.2026

**Ziel** ist ein geprüftes Testprojekt mit einer Eingabe, die beim Wechsel
in die Transponderanalyse erhalten bleibt. Dafür bleiben Leser und Karten
unbenutzt. Nur die bereitgestellten Testordner und erfundene Daten verwenden.
Keine vorhandenen Projekte oder Freigaben ändern.

## 1 · Arbeitsplatz vorbereiten

1. Auf der „Übersicht“ den Bereich „Ordner und Leser“ öffnen. Über
   „Ordner wählen“ den gemeinsamen Testordner für Projekte und den
   übergeordneten Profilordner auswählen. Den separaten Sicherungsordner
   außerhalb der Projektbibliothek prüfen. „Einstellungen speichern“ wählen.
2. Unter „Mein Zugang“ auf „Status neu prüfen“ klicken. Einen vorhandenen
   Testzugang wiederverwenden. Fehlt er, „Persönlichen Zugang einrichten“
   wählen und einmalig „Neue persönliche Identität anlegen“.
3. Für die Schlüsselbibliothek benötigt das Gerät eine Teamfreigabe. Nur
   die öffentliche Einladung an die Hauptverwaltung geben. Die Fingerabdrücke von Gerät und
   Verwaltung unabhängig abgleichen. Nach Erhalt der öffentlichen Datei
   „Ersten Gruppenstand registrieren“ wählen. Bei vorhandener Registrierung „Aktualisierten Gruppenstand
   importieren“ verwenden. Unter „Schlüsselbibliothek öffnen“ den verfügbaren
   Testbestand prüfen. Eine Gruppenregistrierung allein liefert keine Schlüssel.

Für ein eigenes Testprojekt mit persönlichem Vault genügen die Schritte 1 und 2.
Bei einem bereits angelegten Testprojekt über „Zu meinen Projekten“ die
richtige Zeile wählen und direkt mit Abschnitt 4 fortfahren.

## 2 · Einen Entwurf beginnen

„Zu meinen Projekten“ → „Neues Projekt“ wählen. Bei mehreren Varianten
die vom Team vorgegebene Kennung und Eingabelänge abgleichen und „Mit dieser
Variante starten“ wählen. Unter „1 · Projekt“ einen eindeutigen Namen eintragen,
etwa **Schulung 17**. Unter „2 · Profile“ die Kennung und unter „3 · Projektdaten“
die Pflichtfelder prüfen. „Zu den Schlüsseln“ führt zur Auswahl.

## 3 · Eine Schlüsselquelle verwenden

**A · Die Schlüssel des Teams sind in der Bibliothek**

1. „Schlüssel aus Bibliothek wählen“. Freigegebene Gruppe und Gerät
   kontrollieren. Fehlt der Bestand, „Zugang einrichten“ wählen, den
   Zugriff klären und mit „← Zurück“ zum Entwurf zurückkehren.
   In diesem Fall keine Ersatzschlüssel erzeugen.
2. Unter „Vor dem Lauf · bisherige Schlüssel“ die vereinbarten Ausgangsschlüssel und unter „Nach dem Lauf · Zielschlüssel“ die Zielversionen
   wählen. „Zum nächsten offenen Platz“ hilft bei fehlenden Angaben.
3. „Auswahl prüfen“ und die Zuordnung je Platz abgleichen. Nur wenn sie
   stimmt, bei Bedarf bestätigen und „Schlüsselzuordnung übernehmen“.
   „Projekt speichern“ und „Projekt sicher prüfen“ wählen. Hier entsteht
   kein zweiter Projekt-Vault.

**B · Ein neues, unabhängiges Testprojekt mit persönlichem Vault**

1. „Neue Schlüssel erzeugen“ und dann „Zwischenspeichern“ wählen. Die
   Schlüssel sind zu diesem Zeitpunkt noch ungesichert. SieEncode lässt
   den Prüfbuild erst nach erfolgreicher Sicherung zu.
2. Über „Mehrbenutzerzugriff“ den eigenen Testzugang kontrollieren.
   „Zur Empfängerliste hinzufügen“ wählen und die Empfängerliste prüfen.
   Nur das vorgesehene Testgerät freigeben. Eine eigene Recovery-Passphrase
   für das Testprojekt zweimal eingeben und getrennt aufbewahren.
   „Vault sicher freigeben“ wählen.
3. „Projekt speichern, prüfen und bauen“ wählen. Beim späteren Öffnen
   im Editor „Vault entsperren“ verwenden. Bei passendem persönlichem
   Zugang ist die Recovery-Passphrase im Alltag nicht erforderlich.

Für ein Projekt mit eigenen Schlüsseln und Gruppen-Vault wählt ein
berechtigtes Teammitglied „Gruppen-Vault für dieses Projekt einrichten“. Die [Anleitung für Gruppenprojekte](OFFLINE-GRUPPEN-SCHNELLSTART.md#wie-bekommt-das-projekt-seine-schlüssel) beschreibt die Einrichtung.

## 4 · Vom Projekt zur Station

1. Bei einem neuen Entwurf nach erfolgreicher Prüfung „Projekt schließen“
   wählen. Die gespeicherte Zeile muss in der Bibliothek sichtbar sein.
   Den Projektnamen kontrollieren.
2. „Zur Kodierstation“ wählen. In der Station den Projektnamen erneut prüfen.
   Ein geschütztes Projekt bei Bedarf entsperren.
3. Unter „Kartendaten lokal prüfen“ direkt mit der Eingabe fortfahren. Für
   eine getrennte Kontrolle der Projektdateien gibt es „Projekt prüfen“.
   Die Eingabeprüfung im nächsten Schritt enthält bereits die Projektprüfung.
   Beide sind ohne RFiDGear möglich.

## 5 · Eingabe und Rückweg kontrollieren

1. Im Kartennummernfeld einen erfundenen passenden Wert eintragen, etwa
   **000123** bei sechs Stellen. Weitere Pflichtfelder ausfüllen. „Daten lokal
   prüfen (Enter)“ wählen. „DATEN LOKAL GEPRÜFT“ muss erscheinen. Dafür
   wird keine Nummer verbraucht. „Transponder erkennen“ nicht betätigen.
2. „Karten untersuchen“ → „Transponderanalyse“ öffnen. Links
   „Projektvorgaben“ und dann „Projekt wählen“ anklicken. In „Suchen“ einen
   Text ohne Treffer eintragen. Projektaktionen müssen gesperrt sein.
3. Den Suchtext löschen und die ursprüngliche Zeile erneut markieren.
   „← Zurück“ wählen. Die Prüfvorlage muss wieder denselben Namen zeigen.
   „Prüfumfang anzeigen“ öffnet die [lokale Vorschau](KODIERSTATION-UND-ANALYSE.md#prüfumfang-anzeigen).
   Links eine AID wählen, rechts eine Datei anklicken. Größe und Rechte
   gehören zum gespeicherten Projekt. „PROJEKT · SOLLWERTE“ bleibt sichtbar.
4. Über „Karten kodieren“ zur Station zurückkehren. Die Nummer muss erhalten
   sein. Dasselbe über „Projekte“ → „Bibliothek“ → „Zur Kodierstation“
   prüfen. Unter „Weitere Projektaktionen · untersuchen, Ordner und Löschen“
   würde „Auftrag neu laden“ nach Rückfrage die Eingaben verwerfen. Für
   diese Probe den Auftrag geöffnet lassen.

## Rückmeldung

Bitte Version, gewählten Weg A oder B, Schritt, letzte Schaltfläche,
erwartetes und tatsächliches Ergebnis sowie Fenstergröße und Windows-Skalierung
nennen. Nur anonymisierte Testdaten verwenden. Keine Passphrasen, Schlüssel,
Einladungen oder Vault-Dateien mitsenden.

[Einrichtung](STARTSEITE-UND-EINSTELLUNGEN.md) · [Schlüsselbibliothek](SCHLUESSELBIBLIOTHEK-1.0.md) · [Stationsanleitung](KODIERSTATION-UND-ANALYSE.md)
