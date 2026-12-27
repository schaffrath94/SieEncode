# SieEncode 1.0 · Fahrplan und offene Abnahmen

Stand 27.12.2026 für `codex/offline-vault-groups`. Das Ziel ist die erste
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
3. **Die offizielle RFiDGear-Bridge getrennt erproben.** Bis zur technischen
   und rechtlichen Prüfung bleibt die bisherige Runtime für Kartenaktionen
   aktiv. Der Wechsel ist frühestens nach der ersten Freigabe vorgesehen.
   Bestehende PDF-Funktionen bleiben erhalten. Die visuelle PDF-Überarbeitung
   ist zurückgestellt.

## Stand und nächster Nachweis

| Bereich | Was vorliegt | Was noch zu belegen ist |
| --- | --- | --- |
| Einstieg und Arbeitsplatz | [Übersicht, Navigation und Einstellungen](STARTSEITE-UND-EINSTELLUNGEN.md), ungespeicherte Eingaben, Rückkehr zum Entwurf und getrennte Programmvorschau | [Bedienprobe ohne Karte](STARTSEITE-UND-EINSTELLUNGEN.md#kurze-bedienprobe-ohne-karte) mit Windows-Skalierung und echtem Ordnerdialog. Die Readerverbindung getrennt am Testplatz nachweisen. |
| Erstes Projekt | [Bedienweg ohne Karte](ERSTES-PROJEKT.md) bei 1100 × 720, [Projektprüfung in einem neuen Prozess](design/SCHLUESSELBIBLIOTHEK-PROFILTEST.md#was-kann-ich-vor-dem-entsperren-sehen) mit persönlichem Vault und Bibliothek einschließlich schlüsselfreier Vorschau | Die installierte Anwendung mit neuen Kollegen unter getrennten Windows-Profilen prüfen. Ersteinrichtung, Empfängerwahl und erneutes Öffnen nach einem vollständigen Studio-Neustart nachweisen. |
| Studio und Berechtigungen | [Konsolidierung](design/KONSOLIDIERUNG-SCHLUESSELBIBLIOTHEK-2026-12-26.md), lokale Regressionen und WPF-Tests mit synthetischen Daten | Bedienprobe der neuen Dialoge mit Datei- und Bestätigungsdialogen. Auf kleinen Bildschirmen und mit Windows-Skalierung prüfen. |
| Profilverwaltung | [Grundprofile und Varianten](GRUNDPROFILE.md), Eingabelängen, bewusste Auswahl beim Projektstart und Wiederherstellung als neue Version | [Bedienprobe mit Testprofilen](VAULT-TEST-EINFACH-2026-11-21.md) am gemeinsamen Ordner und mit Windows-Skalierung. Kodierrezepte je Variante separat freigeben. |
| Projektanlage | [Getrennte Schlüsselquellen und geprüfte Versionsauswahl](SCHLUESSELBIBLIOTHEK-1.0.md#ich-verwende-die-bibliothek-in-einem-projekt), Zielrechte je Datei und synthetischer Prüfbuild | [Bedienprobe C und C2](VAULT-TEST-EINFACH-2026-11-21.md) mit freigegebenen Testprofilen, geteiltem Ordner, erneuter Anmeldung und zweitem Windows-Profil. Kurze Nummern und Standardwerte anhand der Bytevorschau prüfen. |
| Team und Recovery | [Profiltest](design/SCHLUESSELBIBLIOTHEK-PROFILTEST.md) mit getrennten Prozessen und Datenverzeichnissen unter einem Windows-Konto | Zwei echte Benutzerprofile bzw. Arbeitsplätze, unabhängige Geräte, Wiederherstellung, Entzug und erneuter Abgleich. Für den VM-Test fehlt derzeit eine nutzbare lizenzierte Windows-Umgebung. |
| Zentrale | [Lokaler HTTPS-Test ohne SieTask](design/ABNAHME-LOKAL-2026-12-26.md) und [SieTask-Hostingvertrag](design/SIETASK-FARGATE-HOSTING-1.0.md) | Freigegebener Linux-Container, Ingress mit Entra, Geräteidentität und TLS, EFS mit konkurrierenden Tasks, Wiederanlauf, Sicherung und Wiederherstellung mit unabhängiger Referenz. |
| Separater RFiDGear-Host | [Echter Start und Status der geprüften x64-Installation 2.1.1](design/RFIDGEAR-ORIGINALINSTALLATION-2026-12-27.md), [lokale Projektvorschau und Vergleich der Prüfergebnisse](design/RFIDGEAR-PRUEFUMFANG-2026-12-27.md), [simulierte Kartenfreigabe](design/RFIDGEAR-UID-PRUEFUNG-2026-12-27.md) und [Quelltest zu 2.3.0.0](design/RFIDGEAR-PRUEFUMFANG-2026-12-27.md#ergänzung-zum-zusammengeführten-quellstand-2300) | [Nach 2.3.0 die AID-Liste mit #427 auf `master` prüfen](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8119804824). Danach die Dateiliste und die getrennte Vollständigkeit jeder Liste prüfen. Vor einer Umschaltung das Zielpaket, die Herkunft geladener Module und das Verhalten an Hardware prüfen. Der Kollegentest bleibt bei SieEncode.Runtime. |
| Weitergabe | [Rechte- und Herkunftsprüfung](design/RFIDGEAR-RECHTE-2026-12-26.md), Prüfskript für Pakethinweise | Rechte an Eigen- und Fremdanteilen, Empfängerkreis und native Reader-Dateien am konkreten Paket klären. Der Entwickler hat [zur Herkunft der Erweiterungsbausteine geantwortet](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8103055503). Diese und die weiteren offenen Komponenten vor Weitergabe klären. |
| Installation | RC15-Referenz und interne Testpakete | Versionsfolge festlegen, dann MSI mit Studio- und Runtime-Stand, Inhalt und SHA-256 festhalten. Neuinstallation, Upgrade, Start und Deinstallation mit Datenerhalt in einer isolierten Umgebung prüfen. |
| Kartenbetrieb | [Kodierstation und Transponderanalyse](KODIERSTATION-UND-ANALYSE.md), synthetischer Projektvergleich, Serienfehler und Rückkehr nach simuliertem Prozessende | [Hardwareabnahme](HARDWARE-ABNAHME.md) mit dem identifizierten Kandidaten, geeignetem Reader und freigegebenem Testtransponder. Auftragsstatus und unabhängiges Rücklesen getrennt belegen. |

## Nächster gemeinsamer Teststand

Die lokalen Softwareprüfungen zuerst abschließen. Für einen internen Test mit
Kollegen die Weitergaberechte und den Versionspfad vor dem Verpacken klären.
Die [Testschritte für Teammitglieder und Verwaltung](design/TEAMVERWALTUNG-ABNAHME-1.0.md)
lassen sich unabhängig von einer produktiven SieTask-Instanz mit synthetischen
Daten vorbereiten. Die Plattform- und Hardwareabnahme bleibt für die Freigabe
offen, bis echte Ergebnisse vorliegen.

**Installer vorbereiten.** Für die internen Kandidaten ist die numerische
MSI-Version `1.3.0` belegt. `VERSION` und der Entwicklungsbuild tragen
historische Bezeichnungen. Der Paketbau setzt jetzt eine ausdrückliche
Produktbezeichnung und eine getrennte MSI-Version voraus. Die
[reine Eingangsprüfung](design/ABNAHME-LOKAL-2026-12-26.md#installer-vorbereiten)
prüft die bisherige Produktfamilie, Versionsfolge und Runtime-Dateien.
`1.3.1` wurde als nächsthöhere MSI-Version rechnerisch geprüft. Die Wahl der
Produktbezeichnung und das tatsächliche Upgrade sind noch offen.

[Aktuelle Testbelege](design/AUTONOMOUS-PROGRESS.md) ·
[UX-Entscheidungen und Historie](design/RELEASE-FIRST-UX-2026-11-21.md) ·
[RC15-Referenz](baseline/README.md)
