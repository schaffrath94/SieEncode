# Vault-Abnahmetest für SieEncode 1.0 (später gemeinsam ausführen)

**Plan, kein bereits durchgeführter Test.** Für Version 1.0 setzen wir bei **null veröffentlichten SieEncode-Projekten, null alten Projekt-Vaults und keiner Migrationspflicht** an. Software-Testkandidaten aus der Entwicklung sind **keine** früheren Produktiv-Releases. Es werden nur erfundene Testidentitäten, Gruppen und Karten verwendet.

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

## C · Neues Gruppenprojekt und Zugang prüfen

1. Mit einem für `Test-Lokal` berechtigten Benutzer **Neues Projekt** öffnen, Profil und Testwerte ausfüllen und Kartenschlüssel vorbereiten.
2. `Gruppen-Vault für dieses Projekt einrichten` wählen. Der Dialog muss ohne Registrierung, ohne Gruppenmitglieder oder ohne aktiven Recovery-Zugang den **konkreten fehlenden Schritt** erklären und Erstellung verweigern.
3. Richtige Bibliothek und `Test-Lokal` auswählen, neuen eindeutigen Projektnamen eingeben, ausdrücklich bestätigen. Erwartung: neue Projekt-ID, verschlüsselter Projekt-Vault, authentisiertes Wiederöffnen; **kein** unverschlüsseltes Schlüsselmaterial in der Projektdefinition.
4. **Kollege:** Freigegebenes neues Gruppenprojekt mit lokal importiertem Gruppenstand und eigenem Windows-Schlüssel öffnen. `Test-Andere` sowie unberechtigte Windows-Benutzer müssen zuverlässig abgewiesen werden. Bei einer Ablehnung soll die Oberfläche Hauptverwaltung/Freigabe/Import/Vault-Abgleich erklären, **nicht** zum Erzeugen neuer Kartenschlüssel auffordern.

## D · Änderung und Entzug

1. Hauptverwaltung entzieht dem Testkollegen die Gruppe, signiert und exportiert den geänderten Stand. Der Kollege importiert die neue Revision. Am Testprojekt den **Empfängerabgleich** durch berechtigte Person ausdrücklich ausführen.
2. Der aktuelle Vault muss den entzogenen Zugang ablehnen. Frühere **absichtlich separat erzeugte Offline-Kopien** ggf. weiter zugänglich: eine dokumentierte technische Grenze, **keine** Fernsperre. Für produktive Karten ersetzt das keine Schlüsselrotation.
3. Zusätzlich separaten Recovery-Zugang, legitime Freigabewiederherstellung und gegebenenfalls ausdrücklich erteilte **Verwaltungsvollmacht** prüfen. Gruppenmitgliedschaft allein darf keine signierten Verwaltungsänderungen erlauben.

## E · Abschluss des einzigen gebündelten Meilensteintests

Zusammen mit Projekten, Kodierstation und Kartenuntersuchung Windows-WPF-Build, UI-Smoketests, echte Zwei-Benutzer-Verifikation und freigegebene Testkarten prüfen; danach MSI-/Upgrade-, Datenerhaltungs- und Sicherheitstest. Kein Mini-Release je UI-Commit.

**Rückmeldungen:** Status, Bedienfehler und unkritische Screenshots – **keine** Fingerabdrücke, Schlüssel, Passphrasen, privaten Sicherungen oder Kundendaten öffentlich teilen. Nur ein tatsächlich gemeinsam abgenommener Kandidat darf später als erstes Release 1.0 veröffentlicht werden.
