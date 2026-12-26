# Vault-Abnahmetest für SieEncode 1.0 (später gemeinsam ausführen)

**Plan, kein bereits durchgeführter Test.** Für Version 1.0 setzen wir bei **null veröffentlichten SieEncode-Projekten, null alten Projekt-Vaults und keiner Migrationspflicht** an. Software-Testkandidaten aus der Entwicklung sind **keine** früheren Produktiv-Releases. Es werden nur erfundene Testidentitäten, Gruppen und Karten verwendet.

## Vor der Teamprobe

Die [kurze Bedienprobe ohne Karte](STARTSEITE-UND-EINSTELLUNGEN.md#kurze-bedienprobe-ohne-karte) in einem isolierten Testprofil durchführen. Unter `Einstellungen` → `Ordner und Leser` den gemeinsamen Testordner und die Testprofile prüfen. Offene Eingaben speichern oder gezielt zurücksetzen. Für die Zugangsprüfung wird kein Leser benötigt.

Für neue Kollegen beschreibt [Das erste Projekt in SieEncode prüfen](ERSTES-PROJEKT.md) die beiden Einstiege über die Schlüsselbibliothek oder einen persönlichen Vault. Die folgende Teamprobe prüft eigene Berechtigungen je Windows-Benutzer.

## A · Eigenen Zugang auf zwei Windows-Benutzern einrichten

1. Für den Sammeltest zwei getrennte Windows-Konten als Hauptverwaltung und Teammitglied verwenden. Bereits ausdrücklich angelegte Testidentitäten weiterverwenden.
2. Beide öffnen `Einstellungen → Mein Zugang → 1 · Mein persönlicher Vault-Zugang`. Ohne Zugang `Persönlichen Zugang einrichten` und einmalig `Neue persönliche Identität anlegen` wählen. Bei vorhandenem Zugang `Eigenen Zugang ansehen / Einladung exportieren` wählen. Gleichnamige Zugänge anhand des vollständigen Fingerabdrucks ausdrücklich auswählen.
3. Das Teammitglied wählt `Öffentliche Einladung exportieren` und gibt der Hauptverwaltung die öffentliche Datei. Den Gerätefingerabdruck unabhängig bestätigen, etwa telefonisch. Die Einladung allein erteilt keine Gruppenrechte.

Beim bloßen Öffnen und Schließen weder eine Identität erzeugen noch Einstellungen speichern. Die persönliche Einrichtung muss ohne erreichbaren Projektordner gelingen.

## B · Erste Gruppenverwaltung und Berechtigungen

1. Die Hauptverwaltung öffnet `Einstellungen → Verwaltung und Recovery → Ich verwalte Personen und Gruppen · Hauptverwaltung → Schlüssel, Kunden und Gruppen verwalten`. Nur für den ersten neuen Testverbund unter `Recovery und Verwaltung → Nur bei Neugründung · eigene Hauptverwaltung anlegen → Neue unabhängige Hauptverwaltung erstellen` eine Verwaltung anlegen. Privaten Signierschlüssel getrennt sichern.
2. In `Personen und Geräte` über `Person hinzufügen` die Testperson anlegen und `Geräteeinladung zur Person hinzufügen` wählen. Fingerabdruck unabhängig bestätigen. Unter `Gruppen` über `Gruppe hinzufügen` eine Gruppe Test-Lokal anlegen. `Mitglieder zuordnen` wählen, die Testperson anhaken, `In Entwurf übernehmen` und `Änderungen signiert speichern` wählen. Optional für die Negativprobe eine zweite Gruppe Test-Andere ohne diese Person anlegen und speichern.
3. Unter `Einstellungen → Verwaltung und Recovery → Recovery und Wechsel der Hauptverwaltung · Spezialfälle → Separate Recovery-Identität einrichten` auf dem vorgesehenen Testarbeitsplatz eine getrennte Recovery-Identität erstellen, privat geschützt sichern und Wiederherstellung prüfen. Die Hauptverwaltung bestätigt die öffentliche Recovery-Einladung nach unabhängigem Fingerabdruckabgleich.
4. Über `Aktuellen Gruppenstand für Kollegen exportieren` den signierten Stand weitergeben.
5. Als Teammitglied in `Einstellungen → Mein Zugang` einmalig `Ersten Gruppenstand registrieren` wählen. Bibliotheks-ID und Verwaltungsfingerabdruck unabhängig prüfen und `Verwaltung registrieren` wählen. Unter `Meine Geräte und Gruppen` nur die eigene Zuordnung zu Test-Lokal erwarten. Bei Änderungen `Aktualisierten Gruppenstand importieren`, dann `Mein Zugang` und `Alle Personen und Rechte` prüfen. Erst nach Bestätigung `Geprüften Stand übernehmen` wählen.

Die Anzeige belegt eine lokale Gruppenzuordnung. Den tatsächlichen Zugriff am Projekt prüfen. Öffentliche Dateien dürfen keine privaten Schlüssel enthalten.

## B2 · Grundprofil für den Testauftrag wählen

1. Im isolierten Testordner zwei freigegebene synthetische Grundprofile mit
   unterschiedlichen Eingabelängen verwenden. Unter **Neues Projekt** darf
   keine Variante vorausgewählt sein. Die gewünschte ID suchen, markieren,
   Eingaben je Karte prüfen und `Mit dieser Variante starten` wählen.
2. Unter `2 · Profile` ID und Längen vergleichen. Ein zusätzliches Profil mit
   derselben Anwendungs-ID wählen. Die bisherige Auswahl und die eingegebenen
   Projektdaten müssen erhalten bleiben. Eine Erweiterung ohne passende neue
   Anwendung muss auf das fehlende Zusatzprofil hinweisen.
3. In der erweiterten Ansicht `Profile und Historie` öffnen. Das Grundprofil
   markieren und `Neue Variante erstellen` wählen. Unter `Variablen` eine
   Eingabe ändern. Vor `Variable übernehmen` muss `Speichern` gesperrt sein.
   `Eingaben zurücksetzen` wählen und das Fenster mit `Schließen` verlassen.
   Mit `Profile neu laden` prüfen, dass keine Kopie gespeichert wurde.
4. Bei gemeinsamer Testbibliothek nur an einer separaten Testkopie auf zwei
   Arbeitsplätzen die Bearbeitung öffnen. Den ersten Stand mit einer neuen
   Version speichern. Der zweite darf ihn mit seinem älteren Entwurf nicht
   überschreiben. Die [Anleitung zu Profilen](GRUNDPROFILE.md) erklärt den
   Vergleich zum archivierten Stand.

## C · Neues Gruppenprojekt und Zugang prüfen

1. Mit einem für `Test-Lokal` berechtigten Benutzer **Neues Projekt** öffnen. Bei mehreren Grundprofilen die Zeile mit der vorgesehenen ID und Eingabelänge wählen und `Mit dieser Variante starten` bestätigen. Unter `1 · Projekt` einen eindeutigen Namen eingeben, unter `2 · Profile` das Testprofil prüfen. Pflichtfelder unter `3 · Projektdaten` ergänzen. `Zu den Schlüsseln` wählen. Beide Quellen müssen erreichbar sein. Für den Gruppen-Vault hier `Neue Schlüssel erzeugen` wählen.
2. `Gruppen-Vault für dieses Projekt einrichten` wählen. Der Dialog muss ohne Registrierung, ohne Gruppenmitglieder oder ohne aktiven Recovery-Zugang den **konkreten fehlenden Schritt** erklären und Erstellung verweigern.
3. Richtige Bibliothek und `Test-Lokal` auswählen, neuen eindeutigen Projektnamen eingeben, ausdrücklich bestätigen. Erwartung: neue Projekt-ID, verschlüsselter Projekt-Vault, authentisiertes Wiederöffnen; **kein** unverschlüsseltes Schlüsselmaterial in der Projektdefinition.
4. **Kollege:** Freigegebenes neues Gruppenprojekt mit lokal importiertem Gruppenstand und eigenem Windows-Schlüssel öffnen. `Test-Andere` sowie unberechtigte Windows-Benutzer müssen zuverlässig abgewiesen werden. Bei einer Ablehnung soll die Oberfläche Hauptverwaltung/Freigabe/Import/Vault-Abgleich erklären, **nicht** zum Erzeugen neuer Kartenschlüssel auffordern.

## C2 · Eigenes Testprojekt mit vorhandenen Bibliotheksschlüsseln

Nur synthetische, freigegebene Schlüssel und ein Testprofil mit bekannten
Dateirechten verwenden. Die Vorlage muss für jeden Typ eine aktive
Version im Testbestand haben.

1. `Neues Projekt` öffnen und die Schritte bis `4 · Schlüssel` wie in C
   wiederholen. `Schlüssel aus Bibliothek wählen` öffnen. Gruppe und Gerät
   prüfen. Noch kein Schlüsselplatz darf vorbelegt sein.
2. Unter `Vor dem Lauf · bisherige Schlüssel` eine Version auswählen.
   Nach einem anderen Kunden suchen. Die Auswahl muss erhalten bleiben.
   `Filter löschen` und `Zum nächsten offenen Platz` wählen.
3. Unter `Nach dem Lauf · Zielschlüssel` die Rollen über `Rechte je Datei`
   mit dem Testprofil abgleichen. Nur die endgültigen Dateirechte dürfen
   erscheinen. Alle Plätze belegen und `Auswahl prüfen` wählen.
4. Bei mehreren Kunden muss die Übernahme bis zur Bestätigung gesperrt bleiben.
   Mit `Auswahl bearbeiten` eine Version ändern. Erneut `Auswahl prüfen`
   wählen und bei Bedarf neu bestätigen.
5. `Schlüsselzuordnung übernehmen` wählen. Unter `Festgelegte Schlüsselversionen`
   prüfen, dann `Projekt sicher prüfen`. Es dürfen kein separater Projekt-Vault
   und keine bleibenden Kartenaufträge im Projektordner entstehen.
6. Projekt schließen, erneut öffnen und mit `Bibliotheksschlüssel zuordnen`
   die Versionen vergleichen. `Abbrechen` muss die Definition erhalten.
   Keine Kartenvorgänge starten.

## C3 · Station ohne Kartenaktion prüfen

Mit dem synthetischen Testprojekt die [erste Bedienprobe ohne Karte](KODIERSTATION-UND-ANALYSE.md#erste-bedienprobe-ohne-karte)
durchführen. Projektprüfung, Rückkehr aus der Projektwahl, Erhalt der Eingabe
und die Sperre bei abweichender Projektauswahl protokollieren.
Bei einer aktiven Sitzung vor einem Wechsel den Bericht speichern.
Für die Hardwareprüfung gelten der separate Auftrag und der Abnahmeplan.

## D · Änderung und Entzug

1. Hauptverwaltung entzieht dem Testkollegen die Gruppe, signiert und exportiert den geänderten Stand. Der Kollege importiert die neue Revision. Am Testprojekt den **Empfängerabgleich** durch berechtigte Person ausdrücklich ausführen.
2. Der aktuelle Vault muss den entzogenen Zugang ablehnen. Frühere **absichtlich separat erzeugte Offline-Kopien** ggf. weiter zugänglich: eine dokumentierte technische Grenze, **keine** Fernsperre. Für produktive Karten ersetzt das keine Schlüsselrotation.
3. Zusätzlich separaten Recovery-Zugang, legitime Freigabewiederherstellung und gegebenenfalls ausdrücklich erteilte **Verwaltungsvollmacht** prüfen. Gruppenmitgliedschaft allein darf keine signierten Verwaltungsänderungen erlauben.

## E · Abschluss des einzigen gebündelten Meilensteintests

Zusammen mit Projekten, Kodierstation und Kartenuntersuchung Windows-WPF-Build, UI-Smoketests, echte Zwei-Benutzer-Verifikation und freigegebene Testkarten prüfen; danach MSI-/Upgrade-, Datenerhaltungs- und Sicherheitstest. Kein Mini-Release je UI-Commit.

**Rückmeldungen:** Status, Bedienfehler und unkritische Screenshots – **keine** Fingerabdrücke, Schlüssel, Passphrasen, privaten Sicherungen oder Kundendaten öffentlich teilen. Nur ein tatsächlich gemeinsam abgenommener Kandidat darf später als erstes Release 1.0 veröffentlicht werden.
