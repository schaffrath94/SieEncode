# Schlüsselbibliothek mit zwei Rollen prüfen

Der [Testlauf](../../tools/Test-KeyLibraryProfiles.ps1) startet je Schritt einen eigenen
Windows-Prozess. Er verwendet den [Testcode](../../tests/SieEncode.KeyLibraryLab/Program.cs)
und die echten Studio-Bausteine für Benutzerbindung, Signatur, Kundenbereiche,
Projektverweise und Wiederanlauf. Er erzeugt nur synthetische Daten. Es wird
weder eine installierte Anwendung bedient noch ein Reader angesprochen.

| Modus | Ablauf | Aussage |
| --- | --- | --- |
| `Local` | Frameworkabhängiger Test mit zwei Arbeitsordnern unter demselben Benutzer | Softwareablauf und Wiederanlauf. Kein Mehrbenutzernachweis. |
| `Prepare` | Erstellt die eigenständig lauffähige x64-Prüfdatei und testet diese lokal | Funktionsprobe der Datei mit SHA-256 auf einem Windows-Profil. Kein Installer. |
| `VirtualBox` | Verwendet dieselbe überprüfte Datei unter zwei unterschiedlichen lokalen Windows-Konten im Gast | Nur ein erfolgreicher Lauf in diesem Modus zählt hier als Windows-Profiltest. |

## Lokal

Zusätzlich lässt sich der echte HTTPS-Dienst mit
[`./Test-CI.ps1 -LocalSyncOnly`](ABNAHME-LOKAL-2026-12-26.md) prüfen.
Der folgende Profiltest verwendet getrennte Prozesse und den Windows-Benutzerschutz.
Die HTTPS-Probe verwendet getrennte Arbeitsverzeichnisse und Testzertifikate.
Beide ergänzen einander.

Im Studio-Checkout unter Windows mit PowerShell 7 und dem in `global.json` angegebenen
SDK ausführen. Für `Prepare` müssen die passenden .NET- und Windows-Desktop-Pakete
für `win-x64` im lokalen Cache liegen. Der Build nutzt die vorhandene `NuGet.Config`.

```powershell
./tools/Test-KeyLibraryProfiles.ps1 -Mode Local
./tools/Test-KeyLibraryProfiles.ps1 -Mode Prepare
```

`Test-CI.ps1` führt auf Windows mit PowerShell 7 nur `Local` aus. `Prepare` ist für
die spätere Gastprüfung gedacht. Die Datei liegt unter
`tmp/library-lab/SieEncode.KeyLibraryLab.exe`. Die ausgegebene SHA-256 gehört zum
genau geprüften Build. Nach Änderungen am Test, an der Kernbibliothek, der
Projektvorschau in `RFiDGear.Builder.RfPrj` oder der Windows-Schutzklasse
neu vorbereiten. Prüfdateien und Anmeldedaten gehören
weder ins Repository noch in die Kollegenausgabe.

## Zwei echte lokale Konten im Windows-Gast

1. Eine **gültig lizenzierte**, laufende Windows-x64-Test-VM mit Guest Additions
   und zwei verschiedenen lokalen Standardkonten bereitstellen. Die Profile
   müssen nutzbar sein und den jeweiligen persönlichen Windows-Datenschutz
   (DPAPI) unterstützen. Ein abgelaufenes System oder gesperrte Konten vor
   dem Test regulär klären. Keine Domänenkonten oder Arbeitsplatzkennwörter verwenden.
2. Gastnetzwerkkabel, gemeinsame Ordner, gemeinsame Zwischenablage,
   Drag-and-Drop und USB deaktiviert lassen. Der Test ändert diese Einstellungen
   nicht. Im Gast müssen die beiden Testbenutzer in ihren eigenen temporären
   Ordner schreiben und gegenseitig die öffentlichen Testdateien in den
   öffentlichen Dokumenten lesen können.
3. Zwei geschützte Kennwortdateien außerhalb des Checkouts über
   `-LeadPasswordFile` und `-MemberPasswordFile` angeben. VirtualBox liest sie
   über `--passwordfile`. Das Skript benötigt weder Anmeldefenster noch
   Kennwörter als Kommandozeilenargumente. Nur ausdrücklich eingerichtete
   Laborkonten verwenden.
4. Die SHA-256 aus dem erfolgreichen Schritt `Prepare` einsetzen. Beispiel mit
   Platzhaltern für die geschützten Dateipfade und den Prüfnachweis.

```powershell
$lab = @{
    Mode = 'VirtualBox'
    VmName = 'Windows-Testlabor'
    LeadUser = 'LaborA'
    MemberUser = 'LaborB'
    LeadPasswordFile = '<lokaler Pfad A>'
    MemberPasswordFile = '<lokaler Pfad B>'
    ExpectedSha256 = '<64 Hex-Zeichen aus Prepare>'
}
./tools/Test-KeyLibraryProfiles.ps1 @lab
```

Der Gast bleibt im bestehenden Zustand gestartet. Die Vorprüfung verlangt
getrennte lokale Konten, unterschiedliche Windows-SIDs und temporäre Ordner.
Sie lehnt einen Domänengast, erhöhte Testprozesse und einen fehlenden positiven
Windows-Lizenzstatus ab. Die Prüfung dieses Status ersetzt keinen Lizenznachweis.
Der Hash muss auf dem Host und in beiden Profilen übereinstimmen. Eine
bekannte, harmlose DPAPI-Prüfmarke muss im erzeugenden Profil lesbar sein.
Das andere Profil muss die Entschlüsselung ablehnen. Schon eine Abweichung
verhindert das erfolgreiche Testergebnis.

## Was wird geprüft?

| Phase | Erwartetes Ergebnis |
| --- | --- |
| 1–3 · Einladung und Registrierung | Das Mitglied stellt sein öffentliches Gerätezertifikat bereit. Die Hauptverwaltung legt zwei Testkunden an und vergibt Zugriff auf Nord. Die Registrierung prüft den öffentlichen Verwaltungsfingerabdruck. |
| 4–5 · Erster Abruf | Falsche Zuordnung von Signatur zu Gerät und wiederholte Einreichung derselben Anfrage werden abgelehnt. Nur Nord lässt sich öffnen. Anzeigen ist erlaubt, Kopieren und ein vollständiger Verwaltungszugriff sind gesperrt. Das Teamprojekt speichert nur Schlüsselverweise mit festen Versionen. Das persönliche Projekt erhält einen eigenen Vault und einen anderen Empfänger. |
| 6–8 · Wechsel auf Süd | Ein neuer Prozess kann vor dem Abgleich beide Projekte offline für die Projektprüfung öffnen. Die vertauschten Identitäten werden abgewiesen. Der signierte Anzeigenachweis bleibt lesbar. Das Mitglied ruft den neuen Stand ab. |
| 9–10 · Unterbrechung und neuer Prozess | Nach Übernahme der neuen Richtlinie bleibt die alte Datei gesperrt. Ein frischer Prozess setzt den empfangenen Auftrag ohne neue Einsendung fort. Nur Süd ist verfügbar. Der Zugriff auf Schlüssel des Nord-Projekts, die Anzeige von Schlüsseln und die Rückkehr zur alten Zentralrevision sind gesperrt. |
| 11–13 · Entzug und Recovery | Die Hauptverwaltung deaktiviert das Mitglied, vergleicht beide Kundenbestände mit dem expliziten Recovery-Zugang und stellt die Verwaltung aus einer verschlüsselten Testsicherung wieder her. Eine alte Offline-Kopie bleibt im Mitgliedsprofil lesbar. Ein neuer signierter Abruf wird abgewiesen. |

### Was kann ich vor dem Entsperren sehen?

Das Labor bereitet in einem neuen Prozess dieselbe lokale RFiDGear-Prüfliste
vor wie Studio. Dabei sind die Dateien des persönlichen Vaults und der
Schlüsselbibliothek exklusiv gesperrt. Beide gespeicherten Testprojekte
ergeben vier Aufgaben. Geprüft werden die Kartenkennung, die Einstellungen
der Anwendung, die Schlüsselanzahl und die Einstellungen einer Datei.
Die Aufgaben werden nur geplant. RFiDGear wird dabei nicht gestartet.

Für beide Projekte meldet die vollständige Projektprüfung zunächst fehlende
Schlüssel beziehungsweise eine noch gesperrte Bibliothekszuordnung.
Mit dem jeweils richtigen persönlichen Zugang bestehen beide Prüfungen.
Nach dem Wechsel von Nord nach Süd lässt sich der Umfang des Nord-Projekts
weiterhin anzeigen. Der Zugriff auf die Nord-Schlüssel bleibt gesperrt.

### Bereinigung und Nachweis

Die beiden letzten Schritte `member-clean` und `lead-clean` entfernen die eigenen
markierten Testordner. Der Gastlauf entfernt zusätzlich die kopierten
Prüfdateien. Bei einer unterbrochenen Bereinigung nur die zum Lauf gehörenden
Verzeichnisse `SieEncode-LibraryLab-<Lauf-ID>-*` in den jeweiligen temporären
Ordnern und den öffentlichen Gastdokumenten prüfen. Andere Teststände erhalten.

Erfolg erfordert alle 13 Phasen, beide Bereinigungen und die abschließende
Meldung mit dem richtigen Modus und der Anzahl der Windows-Profile. Für
den Nachweis Modus, Commit, SHA-256 der Prüfdatei und Ergebnis aufbewahren.
Keine Kennwörter, Kontokennungen, Zertifikate, Schlüssel oder Testverzeichnisse anhängen.

## Grenzen

Die Übergabe nutzt einen lokalen Dateiaustausch und den produktseitigen
`CentralKeyLibraryStore` mit signierten Anfragen. Der Transport im Test bildet
keine TLS-Sitzung nach. Der automatisierte Abgleich der öffentlichen Fingerabdrücke
ist kein unabhängiger menschlicher Identitätsabgleich. Private Testidentitäten
liegen nur benutzergebunden geschützt im temporären Profil. Das Programm
installiert keine Zertifikate. Getrennte Rechner, reale Plattformanbindung,
Windows-Installer, interaktive Oberfläche und Kartenbetrieb brauchen eigene Nachweise.
