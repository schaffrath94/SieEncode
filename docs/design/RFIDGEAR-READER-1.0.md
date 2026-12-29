# Reader für die erste Kartenfreigabe

Pro Arbeitsplatz wird **genau ein Reader** eingesetzt. Die Auswahl erfolgt
in der separat installierten RFiDGear-Version. Ein paralleler Betrieb ist
kein vorgesehenes Szenario. Die folgenden Kombinationen sind Prüfziele.
Keine davon ist mit dem neuen Studio bereits für den Kartenbetrieb freigegeben.

| Reader | Zu prüfender Anschluss in RFiDGear | A · Neu | B · Vorbereitet | C · Erweitern |
| --- | --- | --- | --- | --- |
| ELATEC TWN4 | ELATEC, konkretes Modell und Firmware aufnehmen | offen | offen | offen |
| FEIG ID CPR30pro | PC/SC, konkrete Variante und Treiber prüfen | offen | offen | offen |
| Vorgänger des CPR30pro | Modell am Gerät bestätigen, PC/SC prüfen | offen | offen | offen |

FEIG nennt den [ID CPR40.30 als Vorgänger](https://www.feig.de/en/news-en/new-hf-desktop-reader/).
Der [ID CPR30pro](https://www.feig.de/en/rfid-and-barcode-systems/id-cpr30pro/) bietet je nach Betriebsart verschiedene
Schnittstellen. Das [Datenblatt zum CPR40.30-A](https://www.feig.de/wp-content/uploads/Datenblatt_Identification_Tischleser_ID_CPR40_30.pdf)
beschreibt ein serielles Modell. Die Bezeichnung des vorhandenen älteren
Readers, sein Treiber und der Betrieb unter der eingesetzten Windows-Version
sind noch zu prüfen. Aus der Produktfamilie allein folgt keine Freigabe.
Eine abweichende Geräteausführung braucht einen eigenen Nachweis.

## Arbeitsplatz vor der Prüfung einordnen

1. Typbezeichnung, Anschluss, Treiberversion und Firmware lokal aufnehmen.
   Seriennummern und persönliche Daten weglassen.
2. In RFiDGear den tatsächlich verwendeten Anbieter und den Reader prüfen.
   Für FEIG muss der Treiber das Gerät als PC/SC-Reader bereitstellen.
   RFiDGear 2.3.0 verwendet dafür [LibLogicalAccess](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/ReaderDevice.cs#L26-L66).
   Der native FEIG-Hostmodus ist für diesen Weg nicht belegt.
3. Bei fehlender oder mehrdeutiger Zuordnung stoppen. Auch einen
   eingebauten oder virtuellen Smartcard-Reader berücksichtigen.
   Die [PC/SC-Auswahl](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/PcscReaderChoice.cs#L34-L50) kann ohne passenden Eintrag
   und ohne konfiguriertes SAM auf den Standardreader zurückfallen.
   Das Feld [`reader.name`](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear.Bridge.Contracts/StatusDtos.cs#L30-L46) ist Anzeigetext.
   Es taugt weder als technische Freigabe noch als verlässliche Gerätekennung.
4. Erst auf einem ausdrücklich freigegebenen Testplatz die [drei
   Kartenfälle](FREIGABE-KARTENBETRIEB-1.0.md#abnahme-am-testplatz) je
   Konfiguration getrennt nachweisen. Beim Wechsel von Anbieter, Gerät oder
   Treiber die zutreffenden Nachweise erneut bewerten. Ergebnisse nicht
   auf andere Modelle übertragen.

## Grundlage der Bedienanleitung

Die [Einrichtung in der deutschen Oberfläche](../STARTSEITE-UND-EINSTELLUNGEN.md#elatec-oder-feig-in-rfidgear-einrichten)
ist aus der geprüften Version abgeleitet. Die Sichtprüfung mit den konkreten
Geräten steht aus. Der Studio-Befehl startet das Original ohne externe
Steuerung. Die folgenden Schritte finden im Original statt.

- [Menü](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Views/MainWindow.xaml#L570-L576), [Einstellungsdialog](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Views/SettingsView/SetupView.xaml#L25-L87),
  [Geräteauswahl](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Views/SettingsView/SettingsTabPages/TabPageReaderSettingsView.xaml#L19-L109) und
  [deutsche Texte](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Resources/Manifest.de.resx).
- [Vorauswahl des ersten PC/SC-Geräts](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/ViewModels/SetupViewModel.cs#L554-L578),
  [Remotedesktopprüfung](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/ViewModels/SetupViewModel.cs#L78-L95) und
  [Verbindungsversuch einschließlich Kartenabfrage](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/ViewModels/SetupViewModel.cs#L157-L233).
  Deshalb das Feld bei der Einrichtung frei halten.
- [Übernahme der Auswahl](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/ViewModels/MainWindowViewModel.cs#L2285-L2339)
  für den späteren Readeraufruf.

## Zwei offene Prüfungen für Backup-Dateien

**Quellprüfung von RFiDGear 2.3.0, kein reproduzierter Hardwarefehler.**
Beide Fragen wurden dem Originalentwickler im [RFiDGear-Issue #485](https://github.com/c3rebro/RFiDGear/issues/485)
mit Quellstellen und einem Vorschlag für den PC/SC-Test gemeldet. Die
Rückmeldung und die Prüfung am konkreten FEIG-Gerät stehen noch aus.

Die Bewertung stützt sich auf die [dokumentierte Bibliotheksversion](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/ThirdParty/LibLogicalAccess/README.md#L5-L30).
Nur der konkrete installierte Dateisatz und die Prüfung am Gerät zeigen,
welche Ergebnisse der jeweilige Anbieter tatsächlich liefert.

- **Dateigröße.** Der [PC/SC-Anbieter](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/LibLogicalAccessProvider.cs#L2475-L2522) verwendet
  `getFileLength` für die Größenangabe. Die [Implementierung in 3.7.0](https://github.com/liblogicalaccess/liblogicalaccess/blob/29ba94243fab13104cd54c8ca9efd2bf5652ff80/plugins/logicalaccess/plugins/cards/desfire/desfirecommands.cpp#L120-L140)
  ermittelt sie nur für Dateityp 0. Bei einer Backup-Datei vom Typ 1 kann
  daher 0 ankommen. Der [Vergleich im Original](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/Tasks/DesfireFileSettingsChecker.cs#L106-L142) muss eine
  unbekannte Größe bei angeforderter Größenprüfung weiterhin ablehnen.
- **Dauerhaftes Speichern.** Die [Schreibaufgabe](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/ViewModels/TaskSetupViewModels/MifareDesfireSetupViewModel.cs#L3535-L3570) verlangt
  für ELATEC eine ausdrückliche [Transaktionsbestätigung](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/ElatecNetProvider.cs#L1586-L1608).
  Der [PC/SC-Schreibpfad](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/LibLogicalAccessProvider.cs#L1415-L1445) ruft `writeData` auf.
  Seine [Bestätigungsmethode](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Infrastructure/ReaderProviders/LibLogicalAccessProvider.cs#L2573-L2576) ist nicht implementiert.
  LibLogicalAccess trennt [Schreiben](https://github.com/liblogicalaccess/liblogicalaccess/blob/29ba94243fab13104cd54c8ca9efd2bf5652ff80/plugins/logicalaccess/plugins/readers/iso7816/commands/desfireiso7816commands.cpp#L721-L739) und
  [Bestätigen](https://github.com/liblogicalaccess/liblogicalaccess/blob/29ba94243fab13104cd54c8ca9efd2bf5652ff80/plugins/logicalaccess/plugins/readers/iso7816/commands/desfireiso7816commands.cpp#L839-L842). Auch das [C#-Beispiel](https://github.com/liblogicalaccess/liblogicalaccess-swig/blob/ab8db001643485c7915d8ac964ecef75232c02ce/sources/DESFireEV1Tests/TestAllDESFire.cs#L412-L437)
  bestätigt vor dem Lesen. Ob die ausgelieferte PC/SC-Kette dies an anderer
  Stelle erledigt, ist offen.

Für jede Konfiguration eine Standarddatei und eine Backup-Datei mit
bekannter positiver Größe im synthetischen Testprofil vorsehen. Bei jeder
Datei unabhängig Größe, Typ, Kommunikation und alle Rechte kontrollieren.
Den vorher festgelegten geänderten Inhalt nach vollständiger Entnahme und
erneuter Vorlage in einem frischen Leseauftrag vergleichen. Fehlende
Bestätigung, unbekannte Größe oder alte Daten sperren die Freigabe.
Kein automatisches Wiederholen und kein Ausweichen auf eine Standarddatei.

## Was die automatischen Tests belegen

Die [Laborprüfung](RFIDGEAR-KODIERLAEUFE-2026-12-28.md) nutzt einen
synthetischen Reader. In einem Fehlerfall sind die geänderten Daten zuerst
lesbar und nach erneuter Vorlage verschwunden. Im zweiten Fall meldet der
Reader trotz korrekter Daten keine gültige Dateigröße. Beides stoppt den
Ablauf. Im gemischten Projekt haben zwei gleich große Dateien mit derselben
Nummer in verschiedenen Anwendungen unterschiedliche Typen. Der Test prüft
auch, ob nur der Stand oder der gemeldete Typ der zweiten Datei abweicht.
Die Simulation bildet weder einen physischen Transaktionsabschluss noch
einen FEIG-Treiber nach.
Der ergänzende Originaltestlauf prüft ELATEC mit Testdoppel, die Auswahl
des PC/SC-Readers, die Einordnung von Karten und die Dateivergleiche.
Auch bei erfolgreichem Lauf bleiben alle neun Felder oben offen.
