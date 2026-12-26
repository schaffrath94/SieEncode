# SieEncode-Zentrale auf bestehendem SieTask AWS Fargate – 1.0

> **Prüfstand 26.12.2026** · [Softwaretests und offene Plattformnachweise](KONSOLIDIERUNG-SCHLUESSELBIBLIOTHEK-2026-12-26.md). Der Dienst erwartet am vorgesehenen Pfad genau einen schreibbaren NFS- oder NFS4-Mount ohne untergeordnete oder gestapelte Mounts. Er prüft die Mount- und Dateisystemoptionen nach dem [Linux-mountinfo-Format](https://docs.kernel.org/filesystems/proc.html#proc-pid-mountinfo-information-about-mounts). Der Prozess kann die tatsächliche Identität des EFS Access Points oder eine Sperre zwischen zwei Tasks damit nicht bestätigen.

Für den isolierten Testbetrieb unter Windows bindet das ausdrücklich gesetzte Profil `local` nur an 127.0.0.1. Ein leeres Profil ist ungültig. Aus Kompatibilitätsgründen bleibt das Weglassen der Variablen beim bisherigen allgemeinen Listener. Für die Plattform das explizite Dienst- oder Wartungsprofil verwenden. Das [Prüfskript](../../tools/Test-SyncServerContainerArchive.ps1) erstellt mit dem .NET-SDK ein lokales Archiv und vergleicht den Anwendungslayer mit den kompilierten Dateien. Die Abnahme des Dockerfiles und der laufenden Plattform bleiben erforderlich.

## Verbindliche Zielplattform (Nutzerentscheidung, 26.11.2026)

Die Zentrale muss auf der **vorhandenen SieTask-AWS-Fargate-Plattform** mitbetrieben werden. Kein eigener Windows-Server und keine externe Hosting-Plattform voraussetzen. SieEncode Studio bleibt das einzige fachliche Verwaltungsprogramm; SieTask kann Plattform, Authentifizierung und später Konnektor bereitstellen. Keine Kopplung der DESFire-Klarwerte an SieTask, keine Runtime-/RFiDGear-Migration. Der vorhandene nicht frei konfigurierbare Entra-Login-Sidecar ist eine zu respektierende Zugangsgrenze. Konkrete ECS/VPC/Ingress-/Speicherrechte sind noch nicht bestätigt; kein neuer Zugang am Sidecar vorbei ohne ausdrückliche Infrastrukturfreigabe. Kein AWS-Deployment.

## Getrennte Lebenszyklen auf derselben Plattform

Bevorzugt eigener headless Linux-Container im bestehenden SieTask-ECS/Fargate-Umfeld, sofern die Plattform einen zusätzlichen Container/Service zulässt. Ein eigener ECS-Service ist wegen getrenntem Update-/Wiederanlauf und eigener Schreibberechtigung sinnvoll, aber **keine vorausgesetzte Berechtigung und kein anderes Hosting**. Wenn ausschließlich der bestehende SieTask-Task oder die bestehende HTTPS-API erweiterbar ist, muss der Integrationspfad daran angepasst werden. Keine zweite fachlich editierbare Schlüsselbibliothek.

Der SyncServer erwartet echtes Ende-zu-Ende-mTLS bis Kestrel und einen separat gepinnten Serverzertifikat-DER-Hash. Er prüft das echte TLS-Clientzertifikat gegen die signierte Benutzer-/Geräteliste und bindet Download-/Audit-/Upload-Autorisierung daran. Eine ALB-/Entra-Sidecar-TLS-Terminierung verändert diese Vertrauensgrenze. Ein gewöhnlicher Reverse Proxy, Header wie X-Client-Cert oder eine Browser-Login-Weiterleitung sind **kein** Ersatz für diesen Nachweis. Keine Header-basierte Identität oder Lockerung der TLS-Prüfung in diesem Commit.

### Ingress-Entscheidung vor produktiver Integration

1. Bevorzugte Plattformintegration: vorhandene SieTask-HTTPS-Adresse und obligatorische Entra-Grenze beibehalten, sobald ein unterstützter Desktop/API-Authentifizierungsweg und die gesicherte Weitergabe persönlicher Geräteidentität geklärt sind. Gegebenenfalls eigener signierter Request-Envelope mit Challenge/Nonce, Tokenprüfung, Audience/Issuer, Benutzer-/Gerätebindung und Replay-Schutz. Fachliche Verwaltungs-/Vault-Signaturen bleiben zusätzlich verpflichtend. Dies ist ein zu prüfender Entwurf, kein implementiertes Authentifizierungsverfahren.
2. Wenn durch die SieTask-Infrastrukturbetreiber ausdrücklich zugelassen: transparenter TCP-Ingress (z.B. NLB TCP-Listener, TCP-IP-Target) bis zur bestehenden mTLS-Anwendung; keine TLS-Terminierung am Ingress. Nur wenn das mit der verpflichtenden Entra-Zugangsregel vereinbar ist. Keine alternative öffentliche Route als Umgehung des Sidecars.

Die bestehende SieTask-ALB-/Sidecar-Konfiguration, Domain, Entra-App-Registrierung, Token-/API-Fähigkeiten und Netzfreigaben müssen aus dem internen SieTask-Projekt geklärt werden. Dieses Repository enthält keine Infrastruktur-Zugangsdaten.

## Dauerhafter Speicher und Single Writer

Fargate-Container-Dateisystem und Task-Ephemeral-Storage sind **kein** Zentralzustand. Für die bestehende dateibasierte Implementierung ist ein verschlüsseltes EFS-Volume mit eigenem Access Point, IAM- und Transitverschlüsselung eine mögliche AWS-native Persistenz. Keine EFS-Verfügbarkeit unterstellen. Falls SieTask nur eine vorhandene relationale Datenbank oder Objektablage bereitstellt, ist ein separater transaktionaler Storage-Adapter zu planen; kein blindes Umhängen der Dateizugriffe auf einen S3-Pfad. Keine ungeprüfte parallele Datenbankmigration.

Vorgesehenes EFS-Layout: dedizierter Access Point an /var/lib/sieencode, darunter live/central-state.json, zugehörige .audit-Daten und Locks. UID/GID des nicht privilegierten Containerusers (derzeit .NET app UID 1654) bei Access Point und Berechtigungen abgleichen. Nur SyncServer-Task-Role erhält Zugriff. Keine TLS-Private-Keys auf dem gemeinsam genutzten Zustandsvolume. Verschlüsselung im Ruhezustand, EFS-IAM-Autorisierung, TLS beim Mount, Netzwerkregeln für NFS und Backup nach internen Vorgaben.

Solange das vorhandene Dateiprotokoll verwendet wird: **desiredCount=1, keine automatische horizontale Skalierung**, ECS Rolling Update minimumHealthyPercent=0, maximumPercent=100, keine Blue/Green- oder Canary-Doppelinstanz. Wartungsunterbrechung für Synchronisation akzeptabel; Studio arbeitet offline weiter. Die lokale FileShare/CAS-Lease ist kein belegtes rechnerübergreifendes Fencing. Vor Freigabe mit zwei Fargate-Tasks auf demselben Volume und tatsächlichem Prozessabbruch prüfen, dass Locks, Rename, Flush, Wiederanlauf und atomare CAS-Ersetzung wie erwartet funktionieren. Falls nicht nachweisbar, nicht produktiv betreiben; transaktionales Storage-/Lease-Design erforderlich. ECS-Scheduler allein ist keine Split-Brain-Sicherung.

## Implementierte Containergrundlage

Vom Repository-Root aus:
```sh
docker build -f src/RFiDGear.Builder.SyncServer/Dockerfile -t sieencode-sync:dev .
```

Multi-stage .NET 8, nur Core und SyncServer, kein Windows-Studio, keine Runtime, keine produktiven Dateien im Build-Kontext. global.json bleibt maßgeblich; Basisimage-Digests und Verfügbarkeit des exakten SDK-Patches im freigegebenen CI prüfen und pinnen. Nicht privilegierter Container. Standardprofil Fargate, Port 8443. Startprüfung verlangt Linux, festen Zustandspfad, ein genau dort vorgesehenes NFS/EFS-Mount am Volume-Root und bereits vorhandenen Zustand. Kein stiller Bootstrap, kein Restore bei regulärem Task-Start. Mountprüfung ist ein Schutz gegen versehentliche flüchtige Ablage, kein Nachweis von IAM, korrektem EFS Access Point oder Fencing. Normales bestehendes lokales Hosting bleibt für Tests erhalten.

Konfiguration (nur Platzhalter, keine Secrets committen):
- SIEENCODE_SYNC_LIBRARY_ID: bestätigte Bibliotheks-ID.
- SIEENCODE_SYNC_TLS_PFX **oder** SIEENCODE_SYNC_TLS_PFX_BASE64: TLS-Zertifikat mit privatem Schlüssel, entweder geschützt als Datei oder aus der freigegebenen Secret-Injektion; nicht gleichzeitig. Base64 begrenzt auf 65536 Zeichen, decodiertes Material nach Import überschrieben; Umgebungsvariable bleibt im Prozesskontext. ECS-Secrets-Injektion benötigt entsprechende Rechte und gesicherten Task-Zugriff, keine Ausgabe in Logs.
- SIEENCODE_SYNC_TLS_PASSWORD: separat aus Secret-Management.
- SIEENCODE_SYNC_HOSTING=fargate, SIEENCODE_SYNC_START_MODE=existing, SIEENCODE_SYNC_STATE_FILE=/var/lib/sieencode/live/central-state.json, SIEENCODE_SYNC_PORT=8443.
- Healthcheck erst nach erfolgreicher Startprüfung: TCP-Port bei direktem Ingress; kein anonymer Schlüssel-/Status-Endpunkt und keine mTLS-Ausnahme. TCP-Check nur Liveness/Erreichbarkeit, kein fachlicher Bereitschaftsnachweis.

Erstprovisionierung und kalte Wiederherstellung benötigen einen separaten expliziten Wartungsvorgang auf dem persistenten Volume, während der normale ECS-Dienst vollständig gestoppt ist. Bestehende Bootstrap-/Restore-Signaturgates bleiben bestehen. Konkreter Maintenance-Task, EFS-/AWS-Backup-Integration und Epochenwechsel noch offen. Keine automatische Erstellung eines neuen Zustands durch Fargate-Restart.

## Abnahme vor Produktivbetrieb

- Linux-Container-Build im genehmigten SieTask-CI, Quellcode-/Windows-Regressionen, non-root, Secret-Injektion, kein Zustand ohne tatsächliches Volume.
- Entscheidung über zulässigen Ingress/Entra-Anbindung und persönliche Geräteauthentifizierung; negative Auth-/Replay-/Proxy-Tests, keine Entra-Umgehung.
- EFS Access Point, IAM, ACL, Verschlüsselung, zwei konkurrierende Tasks, Task-Replacement, Prozessabbruch, Wiederanlauf und externe Backup-Referenzen.
- Bestätigung von Bibliothek/Serverzustand, Backup/Restore, tatsächlich stillgelegter alter Task, Client-Vertrauenswechsel und Live-HTTPS-Mehrplatztest.
- Kein Rollout auf bestehendes SieTask, keine AWS-Ressourcen erstellt, keine Hardwareaktion. Docker/SDK hier nicht ausgeführt. Nur Containergrundlage und Zielvertrag.

AWS-Referenzen: [EFS im ECS-Task](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/specify-efs-config.html), [ECS Service Deployment](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/deployment-type-ecs.html), [NLB Listener](https://docs.aws.amazon.com/elasticloadbalancing/latest/network/load-balancer-listeners.html), [ALB mTLS](https://docs.aws.amazon.com/elasticloadbalancing/latest/application/mutual-authentication.html), [EFS Locking-Grenzen](https://docs.aws.amazon.com/efs/latest/ug/limits.html).

## Getrennter einmaliger Fargate-Wartungsprozess (Quellcode)

Der normale Container startet unverändert nur mit `SIEENCODE_SYNC_HOSTING=fargate` und `SIEENCODE_SYNC_START_MODE=existing`. Der separate einmalige Wartungstask verwendet dasselbe Image, denselben bestätigten EFS Access Point und denselben Bibliotheks-/Zustandspfad, aber `SIEENCODE_SYNC_HOSTING=fargate-maintenance` und explizit `SIEENCODE_SYNC_START_MODE=bootstrap` oder `restore`. Beide Profile prüfen den Mount; Wartung benötigt keinen laufenden HTTPS-Listener, keine Load-Balancer-Zuordnung und startet Kestrel nicht. Nach Erfolg endet der Prozess. TLS-Konfiguration bleibt wie beim Dienst verpflichtend, insbesondere für die exakte TLS-Pin-Bindung der Restore-Freigabe.

`CentralKeyLibraryVolumeSession` hält die kooperative Volume-Lease am Wurzelverzeichnis, nicht im austauschbaren live-Verzeichnis. Zusätzlich wird beim ersten Provisionierungsversuch nach erfolgreicher öffentlicher Registrierungsprüfung ein dauerhafter Bibliotheksmarker `CENTRAL-VOLUME.json` vor dem Erstellen von live geschrieben. Regulärer Dienst verlangt diesen Marker. Bootstrap benötigt außerdem `SIEENCODE_SYNC_CONFIRM_FIRST_INSTALLATION=INITIAL_INSTALLATION` und verweigert bereits reservierte Volumes, auch wenn live später fehlt. Der Marker ist ein lokaler Fehlbedienungsschutz, kein unabhängiger Vertrauensanker und kein Ersatz für externe Provisionierungsnachweise. Geht das gesamte Volume verloren, bleibt ein frisches Volume technisch nicht von einer echten Erstinstallation unterscheidbar. Nicht erneut bootstrappen.

Restore benötigt die bestehende kurzlebige signierte Freigabe mit exaktem Ziel `/var/lib/sieencode/live/central-state.json`, bestätigtem TLS-Pin und Verwaltungspin sowie isoliertem aktuellem Cold-Recovery-Bestand. Der Zielordner muss vollständig fehlen; keine automatischen Verschiebungen oder Löschungen. Vorhandene beschädigte Daten separat sichern, niemals durch den Dienst überschreiben lassen. Eine unterbrochene Provisionierung kann Marker oder unvollständiges live hinterlassen; kein automatischer Retry als Erstinstallation. Noch kein Verfahren für verloren gegangene zentrale Historie bzw. neue Epoche.

Vor Wartung ECS-Service nach internen Verfahren vollständig stoppen, alle alten Tasks und sonstigen Writer extern stilllegen, danach genau einen Wartungstask starten. Erst erfolgreicher Exit und unabhängige Prüfung erlauben Wiederaufnahme des normalen ECS-Service. Keine automatisierte ECS-Steuerung, keine Taskdefinition mit geratenen IDs, keine AWS-Änderung. Die Volume-Lease und die bestehende Dateisperre sind kooperativ; zwei Fargate-Tasks/EFS, Prozessabbruch, Mount-/IAM-/ACL-Prüfung und Windows-/Linux-Build weiterhin zwingend offen. Bei einer gesamten Volume-Wiederherstellung muss auch die Markerdatei gesichert werden. Synthetische Regressionen ergänzt: fehlender Marker, konkurrierende Lease, falscher Bootstrap, Wiederanlauf nach live-Verlust, falsche/abgelaufene Restore-Freigabe, exakte Wiederherstellung und falsche Bibliothek. Nicht ausgeführt.

## Einmaliger Cold-Backup-Auftrag (Quellcode)

Derselbe Wartungstask akzeptiert zusätzlich `SIEENCODE_SYNC_START_MODE=backup` ausschließlich bei `SIEENCODE_SYNC_HOSTING=fargate-maintenance`. Er benötigt die unabhängig bereitgestellte exakte Head-Datei (`SIEENCODE_SYNC_BACKUP_CONFIRMED_HEAD_FILE`) und den bestätigten Verwaltungspin (`SIEENCODE_SYNC_BACKUP_ADMIN_FINGERPRINT`). Keine TLS-PFX oder TLS-Kennwörter erforderlich, kein Listener, kein Bootstrap. Der vorhandene reguläre Dienst und alle sonstigen Schreiber müssen extern vollständig gestoppt sein. Volume- und State-Lease bleiben während der Sicherung gehalten. Vorbereiteter geschützter Ordner /var/lib/sieencode/backups erforderlich. Vorhandener Marker, Head und Verwaltung werden geprüft; der bestehende Cold-Backup-Kern sichert Zustand und Audit, prüft Manifest und zurückgelesene Dateien. Eine separate gleichnamige .reference.json neben dem neu erzeugten Sicherungsverzeichnis wird create-only gespeichert. Danach endet der Prozess.

**Dies ist nur eine Staging-Sicherung auf demselben Volume**, nicht die unabhängige Katastrophensicherung. SieTask-Infrastrukturseite muss das vollständige Archiv in einen separat geschützten und vom Live-Volume unabhängigen Speicher exportieren, Referenz separat und vertrauenswürdig verwahren, Aufbewahrung/Retention und Wiederherstellung testen. Der Volume-Marker ist zusätzlich im Infrastrukturbackup zu sichern; der bestehende Cold-Backup-Kern enthält ihn nicht. Keine automatische Löschung, keine S3-/AWS-Backup-API, keine behauptete Live- oder Snapshot-Konsistenz. Ein fehlgeschlagener Auftrag kann ein unbestätigtes Staging-Verzeichnis hinterlassen. Der Wartungsprozess protokolliert keine Inhalte oder Referenzwerte. Automatisierung erst nach Klärung der genehmigten SieTask-Job-/Speichermechanismen; keine AWS-Ressourcen erstellt.

Tests ergänzt für fehlenden Sicherungsordner, falschen Head/Pin, exakte Referenz und unveränderte Live-Daten; nicht ausgeführt. Der verbindliche Übergabeauftrag für KI-Kollegen ist [KI-UEBERGABE-SIETASK-SIEENCODE-1.0.md](KI-UEBERGABE-SIETASK-SIEENCODE-1.0.md).
