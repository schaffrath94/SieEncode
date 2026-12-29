# SieEncode mit separat installiertem RFiDGear

Entwicklungsstand vom 29.12.2026 auf `codex/offline-vault-groups`.
**Keine Freigabe zur Weitergabe.** Dieser Stand ersetzt keine Installation.
Er ist für Softwareprüfungen mit synthetischen Testdaten vorgesehen.

## Was Studio bereits kann

| Tätigkeit | Stand |
| --- | --- |
| Projekte, Profile und Schlüsselbibliothek bearbeiten | Lokal verfügbar. Für die Zentrale gibt es einen getrennten HTTPS-Test ohne SieTask. |
| Kartendaten prüfen | „Daten lokal prüfen (Enter)“ prüft das Projekt erneut und berechnet die Daten im Speicher. Geänderte Eingaben, Nummern oder Listen verwerfen das Ergebnis. Die letzte Readerabfrage bleibt davon getrennt. |
| Projektumfang ansehen | „Projektvorgaben“ → „Prüfumfang anzeigen“ zeigt AIDs und Dateien der gespeicherten Projekt- und Profilversion. Die Zugriffsrechte sind Sollwerte. |
| Installation prüfen | Nur das separat installierte Original im Standardordner. Die [x64-Fassung 2.3.0](RFIDGEAR-230-2026-12-28.md) umfasst 149 Programmdateien und keine mitgelieferten Erweiterungen. Eine abweichende Installation wird abgewiesen. |
| Reader einrichten | Nach Bestätigung das geprüfte Original ohne Projekt öffnen. Zum Abschluss RFiDGear selbst schließen. |
| Transponder erkennen | Nach eigener Bestätigung einmal `scanReader`. Studio lädt kein Projekt und liefert keinen Schlüssel. Die UID bleibt aus Berichten, Einstellungen und Protokollen heraus. Die externe Steuerung für diesen Start endet mit dem Schließen des Originals. |
| [Zwei Abfragen vergleichen](../KODIERSTATION-UND-ANALYSE.md#zwei-abfragen-vergleichen) | Die Transponderanalyse vergleicht die UID und den Typ zweier einzelner Readerantworten. Eine gleiche Kennung belegt weder Echtheit noch Inhalt. |
| Inventur, Abgleich mit dem Projekt und Schreiben | Im installierten Host gesperrt. Kein Ausweichen auf eine ältere oder frei gewählte EXE. Keine Formatierung, kein Mastering, keine Serienkodierung und keine Karten-Recovery. Die Vault-Recovery bleibt davon unabhängig. |

Die [Stationsanleitung](../KODIERSTATION-UND-ANALYSE.md) beschreibt die
Bedienung. Die Dateiprüfung belegt weder die Herkunft jedes zur Laufzeit
geladenen Moduls noch eine funktionierende Hardwareverbindung. Ein
Readerbefund belegt keine leere oder beschreibbare Karte.

## Was die Transponderanalyse anzeigen darf

Die [Originalantwort der Bridge](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear.Bridge.Contracts/StatusDtos.cs)
liefert pro Kennung UID, Typcode, Anzeigename und Primärmerkmal. Studio nutzt
den numerischen [Typcode](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/Constants.cs).
Studio wertet weder die Anzeigetexte noch den Readernamen aus. Ein generischer DESFire-Code
belegt keine Generation. Ein unbekannter Wert bleibt unbekannt. `NOTAG`
mit Kennung ist widersprüchlich. Ein [Chipbaum](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ExtensionHost/ReaderSnapshotBuilder.cs)
kann mehrere Kennungen besitzen. Die Zahl der Kennungen belegt keine
bestimmte Anzahl physischer Karten.

- Erst nach einer eigenen Abfrage, vollständiger Antwortprüfung sowie
  erneuter Prozess- und Installationsprüfung erhält die Transponderanalyse
  die einzelne Kennung. Der allgemeine Befund enthält nur Status, Typcode,
  Anzahl der Kennungen und die Länge der einzelnen UID. Die Kodierstation
  verwendet ausschließlich den allgemeinen Befund.
- Die Anzeige dauert bis zu 15 Sekunden. Ansichtswechsel und Fokusverlust
  des Fensters blenden sie aus. Studio überschreibt den eigenen UID-Puffer
  nach zwei Minuten, bei neuer Abfrage, Seitenwechsel, Verwerfen oder Schließen.
  Das ist keine Garantie für das Löschen aller temporären Zeichenketten im
  verwalteten Speicher, der Windows-Anzeige oder im separaten Hostprozess.
- Die Vergleichsreferenz hält einen HMAC mit zufälligem, lokalem Vergleichsschlüssel
  bis zum Entfernen, Ersetzen oder Verlassen der Seite. Erst eine weitere
  eindeutige Antwort ergibt einen Vergleich. Aus einem Treffer entsteht
  weder eine Authentifizierung noch eine Schreibfreigabe.
- Der Projektbaum übernimmt nur die Metadaten des geprüften, gespeicherten
  Projekts und seiner gebundenen Profile. Er zeigt keine Schlüsselwerte,
  Dateiinhalte, Aufgaben-XML oder Referenzen des Schlüsselanbieters.
  Dateien und Rechte sind Sollwerte. Die Readerabfrage belegt weder
  Kartenbelegung noch freien Speicher.

## Projekt und Sitzung

- Studio erstellt einen Leserplan und einen Hostvertrag mit eigenem Schema
  `2.0`. Das ist eine interne Beschreibung. `executionApproved` und
  `inventoryComplete` sind falsch. Es gibt keine automatische
  Schlüsselprobe und keine Erkennung per altem Projektstart.
- Die Projektprüfung gleicht Manifest, Zielprojekte, Aufgabenbindungen,
  Berechtigungsanforderungen und Zeitpunkt ab. Bei verfügbarer Quelle
  kontrolliert sie die Erweiterungsziele gegen die gebundenen Profile.
  Ein alleinstehender Projektordner kann die Herkunft und Aktualität der
  Quelle nicht beweisen. Ein reines Mastering-Projekt benötigt kein
  Kodierschema.
- Erzeugte `.rfPrj`-Aufgaben enthalten native `KeyBindings` mit dem
  Anbieter `bridge-client`. Bei jedem Build entstehen neue zufällige
  Verweise. Die zugehörigen Metadaten verknüpfen Datei, Aufgabennummer,
  Slot, Algorithmus, Anwendungs-ID, Schlüsselnummer und Zweck. Ein
  übereinstimmender Verweis allein erlaubt keine Schlüsselauskunft.
- **Korrigierte Zuordnung.** Das Original verwendet bei `AppExistCheck`
  den Slot `desfire.app.current` für das Verzeichnis auf Kartenebene
  (Anwendung 0, Schlüssel 0). Vor dem Wechsel des Kartenschlüssels
  gehört dort der Transport-PICC-Schlüssel hin. Die zu prüfende AID
  ist das Vergleichsziel. Der Test unterscheidet den Schlüsseltyp der
  Karte vom Schlüsseltyp der Anwendung. Aus dieser Korrektur lässt sich
  die Ursache einer älteren Feldmeldung nicht rückwirkend ableiten.
- Bei einer geschützten Sitzung vergleicht Studio die Revision der
  Projektquelle und die SHA-256-Werte der temporären Vertragsdateien
  und Archive. Änderungen, fehlende oder zusätzliche Dateien sperren
  die alte Sitzung bis zum erneuten Laden. Der Abgleich unterstützt die
  lokale Prüfung. Er ist keine Signatur oder Berechtigung. Bei der Vorbereitung
  darf nur die Sitzung mit der passenden Projektsperre den Stand von
  `Letzte_Kodierung.json` fortschreiben. Der neue Vergleichswert stammt
  aus den von Studio erzeugten Bytes.
- Die Bereinigung erkennt eigene, verwaiste Sitzungen an Name,
  Markierungsdatei und freier Sperrdatei. Sie überspringt fremde,
  unvollständige und noch verwendete Ordner.
- Alte Arbeitsordner bleiben erhalten. Liegt dort ein veraltetes
  Erkennungsprojekt, den neuen Build in einem getrennten Ordner erzeugen.
  Es gibt keine stillschweigende Migration vorhandener Vaults oder
  Installationen. Die bisherige RC15-Abnahme gilt nur für die damaligen
  Dateien.

## Automatisierte Nachweise

Die Ergebnisse sind nach Prüfstand getrennt. Das
[Prüfprotokoll für 2.3.0](RFIDGEAR-230-2026-12-28.md) nennt die
ausgelieferten Bibliotheken und den tatsächlichen Starttest.

| Prüfung | Ergebnis |
| --- | --- |
| [Transponderanalyse `a6dcc60`](https://github.com/schaffrath94/SieEncode/commit/a6dcc60376fd03d39fd0c2e9fb6c1fedec0fc284) | 126/126 Studio-Regressionen, 140 WPF-Prüfungen mit fünf synthetischen Szenarien und 118/118 Integrationsfälle mit den vier Bibliotheken aus 2.3.0. Darunter sind sechs Readerfälle mit leerem Feld, fehlender Voraussetzung, EV1, EV2, unbekanntem Typ und mehreren Kennungen. Keine Hardwareabnahme. |
| [Studio `ba8e22f`](https://github.com/schaffrath94/SieEncode/commit/ba8e22fb88422bf01e3006abd8608950e2089961) | 112/112, darunter 22 zur Originalschnittstelle. Die CLI erzeugte sieben Archive und bestätigte drei Ablehnungen. 13 Phasen der Schlüsselbibliothek auf einem Windows-Konto und lokaler HTTPS-Test ohne SieTask bestanden. |
| Quelltests des Originals | Jeweils 85/85 mit [2.1.1](https://github.com/c3rebro/RFiDGear/tree/02ef5a22007a999e0512e774fa93c9def48bdc2c) und [2.3.0](https://github.com/c3rebro/RFiDGear/tree/eb690a475e074da03da4d668ac352ecebdac5749). Die frühere Ausgabe dient nur dem Vergleich. |
| Oberfläche vor dem Paketwechsel | 132 Prüfungen mit fünf Szenarien bestanden. Der getrennte Dialogtest mit synthetischen Projekten bestand ebenfalls. |
| [Umstellung auf das Paket 2.3.0](RFIDGEAR-230-2026-12-28.md) | 22/22 gezielte Studio-Prüfungen. Echter Dateivergleich und Leerlauftest nach dem Upgrade bestanden. Mit vier ausgelieferten Bibliotheken bestanden 86/86 Tests einschließlich des Identitätsnachweises sowie 45/45 weitere Tests des Originals zu Erweiterungen und Oberfläche. |
| [Zusammenhängende Kodierläufe](RFIDGEAR-KODIERLAEUFE-2026-12-28.md) | Drei Ausgangslagen mit sechs erfolgreichen Abläufen und 23 Abbruchfällen bei simuliertem Reader. Die Station bleibt für den echten Betrieb gesperrt. |

**Abgrenzung.** Die Befehlsprüfungen führen die Originalbefehle einzeln an
`KeyRecordingReader` aus. Ein künstlicher Kanal liefert ausschließlich
flüchtiges Testmaterial an den originalen `BridgeKeyProvider`. Die Tests
prüfen auch die Ablehnung des letzten benötigten Schlüssels, unerwartete
Anfragen, den Inhalt der synthetischen Ausgabedateien und die Trennung
der Aufgaben. Sie belegen weder ein vollständiges Kartenprotokoll noch
die Ausführung einer realen Schreibsequenz. Die separaten
[Tests des Leseablaufs](RFIDGEAR-PRUEFUMFANG-2026-12-27.md) verwenden
isolierte Verbindungen und simulierte Reader.

## Installer

Der Studio-Build enthält keine gebündelte Runtime. RFiDGear wird separat
installiert. Weder die historische Runtime noch das Original wird durch
den Studio-Build signiert. Für einen reinen Eingangscheck mit PowerShell 7
im Studio-Verzeichnis dienen diese Laborversionen.

```powershell
./Build-Release.ps1 -PackageVersion 1.0.0-probe.1 -MsiProductVersion 1.3.1 -CheckInputsOnly
```

Für die zusätzliche lokale MSI-Datenbankprüfung WiX 3 bereitstellen und
den Platzhalter durch den Pfad zum Verzeichnis mit den WiX-Programmen
ersetzen.

```powershell
./Build-Release.ps1 -PackageVersion 1.0.0-probe.1 -MsiProductVersion 1.3.1 -InstallerProbe -WixBin '<WiX-3-bin>'
```

Die Probe hat eine unerfüllbare Startbedingung. Sie prüft unter anderem die
Produktfamilie, Versionsfolge, den Installationspfad, alle Nutzdateien
und die Sperre gegen mitgelieferte Hostdateien. Nach bestandener Prüfung
wird die temporäre MSI-Datei entfernt. Es gibt kein freigegebenes
Installationspaket. Die historische MSI-Version `1.3.0` ist belegt.

## Vor jeder Weitergabe

Für die drei Kartenstände gilt die [Abnahmematrix für den vollen Betrieb](FREIGABE-KARTENBETRIEB-1.0.md).

1. **Original prüfen.** Die [Vereinbarung mit dem Entwickler](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8119804824)
   trennt die Lizenzarbeiten von den [vollständigen Inventuren](https://github.com/c3rebro/RFiDGear/issues/232).
   Für [freien Speicher](https://github.com/c3rebro/RFiDGear/issues/427),
   Anwendungen und Dateien Fehler, Teilergebnis, leere Liste und
   Vollständigkeit getrennt testen. Ein neuer Versionsstring genügt nicht.
   Die [Paketprüfung des Originals 2.3.0](RFIDGEAR-230-2026-12-28.md)
   auf jede künftig verwendete Ausgabe neu anwenden. Die Weitergaberechte
   für das tatsächliche Studio-Paket vorab klären.
2. **Übernahme am echten Host absichern.** Vertrauenswürdige Modulherkunft,
   Projekt- und Kartenbindung, Schlüsselübergabe und Entzug je Anfrage,
   Abbrüche, Neustart und unabhängiges Rücklesen belegen. Unklarer Ausgang
   bleibt gesperrt. Keine automatische Wiederholung.
3. **Isolierte Windows-Prüfung.** Mit gültig lizenzierter Umgebung zwei
   getrennte Konten, Einladung, Offline-Nutzung, Entzug und Recovery testen.
   Neuinstallation, Upgrade einer alten Testinstallation, Rücknahme,
   Start und Deinstallation mit Erhalt der Daten und der separaten
   RFiDGear-Installation belegen. Keine Änderung der Hostinstallation.
4. **Technische Abnahme.** Nach Freigabe ausschließlich einen geeigneten
   Testreader und ausdrücklich freigegebene Testkarten verwenden. Den
   tatsächlichen Stand einschließlich Programmversion, Prüfsummen,
   Hardware und Ergebnissen dokumentieren. Erst anschließend über
   einen Kollegentest entscheiden.

[Roadmap](../ROADMAP.md) · [Testanleitung](../AUTOMATISCHE-PRUEFUNGEN.md)
· [Rechte](RFIDGEAR-RECHTE-2026-12-26.md) · [Vertrag](../../RUNTIME.md)
