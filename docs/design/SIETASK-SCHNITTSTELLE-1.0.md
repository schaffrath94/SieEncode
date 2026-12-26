# SieTask und SieEncode · Schnittstelle für den ersten Integrationstest

Stand 26.12.2026 · [geprüfte Ausgangsversion](https://github.com/schaffrath94/SieEncode/tree/e88019ab9350cdcdd26861a6a009163236f8086f) · **Abstimmung, keine Bereitstellungsfreigabe**

Der [lokale HTTPS-Test](ABNAHME-LOKAL-2026-12-26.md) ist ohne SieTask mit
`./Test-CI.ps1 -LocalSyncOnly` ausführbar. Er prüft Berechtigung, Abgleich,
Konkurrenz, Dienstneustart und Wiederherstellung auf einem Rechner.
Die unten genannten Fragen zur Plattform bleiben offen.

## Was wir vom SieTask-Team brauchen

Bitte zuerst **nur lesend** prüfen, wie der vorhandene Windows-Client den vorgeschriebenen Entra-Zugang nutzen und sich mit seinem persönlichen Gerätezertifikat beim SyncServer ausweisen kann. Wo genau endet die TLS-Verbindung? Das ist die erste gemeinsame Entscheidung, vor Arbeiten am Deployment.

SieEncode Studio bleibt die einzige Oberfläche. Wir liefern Client, Dienst, API, Berechtigungsprüfung, Konfliktbehandlung und das [Dockerfile](../../src/RFiDGear.Builder.SyncServer/Dockerfile). SieTask muss weder Schlüsselverwaltung noch API nachbauen. Bitte die folgenden Punkte im **internen SieTask-Projekt** beantworten. Keine internen Adressen, Konten, Zertifikate, Schlüssel, Tokens, Logs oder Kundendaten in dieses öffentliche Repository übernehmen.

| Bitte zurückmelden | Was wir damit entscheiden |
| --- | --- |
| Zugangsweg vom Windows-Client bis Kestrel, jede TLS-Terminierung, Entra-Anmeldeverfahren für API-Clients, erforderliche Identitätsmerkmale und wer sie prüft | Kann die bestehende Verbindung funktionieren? Falls ein Token nötig ist, welcher Aussteller, Mandant, Empfänger und welche Benutzer-/Gerätebindung sind vorgeschrieben? |
| Möglicher separater Dienst oder zusätzlicher Container, zulässige Registry, Buildweg, Netz- und Gesundheitsprüfung, Größen- und Zeitgrenzen | Kann der Dienst ohne zusätzliche öffentliche Route und ohne ungeschützten Prüfendpunkt betrieben werden? |
| Erlaubter dauerhafter Speicher, Rechte des Prozesses, Verfahren zum vollständigen Stoppen früherer Schreiber | Sind Sperren, atomarer Austausch und Wiederanlauf nach Abbruch auf zwei Test-Tasks nachweisbar? |
| Bereitstellung und Wechsel des Serverzertifikats, Secret-Quelle, Protokollfilter, getrennte Sicherung und Wiederanlauf | Wie werden Pin-Wechsel, Wartung und Wiederherstellung abgestimmt und geprüft? |

Bitte je Punkt **möglich / blockiert / ungeklärt**, die belegende interne Konfiguration samt geprüftem Git-Stand, zuständige Rolle und fehlende Freigaben angeben. Falls nur eine Browseranmeldung oder eine TLS-Terminierung vor Kestrel möglich ist, bitte zunächst den Ablauf skizzieren. Dann gemeinsam den Authentifizierungsvertrag festlegen. Kein produktiver Versuch.

## Was heute implementiert ist

- Eine Dienstinstanz bedient genau eine konfigurierte Bibliothek. Der Client erwartet eine HTTPS-Adresse mit Ursprungspfad `/`, ohne Pfadpräfix, Benutzerinformationen, Query oder Fragment. Port im Container standardmäßig **8443**. Kein Browser-Redirect, Cookie-Login, Bearer-Token oder Entra-Client im vorhandenen Transport. Kein anonymer HTTP-Prüfendpunkt.
- TLS 1.2/1.3, persönlich freigegebenes Clientzertifikat bis Kestrel und unabhängig bestätigter SHA-256-Fingerabdruck der vollständigen DER-Bytes des Serverzertifikats. Der Client prüft das zeitlich gültige, exakt gepinnte Zertifikat. Ein Wechsel des Zertifikats erfordert eine abgestimmte neue Bestätigung. Beim Dienst werden Mitgliedschaft und Gerät erneut pro Anfrage geprüft. Die fachlichen Signaturen bleiben zusätzlich erforderlich.
- Beim [ALB-mTLS-Modus „Passthrough“](https://docs.aws.amazon.com/elasticloadbalancing/latest/application/mutual-authentication.html) erhält das Backend die Zertifikatskette über HTTP-Header. Der aktuelle Dienst prüft das Zertifikat **der eigenen TLS-Verbindung**. Dieser Modus allein erfüllt den Vertrag daher nicht. Kein Vertrauen in weitergereichte Header und kein Umgehen des Entra-Zugangs.
- Basis `/v1/libraries/{libraryId}/` mit GUID im Format `D`. JSON in UTF-8, Feldnamen wie im .NET-Vertrag, Groß-/Kleinschreibung beachten, keine fremden oder doppelten Felder. Signierte innere Bytefolgen unverändert lassen. Keine Antwort zwischenspeichern, keine automatischen Wiederholungen durch Proxys. Maximal zwei Minuten pro Clientanfrage, einzelne Abläufe können kürzere Fristen setzen.

| Methode und Pfadteil | Anfrage | Erfolgsantwort | Max. Anfrage / vom Client akzeptierte Antwort |
| --- | --- | --- | --- |
| GET `head` | ohne Inhalt | `CentralKeyLibraryHead` | – / 16 KiB |
| POST `download` | `SignedKeyLibraryDownload` | `SignedKeyLibrarySync` | 64 KiB / 32 MiB |
| POST `snapshot` | `SignedKeyLibraryDownload` | `CentralKeyLibrarySnapshot` | 64 KiB / 32 MiB |
| POST `upload` | `SignedKeyLibrarySync` | `CentralKeyLibraryHead` | 32 MiB / 16 KiB |
| POST `policy-transition` | `SignedKeyLibraryPolicyTransition` | `CentralKeyLibraryHead` | 32 MiB / 16 KiB |
| POST `audit` | `SignedKeyLibraryAudit` | `KeyLibraryAuditReceipt` | 16 KiB / 16 KiB |
| POST `audit-review` | `SignedKeyLibraryAuditQuery` | `KeyLibraryAuditPage` | 16 KiB / 4 MiB |

POST und erfolgreiche Antworten verwenden `application/json`. Die Grenzen gelten für die gesamte serialisierte Nachricht. Ein Abruf kann eine Einmalanforderung dauerhaft verbuchen. Schreibvorgänge prüfen den erwarteten Vorgängerstand. Bei unklarer Antwort den Stand durch den Client klären lassen. TLS kann bereits vor HTTP scheitern. HTTP 400, 401, 403, 404 und 409 unverändert an Studio zurückgeben, insbesondere Revisionskonflikte (409). Keine Umleitung auf HTML-Loginseiten. Keine Protokollierung von Nutzdaten, Zertifikaten, Autorisierungsdaten oder vertraulichen Metadaten. Die Zentrale verarbeitet verschlüsselte Schlüsselbestände sowie sensible Verwaltungs- und Auditmetadaten.

Verbindlicher Code in [Host und Routen](../../src/RFiDGear.Builder.SyncServer/Program.cs), [Windows-Transport](../../src/RFiDGear.Builder.Core/KeyLibraryHttpsTransport.cs) und [JSON-Vertrag](../../src/RFiDGear.Builder.Core/KeyLibrarySyncWire.cs).

## Grenzen und gemeinsamer nächster Test

Das Profil `fargate` startet nur mit `existing` und vorhandenem Zustand. Das aktuelle Dateiverfahren verlangt einen dedizierten schreibbaren NFS-/NFS4-Mount an `/var/lib/sieencode`, genau einen aktiven Schreiber und einen kontrollierten Wechsel ohne Überlappung. EFS ist ein Vorschlag. Die Plattform muss die Eignung belegen. Einmalige Wartung mit `fargate-maintenance` für `bootstrap`, `backup` oder `restore` hat keinen Listener. Eine Sicherung auf demselben Volume reicht nicht aus. Archiv und Volume-Marker unabhängig sichern, die Referenz gesondert schützen. Keinen verlorenen Zustand automatisch neu initialisieren.

Nach gemeinsamer Entscheidung und gesonderter Freigabe mit Testdaten den echten Entra-/Geräteweg, falsche Identität und falschen Pin, zwei konkurrierende Änderungen, Sperrwirkung, Prozessabbruch, Wiederanlauf und Wiederherstellung auf der Zielplattform belegen. Der [lokale HTTPS-Nachweis](KONSOLIDIERUNG-SCHLUESSELBIBLIOTHEK-2026-12-26.md) umfasst keine SieTask- oder AWS-Abnahme. Details in [Auftrag B](KI-UEBERGABE-SIETASK-SIEENCODE-1.0.md) und [Betriebsentwurf](SIETASK-FARGATE-HOSTING-1.0.md).
