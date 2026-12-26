# Technische Konsolidierung der Schlüsselbibliothek vom 26.12.2026

> Die nachfolgende Bestandsaufnahme beschreibt den Ausgangsstand. Für die spätere Bedienüberarbeitung, die zusätzlich geprüften Lizenzklassen und die offenen Rechtefragen gelten der [aktualisierte Teststand](AUTONOMOUS-PROGRESS.md) und die [Herkunftsprüfung](RFIDGEAR-RECHTE-2026-12-26.md).

## Ergebnis

Die Softwareprüfungen für den Entwicklungsstand auf `codex/offline-vault-groups` sind bestanden. Der Stand kann als Grundlage für die weitere 1.0-Entwicklung verwendet werden. Die Betriebsfreigabe bleibt offen. Es gab keinen Release, keinen Merge nach main, keine Änderung der separaten Runtime und keine Karten- oder Readeraktion.

| Bezug | Commit |
| --- | --- |
| Vorher geprüfter Stand vom 26.11.2026 | [b705d99](https://github.com/schaffrath94/SieEncode/commit/b705d99b50be4f1e4421b0c17bcc4b5d05ffd106) |
| Übernommener Stand mit zwölf weiteren Commits | [2bb4a03a34a23631a041442cb376ca0038c58a79](https://github.com/schaffrath94/SieEncode/commit/2bb4a03a34a23631a041442cb376ca0038c58a79) |
| Geprüfter Quell- und Teststand | [f36c545522ecfff9f21af3467e6c1548a5d1a64a](https://github.com/schaffrath94/SieEncode/commit/f36c545522ecfff9f21af3467e6c1548a5d1a64a) |
| Zusätzliches Archiv-Prüfskript | [c90c7ef0c890c213854da678bfe1196ae7579492](https://github.com/schaffrath94/SieEncode/commit/c90c7ef0c890c213854da678bfe1196ae7579492) |

Der [Vergleich zum vorigen Prüfstand](https://github.com/schaffrath94/SieEncode/compare/b705d99b50be4f1e4421b0c17bcc4b5d05ffd106...f36c545522ecfff9f21af3467e6c1548a5d1a64a) umfasst den Konfliktdialog, die gemeinsame Vergleichsbasis, Sicherungspaare, den isolierten Rekonstruktionsbestand, den Serverstart sowie die Korrekturen dieses Durchlaufs. Das Prüfskript und die anschließende Dokumentation verändern keine Dateien unter `src` oder `tests`.

## Befunde und Korrekturen

- **Build** · Zu Beginn scheiterte das Testprojekt an sieben Compilerfehlern. Die Tests verwenden den vorgesehenen Öffnungspfad und erhalten internen Zugriff auf die zu prüfenden Referenzoperationen. Eine kollidierende lokale Variable ist umbenannt. Die Laufzeit-API wurde dafür nicht öffentlich erweitert.
- **TLS und Kundentrennung** · Die erste reale Verbindung brach beim Handshake unter Windows ab. Das PFX wird unter Windows in einem temporären Benutzerschlüsselcontainer geladen, unter Linux weiter flüchtig. Hintergrund siehe [Microsoft zu Schannel und flüchtigen Schlüsseln](https://learn.microsoft.com/en-us/dotnet/core/extensions/sslstream-troubleshooting#handshake-failed-with-ephemeral-keys). Bei kundenseparierten Uploads muss der authentifizierte Arbeitsplatz über vollständigen Zugriff verfügen. Eine gültige Signatur allein reicht einem Teilzugang nicht. Das explizite Profil `local` bindet nur an die IPv4-Loopback-Adresse.
- **Gleichzeitige Zugriffe** · Vier parallele gültige Abrufe schlugen im Ausgangstest mit einem HTTP-Fehler fehl. Auch Downloads schreiben den Wiederholungsschutz. Der Dienst führt die lokalen Dateizugriffe innerhalb seiner bestehenden Prozesssperre nacheinander aus. Einlesen der Netzwerkanfragen und Übertragen der Antworten liegen außerhalb der Sperre. Zwei konkurrierende Schreibaufträge für dieselbe Basis erzeugten genau eine neue zentrale Revision. Diese lokale Koordination ersetzt keine Sperre zwischen Hosts.
- **Bestätigungen und Wiederanlauf** · Beim Merge und beim Wechsel der Berechtigungen konnte ein veralteter Rücklesewert nach bereits bestätigter Übertragung zu einer erneuten Einsendung führen. Auch beim normalen Upload war das nach einem Fehler beim Speichern der Referenz möglich. Die Tests reproduzierten alle drei Fälle. Der Client hält den bestätigten Stand vor dem nächsten Netzaufruf oder der Referenzablage fest. Der tatsächlich abgeglichene Stand wird erst nach lokaler Übernahme fortgeschrieben. Ein Richtlinienwechsel vermerkt die Bestätigung im geschützten Auftrag, bis auch der Vault zur neuen Richtlinie gehört.
- **Freigabebindung** · Abweichende Serveradresse, Zertifikatsfingerabdruck und Geräteidentität verhindern die Fortsetzung. Studio verwendet die beim Vergleich geprüfte Verbindung. Verzeichnisse oder Umleitungen anstelle von lokalen Statusdateien werden abgewiesen. Vor dem Wechsel von einem früheren Entwicklungsstand ausstehende Aufträge abschließen. Ein alter HTTPS-Auftrag ohne belegte Bindung darf nicht stillschweigend neu zugeordnet werden. Bei Unklarheit Journal und beide Bestände aufbewahren.
- **Konfliktentscheidung** · Ein zufällig zuerst eingelesener Name konnte einen lösbaren Kundenkonflikt vorzeitig sperren. Jetzt prüft der Planer die getroffene Auswahl. Tatsächliche Namensdubletten, der Wechsel zu einem weniger restriktiven Schlüsselstatus und abweichende Werte derselben Version bleiben gesperrt. Der Dialog übernimmt keine Vorauswahl und lässt nur vollständige zulässige Entscheidungen weiter.
- **Audit, Sicherung und Wiederanlauf** · Der Test mit einem ungültigen Audit-Eintrag zeigte eine unvollständige Ansicht. Ansicht und Kaltbackup lesen nun dieselbe geprüfte Menge. Wiederholte Meldungen prüfen auch den gespeicherten Empfangsbeleg. Der Marker des isolierten Recovery-Bestands muss mit Referenz, Status und Beleganzahl übereinstimmen, bevor ein frisches Volume reserviert oder ein Bestand aktiviert wird.
- **Container** · Normales Dienstprofil und einmalige Wartung bleiben getrennt. Unvollständige, schreibgeschützte, gestapelte oder durch weitere Mounts verdeckte Speicherzuordnungen werden abgewiesen. Der geerbte HTTP-Port ist im Dockerfile deaktiviert. Der überprüfte SDK-Container weist nur 8443/tcp aus.

## Tatsächlich ausgeführte Prüfungen

Windows, PowerShell 7.6.9 und .NET SDK 8.0.428. `global.json` fordert 8.0.423 mit `latestPatch`. Alle Testidentitäten, Bibliotheken, Projekte und Zertifikate waren synthetisch. Ein erster isolierter Ordnerwechsel unter einem synchronisierten Arbeitsverzeichnis scheiterte. Die betroffene Gruppe und die vollständige Abnahme bestanden im lokalen Windows-Temp-Verzeichnis. Aus diesem Ergebnis folgt keine allgemeine Freigabe für synchronisierte Netz- oder Cloudordner.

| Prüfung | Ergebnis |
| --- | --- |
| `./Test-CI.ps1` | 85 von 85 Testgruppen erfolgreich. Vier Release-Builds für Testprogramm, CLI, Studio und Synchronisationsserver mit jeweils 0 Fehlern und 0 Warnungen. |
| WPF über `--ui-smoke-test` nach Buildabschluss | Exitcode 0, Status OK, 71 Prüfpositionen, 5 von 5 synthetischen Modellszenarien. Der zusätzliche Dialogtest prüft die ausdrückliche Auswahl, die Bindung an die richtige Quelle und gesperrte Konflikte. Hardwarebeleg im Ergebnis ist false. |
| `sync-https` mit echtem Kestrel-Prozess auf 127.0.0.1 | Exitcode 0. Getrennte lokale Datenordner und Zertifikate im selben Windows-Benutzerkontext. PFX als Base64 und Datei, falscher Pin, anonymer Client, reines Recovery-Zertifikat, Teilzugriff, Gerätebindung, parallele Abrufe, Wiedereinspielschutz, konkurrierende Schreibvorgänge, Audit und Rechteentzug über eine bestehende Verbindung. |
| Neustart des HTTPS-Dienstes | Der erste Prozess wurde beendet. Die isolierte Sicherung wurde über eine an Ziel und Pin gebundene Freigabe wiederhergestellt. Nach erneutem Prozessstart im Modus `existing` stimmten Zentralstand, Empfangsbeleg, Wiederholungsschutz und lokaler Bestand. |
| Journale und Konflikte | Verlorene Antwort, veralteter Rücklesewert, Unterbrechung zwischen Vault, Referenz, Cursor und Abschluss, zwei Referenzplätze, exakte historische Vergleichsbasis und aktueller Schreibstand. Die Sperre des Arbeitsverzeichnisses wurde ebenfalls geprüft. |
| Backup und Rekonstruktion | Passendes und unpassendes Sicherungspaar, abweichende Referenzen, unvollständige Historie, konkurrierende Quellen, unveränderte Originale sowie separates signiertes Rekonstruktionspaket geprüft. Eine zurückgesetzte Zentrale bewirkt keinen automatischen Cursor-Reset. |
| Startprofile | Synthetische Linux-Mounttabellen, fehlende Zustände, Erstinstallation, dauerhafte Markierung, exklusive lokale Sperre, abgewiesene erneute Erstinstallation, Restore und Kaltbackup. |
| [Linux-Imagearchiv](../../tools/Test-SyncServerContainerArchive.ps1) | SDK-Build für linux/amd64, Benutzer 1654, Port 8443/tcp. Konfiguration, alle sieben Layer inklusive unkomprimierter Digests und sechs Anwendungsdateien gegen die lokale Ausgabe geprüft. Nur die vorgesehenen SieEncode-Umgebungsvariablen im Image. |
| [RFiDGear im Original](RFIDGEAR-ORIGINAL-2026-12-26.md) | 2.113 ausgewählte Originaltests auf f70eaa9 bestanden. Der Statusparser bestand je 16 synthetische Szenarien unter Windows PowerShell 5.1 und PowerShell 7. Diese Ergebnisse sind separat von den 85 Studio-Gruppen gezählt. |

### Aufrufe für die Wiederholung

Im Studio-Checkout mit lokalen temporären Testpfaden. Das WPF-Testprogramm beendet sich selbst. Der optionale HTTPS-Test setzt die gebaute Release-DLL des Servers voraus.

```powershell
$testRoot = [IO.Directory]::CreateTempSubdirectory('SieEncode-check-').FullName
$env:TEMP = $env:TMP = $testRoot
./Test-CI.ps1
$env:APPDATA = $env:LOCALAPPDATA = $testRoot
$studio = 'src/RFiDGear.Builder.App/bin/Release/net8.0-windows/SieEncode.exe'
$process = Start-Process -FilePath $studio -ArgumentList '--ui-smoke-test' -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode) { throw 'WPF-Smoke fehlgeschlagen' }
Get-Content "$testRoot/SieEncode/ui-smoke/ui-smoke-result.json" -Raw | ConvertFrom-Json
dotnet run --project tests/RFiDGear.Builder.Tests/RFiDGear.Builder.Tests.csproj -c Release --no-build --no-restore -- sync-https
if ($LASTEXITCODE) { throw 'HTTPS-Test fehlgeschlagen' }
./tools/Test-SyncServerContainerArchive.ps1
./tools/Test-BridgeReadinessStatusParser.ps1
powershell.exe -NoProfile -File ./tools/Test-BridgeReadinessStatusParser.ps1
```

### Identität der lokalen Prüfausgaben

Die Hashes kennzeichnen diesen Durchlauf. Zeitstempel im Image und lokale Buildpfade können Folge-Builds verändern. Die Ausgaben sind kein Installationspaket und wurden nicht als Binärdateien auf GitHub abgelegt.

| Ausgabe | SHA-256 |
| --- | --- |
| Windows Core-DLL des Servers | `68A87BB47C1A81159F7D1A0BDDA804F16649FA37D2E51196D301635103EDE6F8` |
| SieEncode.dll | `97A7A5005D0C2A759813D3402829DD37EAF2EBF0E008ADCA4793FA8495BC88D8` |
| RFiDGear.Builder.SyncServer.dll | `F7E02B030E77F4E814966B1E0D42F7967D67A5569C51439B21DD42B3C65162BE` |
| RFiDGear.Builder.Cli.dll | `EF565C7B31B6D904246AAD6ECA8A9652D2A971F795C50CB5BCD1EA87041B887F` |
| RFiDGear.Builder.Tests.dll | `E38428A42E94822FE0C259EB4A8645BEF8F586080B3D56279E23D0D7D9D7DDF8` |
| Microsoft ASP.NET Basisimage laut Imagekonfiguration | `f34fd5466d42d8f21b41f9f752622838c1de794c95de167eb371ba22d3fadb5a` |
| Linux-Imagekonfiguration | `7bd3b722950316b02a76d5ec9167c524faa124b8ad14af407eaed1344a8e4b51` |
| Lokales SDK-Archiv sieencode-sync.tar | `B481BF942773524C682073337A5F493A3823B31961114FE0F861707DDCA24208` |

## Offene Nachweise und Empfehlungen

1. **Plattform** · Der Rechner hat keinen Docker-Daemon und keine installierte Linux-Umgebung. Der SDK-Archivtest bildet die Einstellungen des Dockerfiles nach. Die genehmigte Plattform muss das Dockerfile selbst bauen, die Basisimages festlegen und den Betrieb unter Linux einschließlich Secret-Injektion, fehlendem Volume, Wartung, Neustart und Zugriffsrechten prüfen. Zwei Tasks müssen die Sperrwirkung auf dem echten Speicher und das Abschalten alter Writer nachweisen. Der [Plattformauftrag](KI-UEBERGABE-SIETASK-SIEENCODE-1.0.md) umfasst auch die Ende-zu-Ende-Bindung von Ingress, Geräteidentität und TLS. Es gab keinen AWS-Zugriff und kein Deployment.
2. **Offline-Grenzen** · Der Entzug sperrt künftige Zugriffe auf die Zentrale. Frühere Kopien und bereits eingesehene Werte können weiter vorhanden sein. Die Aktualität der unabhängigen Sicherungsreferenz, die sichere getrennte Aufbewahrung und ein Verfahren bei verlorener Zentralhistorie bleiben organisatorisch und praktisch nachzuweisen. Das Rekonstruktionspaket allein legitimiert keine neue zentrale Historie.
3. **Bedienung** · Die getrennten Clientverzeichnisse auf einem Windows-Konto ersetzen die Abnahme mit getrennten Benutzerkonten oder Rechnern nicht. Vor einem Pilotbetrieb Entzug, unterbrochenen Abgleich, Gerätewechsel und Wiederanlauf mit einer vorbereiteten Testbibliothek auf zwei Arbeitsplätzen wiederholen. Keine produktiven Daten in Testbelege aufnehmen.
4. **Runtime und Release** · Für die hier geprüften Bibliothekskorrekturen ist kein Update der separaten Runtime erforderlich. Eine spätere Umstellung auf das Original benötigt eine eigene Funktions- und Hardwareabnahme. Die Legacy-Suite mit externen Daten, Installer-/Upgrade-Prüfung, Kartenläufe und Hardwareabnahme waren außerhalb dieses Auftrags. Kein offener Fehler im ausgeführten abschließenden Softwaretestumfang.
