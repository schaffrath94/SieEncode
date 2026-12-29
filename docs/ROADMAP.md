# SieEncode 1.0 · Fahrplan und offene Abnahmen

Stand 29.12.2026 für `codex/offline-vault-groups`. Das Ziel ist die erste
Produktfreigabe. Frühere RC-, MSI- und Kollegenkandidaten dienen als
Vergleichsstände. Die bisherige Freigabe eines Einzeltests gilt jeweils nur
für die dazu dokumentierte Konfiguration.

## Was bis dahin zählt

1. **Ein Studio für die tägliche Arbeit.** Teammitglieder prüfen ihren Zugang
   und vergleichen signierte Änderungen je Gerät unter „Mein Zugang“.
   Projektpfade und Leser stehen unter „Ordner und Leser“. Zuständige Personen
   verwalten Gruppen und Vollmachten unter „Verwaltung und Recovery“. Die
   Zentrale arbeitet ohne eigene Oberfläche. Die [Bedienanleitung](SCHLUESSELBIBLIOTHEK-1.0.md)
   führt vom ersten Zugang bis zum Projekt und zeigt die Zuordnung am Beispiel
   von acht Personen.
2. **Eine Schlüsselquelle pro Projekt.** Für gemeinsam gepflegte Schlüssel
   die Bibliothek mit festen ID- und Versionsbezügen nutzen. Ein eigener
   Projekt-Vault bleibt für unabhängige Bestände möglich. Eine bestehende
   Bindung wird nie stillschweigend ersetzt. Offline nutzbar ist der zuletzt
   berechtigt übernommene Bestand. Ein Entzug löscht keine alten Kopien.
3. **Nur das separat installierte Original verwenden.** Die Dateiprüfung
   und der Statustest auf dem Prüfplatz mit 2.3.0 sind bestanden. Die Erkennung
   fragt nach Bestätigung einmal den Reader ab. Für Kartenaufträge fehlen
   noch Nachweise. Es gibt keinen Rückweg zur gebündelten Runtime im Betrieb.
   PDF-Funktionen erhalten. Die visuelle Überarbeitung bleibt zurückgestellt.

## Stand und nächster Nachweis

| Bereich | Was vorliegt | Was noch zu belegen ist |
| --- | --- | --- |
| Einstieg und Arbeitsplatz | [Übersicht, Navigation und Einstellungen](STARTSEITE-UND-EINSTELLUNGEN.md), ungespeicherte Eingaben, Rückkehr zum Entwurf und getrennte Programmvorschau | [Bedienprobe ohne Karte](STARTSEITE-UND-EINSTELLUNGEN.md#kurze-bedienprobe-ohne-karte) mit Windows-Skalierung und echtem Ordnerdialog. Die Readerverbindung getrennt am Testplatz nachweisen. |
| Erstes Projekt | [Bedienweg ohne Karte](ERSTES-PROJEKT.md) bei 1100 × 720, [Projektprüfung in einem neuen Prozess](design/SCHLUESSELBIBLIOTHEK-PROFILTEST.md#was-kann-ich-vor-dem-entsperren-sehen) mit persönlichem Vault und Bibliothek einschließlich schlüsselfreier Vorschau | Die installierte Anwendung mit neuen Kollegen unter getrennten Windows-Profilen prüfen. Ersteinrichtung, Empfängerwahl und erneutes Öffnen nach einem vollständigen Studio-Neustart nachweisen. |
| Studio und Berechtigungen | [Konsolidierung](design/KONSOLIDIERUNG-SCHLUESSELBIBLIOTHEK-2026-12-26.md), lokale Regressionen und WPF-Tests mit synthetischen Daten | Bedienprobe der neuen Dialoge mit Datei- und Bestätigungsdialogen. Auf kleinen Bildschirmen und mit Windows-Skalierung prüfen. |
| Profilverwaltung | [Grundprofile und Varianten](GRUNDPROFILE.md), Eingabelängen, bewusste Auswahl beim Projektstart und Wiederherstellung als neue Version | [Bedienprobe mit Testprofilen](VAULT-TEST-EINFACH-2026-11-21.md) am gemeinsamen Ordner und mit Windows-Skalierung. Kodierrezepte je Variante separat freigeben. |
| Projektanlage | [Getrennte Schlüsselquellen und geprüfte Versionsauswahl](SCHLUESSELBIBLIOTHEK-1.0.md#ich-verwende-die-bibliothek-in-einem-projekt), Zielrechte je Datei und synthetischer Prüfbuild | [Bedienprobe C und C2](VAULT-TEST-EINFACH-2026-11-21.md) mit freigegebenen Testprofilen, geteiltem Ordner, erneuter Anmeldung und zweitem Windows-Profil. Kurze Nummern und Standardwerte anhand der Bytevorschau prüfen. |
| Team und Recovery | [Profiltest](design/SCHLUESSELBIBLIOTHEK-PROFILTEST.md) mit getrennten Prozessen und Datenverzeichnissen unter einem Windows-Konto | Zwei echte Benutzerprofile bzw. Arbeitsplätze, unabhängige Geräte, Wiederherstellung, Entzug und erneuter Abgleich. Für den VM-Test fehlt derzeit eine nutzbare lizenzierte Windows-Umgebung. |
| Zentrale | [Lokaler HTTPS-Test einschließlich Abbruch des Schreibprozesses](design/ABNAHME-LOKAL-2026-12-26.md#abbruch-beim-entzug-eines-zugangs) und [SieTask-Hostingvertrag](design/SIETASK-FARGATE-HOSTING-1.0.md) | Freigegebener Linux-Container, Ingress mit Entra, Geräteidentität und TLS, EFS mit konkurrierenden Tasks, Dienstabbruch unter Last, Wiederanlauf, Sicherung und Wiederherstellung mit unabhängiger Referenz. |
| Separates RFiDGear | [Umstellung, Quelltests und Grenzen](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md), [Installationsabgleich und Start mit 2.3.0 x64](design/RFIDGEAR-230-2026-12-28.md) | [AID- und Dateilisten mit eigener Vollständigkeit](https://github.com/c3rebro/RFiDGear/issues/232), freien Speicher und Fehlerfälle auf dem Original prüfen. Vor einer echten Schlüsselauskunft die Herkunft geladener Module und die Bindung an Auftrag und Karte prüfen. |
| Weitergabe | [Rechte- und Herkunftsprüfung](design/RFIDGEAR-RECHTE-2026-12-26.md), Prüfskript für Pakethinweise | Rechte an Eigen- und Fremdanteilen, Empfängerkreis und native Reader-Dateien am konkreten Paket klären. Der Entwickler hat [zur Herkunft der Erweiterungsbausteine geantwortet](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8103055503). Diese und die weiteren offenen Komponenten vor Weitergabe klären. |
| Installation | [MSI-Prüfung ohne Installation](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md#installer), RC15-Baseline und frühere interne Testpakete | In lizenzierter Windows-Testumgebung Neuinstallation, Upgrade mit Entfernung der gebündelten Runtime, Datenerhalt, Start, Rücknahme und Deinstallation prüfen. Die separate RFiDGear-Installation muss unverändert bleiben. |
| Transponderanalyse | [Karteninfo und Vergleich](KODIERSTATION-UND-ANALYSE.md#karteninfo-und-kennung-ansehen) mit zeitlich begrenzter UID-Anzeige. [Projektvorgaben](KODIERSTATION-UND-ANALYSE.md#prüfumfang-anzeigen) zeigen Anwendungen, Dateien, Größen und Rechte getrennt vom Readerbefund. | Die tatsächlich gemeldete Bytefolge und den Typ je Reader mit freigegebenen Testkarten prüfen. Reale Kartendetails erst aus belastbaren Ergebnissen der Originalschnittstelle darstellen. |
| Kartenbetrieb | [Eingaben, Serien und Listen](KODIERSTATION-UND-ANALYSE.md) mit getrennter Readerabfrage und [Wiederholung nach Fehlern](AUTOMATISCHE-PRUEFUNGEN.md), [sechs erfolgreiche Kodierabläufe und 23 Abbruchfälle](design/RFIDGEAR-KODIERLAEUFE-2026-12-28.md) mit simuliertem Reader | Schlüsselanfragen, Berechtigungsentzug, Kartenwechsel, vollständige Inventur und unabhängiges Rücklesen vor einer technischen Freischaltung nachweisen. Bei FEIG die [Größe und dauerhafte Speicherung von Backup-Dateien](https://github.com/c3rebro/RFiDGear/issues/485) klären. [ELATEC und beide FEIG-Modelle](design/RFIDGEAR-READER-1.0.md) jeweils einzeln mit freigegebenen Testtranspondern abnehmen. |

## Vor einem Kollegentest

1. **Software automatisiert prüfen.** [Tests](AUTOMATISCHE-PRUEFUNGEN.md)
   auf dem konkreten Quellstand ausführen. Unbekannte oder unvollständige
   Resultate dürfen keine Kartenfreigabe ergeben. Keine produktiven Daten.
2. **Getrennte Windows-Konten prüfen.** Die [Teamabläufe](design/TEAMVERWALTUNG-ABNAHME-1.0.md)
   einschließlich Recovery und Entzug mit synthetischen Daten und
   getrennten Anmeldungen durchspielen. Die echte Windows-Umgebung steht
   noch aus. Ein Rollenwechsel im selben Konto reicht hierfür nicht aus.
3. **Paketfolge, Rechte und Installation klären.** Die numerische MSI-Version
   `1.3.0` ist belegt. `1.3.1` ist ein Laborwert. Die Produktbezeichnung
   bleibt offen. Erst nach Freigabe den Kandidaten mit Commit, Prüfsummen,
   Installationsprotokollen und den separat geprüften Hostdateien erfassen.
4. **Gesamtablauf belegen.** Die [Abnahmematrix](design/FREIGABE-KARTENBETRIEB-1.0.md)
   umfasst neue und vorbereitete Karten sowie die Ergänzung vorhandener
   Karten. Jede Variante verlangt echte Kodierung und unabhängiges
   Rücklesen auf freigegebenen Testmedien. Danach die Bedienanleitung
   am konkreten Stand abgleichen.
   Erst nach Abschluss der offenen Abnahmen über eine Weitergabe entscheiden.
   Bis dahin gibt es kein Paket für Kollegen.

[Aktuelle Testbelege](design/AUTONOMOUS-PROGRESS.md) ·
[UX-Entscheidungen und Historie](design/RELEASE-FIRST-UX-2026-11-21.md) ·
[RC15-Referenz](baseline/README.md)
