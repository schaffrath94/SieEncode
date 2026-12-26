# SieEncode 1.0 – Vault einfach erklärt

**Entwicklungsstand für das erste Release.** Es gibt noch **kein veröffentlichtes SieEncode-Projekt und keine zu übernehmenden Vault-Dateien aus einem früheren Release**. Der Einstieg unten beschreibt die **Neuanlage**. Bereits vorhandene interne Teststände begründen keine zusätzliche Benutzerpflicht zur Migration.

## Das Wichtigste in 30 Sekunden

Ein **Projekt** beschreibt, *was* auf eine Karte geschrieben werden soll. Der **Projekt-Vault** schützt die geheimen Kartenschlüssel, die zum späteren Kodieren und Ändern gebraucht werden. Die **persönliche Identität** ist Ihr privater Zugang auf Ihrem Windows-Benutzerkonto. Die **Offline-Gruppe** entscheidet, welche Personen mit ihren freigegebenen Geräten einen bestimmten Gruppen-Vault öffnen dürfen.

> Persönliche Identität vorhanden ≠ Gruppenmitgliedschaft ≠ Zugriff auf jeden Projekt-Vault.

Beginnen Sie mit dem persönlichen Zugang und der Teamfreigabe. Danach wählen Sie die passende Quelle. Für gemeinsam gepflegte Schlüssel verwenden Sie die [Schlüsselbibliothek](SCHLUESSELBIBLIOTHEK-1.0.md). Der folgende Projekt-Vault-Ablauf gilt für einen eigenen, unabhängigen Schlüsselbestand eines Projekts.

## Begriffe ohne Fachchinesisch

| Begriff | Bedeutung | Wer macht das? |
|---|---|---|
| Persönlicher Zugang | Zertifikat und **privater** Schlüssel im aktuellen Windows-Benutzer. Einmalig pro Benutzer; bei mehreren Identitäten den richtigen Fingerabdruck prüfen | Jede Person selbst |
| Öffentliche Einladung (`.recipient.json`) | Öffentlicher Zertifikatsteil. Darf an die Hauptverwaltung gehen; enthält **keinen** privaten Schlüssel und gibt noch keine Rechte | Kollege exportiert, Hauptverwaltung prüft |
| Hauptverwaltung | Signiert und verteilt die Liste der Personen, Geräte und Gruppen. Besitzt einen **separaten Verwaltungs-Signierschlüssel** | Zuständige Verwaltungsstelle |
| Gruppenstand (`.group-enrollment.json`) | Von der Hauptverwaltung signierte öffentliche Freigaben mit Revision. Wird auf jedem Offline-Rechner **ausdrücklich** importiert und unabhängig geprüft | Hauptverwaltung exportiert; jeder Kollege importiert |
| Gruppe | Beispielsweise „Kodierer Aachen“. Ein Gruppenprojekt wird genau einer ausgewählten Gruppe zugeordnet. Eine Person kann mehreren Gruppen angehören | Hauptverwaltung |
| Gruppen-Vault | Verschlüsselte Kartenschlüssel **eines Projekts**. Er wird für die freigegebenen Gruppengeräte und den separaten Recovery-Zugang verschlüsselt | SieEncode erstellt nach bewusster Projektauswahl |
| Recovery-Identität | Separater, geschützter Rettungszugang für den Gruppen-Vault – **nicht** der alltägliche Benutzerzugang und **nicht** bloß ein Sicherungsordner | Hauptverwaltung organisiert und genehmigt |
| Vault-Sicherung | Zusätzliche verschlüsselte Dateisicherung außerhalb des Projektordners, bei Mastering verpflichtend | Einrichtender des Arbeitsplatzes/Administrierende |

## Beispiel: Hauptverwaltung und zwei Kodierer

1. Die zuständige Verwaltung öffnet `Einstellungen → Verwaltung und Recovery → Ich verwalte Personen und Gruppen · Hauptverwaltung → Schlüssel, Kunden und Gruppen verwalten`. Nur bei einem neuen Team unter **Recovery und Verwaltung** eine unabhängige Hauptverwaltung erstellen und den privaten Verwaltungsschlüssel getrennt sichern.
2. Alle Beteiligten können unter `Einstellungen → Mein Zugang → 1 · Mein persönlicher Vault-Zugang` den eigenen Zertifikatszugang einmalig anlegen, falls keiner vorhanden ist. Bei mehreren vorhandenen Identitäten ausdrücklich wählen. **Nicht für jedes Projekt neue Zertifikate erzeugen.**
3. Als Teammitglied **Öffentliche Einladung exportieren** wählen und die Datei der Verwaltung geben. Den Gerätefingerabdruck über einen zweiten unabhängigen Weg bestätigen.
4. Die Verwaltung öffnet **Personen und Geräte**, wählt **Person hinzufügen** und dann **Geräteeinladung zur Person hinzufügen**. Fingerabdruck unabhängig vergleichen. Unter **Gruppen** über **Gruppe hinzufügen** die Gruppe „Kodierer Aachen“ anlegen. Mit **Mitglieder zuordnen** die Personen anhaken, **In Entwurf übernehmen** und **Änderungen signiert speichern** wählen. Eine getrennte Recovery-Identität einrichten, sichern und die Wiederherstellung prüfen. Die öffentliche Einladung über **Recovery und Verwaltung** → **Separate Recovery-Zugänge** freigeben. **Aktuellen Gruppenstand für Kollegen exportieren** wählen.
5. Als Teammitglied unter `Einstellungen → Mein Zugang → 2 · Teamzugriff und Offline-Gruppen` beim ersten Mal **Ersten Gruppenstand registrieren** wählen. Die Bibliotheks-ID und den Fingerabdruck der Hauptverwaltung unabhängig prüfen. **Verwaltung registrieren** wählen. **Meine Geräte und Gruppen** zeigt den geprüften lokalen Stand.
6. Bei späteren Änderungen **Aktualisierten Gruppenstand importieren** wählen. Die eigenen Geräte unter **Mein Zugang** vergleichen, den vollständigen Stand unter **Alle Personen und Rechte** prüfen. Erst dann bestätigen und **Geprüften Stand übernehmen** wählen. Die Datei zu kopieren oder sich bei Windows anzumelden ändert die örtliche Registrierung nicht.
7. Für eigene Schlüssel im Team als Projektverantwortlicher mit aktiver Gruppenzugehörigkeit **Neues Projekt** wählen. Profil und Projektdaten prüfen. Über **Zu den Schlüsseln** → **Neue Schlüssel erzeugen** die Zielschlüssel vorbereiten. **Gruppen-Vault für dieses Projekt einrichten** öffnen, Bibliothek und Gruppe wählen, neuen Projektnamen prüfen und die Erstellung bestätigen. SieEncode prüft die Richtlinie, den eigenen berechtigten privaten Zugang und mindestens einen aktiven Recovery-Zugang. Für gemeinsam gepflegte Schlüssel im neuen Entwurf **Schlüssel aus Bibliothek wählen** und der [Anleitung zur Schlüsselzuordnung](SCHLUESSELBIBLIOTHEK-1.0.md#ich-verwende-die-bibliothek-in-einem-projekt) folgen.
8. Im Alltag das Gruppenprojekt mit dem berechtigten Windows-Konto öffnen. SieEncode prüft den lokalen signierten Gruppenstand, den Projekt-Vault und den passenden privaten Schlüssel. Dann lassen sich Schlüssel für die lokale Sitzung verwenden. Für die spätere Kartenkodierung sind eigene Prüfungen mit Leser und Karte erforderlich.

**Für ein persönliches Projekt** mit eigenen Schlüsseln nach **Neue Schlüssel erzeugen** zunächst **Zwischenspeichern** wählen. Unter **Mehrbenutzerzugriff** den eigenen Empfänger prüfen und mit getrennter Recovery-Passphrase sichern. Die Gruppenverwaltung wird dafür nicht benötigt. Der Entwurf enthält bis zur Vault-Sicherung die Schlüssel nur im Arbeitsspeicher.

## Was passiert, wenn etwas fehlt?

- **Kein persönliches Zertifikat:** Im eigenen Windows-Benutzer einmalig den persönlichen Zugang erstellen. Nicht stellvertretend auf einem anderen Windows-Konto erzeugen.
- **Mehrere Zertifikate:** Bewusst auswählen und den Fingerabdruck prüfen. Keine dritte Identität als „Lösung“ erzeugen.
- **Keine Gruppenregistrierung:** Signierte öffentliche Registrierungsdatei von der Hauptverwaltung anfordern und deren Fingerabdruck unabhängig bestätigen. SieEncode erzeugt daraus **keine** eigene Freigabe.
- **Gruppenregistrierung vorhanden, aber kein Zugriff:** Die Hauptverwaltung muss Person, Gerät und richtige Gruppe prüfen und ggf. **signiert aktualisieren**. Anschließend die neue Version am Arbeitsplatz importieren. Es kann auch eine veraltete Projekt-Vault-Empfängerliste vorliegen; nach echter Rechteänderung den Gruppen-Vault **ausdrücklich** abgleichen.
- **Kein aktiver separater Recovery-Zugang:** Hauptverwaltung muss diesen vor der Neuanlage freigeben. Der Benutzer darf diese Sicherheitsanforderung nicht umgehen.
- **Vault lässt sich nicht öffnen:** Keine neuen Produktivkeys erzeugen, keinen neuen „Ersatz-Vault“ anlegen und nicht ungeprüft weiterkodieren. Zuerst Zertifikat, signierte Revision, Gruppe, Projektbindung und vorhandene sichere Sicherung klären.
- **Schlüssel des einzigen berechtigten Windows-Benutzers weg:** Ein gültig eingerichteter separater Recovery-Zugang oder ein geeigneter anderer noch berechtigter Gruppenzugang ist erforderlich. Eine öffentliche Einladung allein stellt den privaten Schlüssel **nicht** wieder her.

## Entzug: Was wirklich gesperrt wird – und was nicht

**Wichtig für SieEncode 1.0: Das Ändern einer Offline-Gruppenmitgliedschaft ist keine rückwirkende Schlüsselsperre.** Ein Mitarbeiter, der vor dem Entzug seinen **privaten** Zertifikatsschlüssel und eine Kopie des damaligen Projekt-Vaults samt altem signiertem Gruppenstand besitzt, kann diesen historischen Stand grundsätzlich weiterhin entschlüsseln. Die signierte neue Freigabe ist keine Nachricht, die ein offline abgelegtes altes Geheimnis nachträglich löscht. Selbst wenn der Mitarbeiter den neuen Stand in der aktuellen Anwendung importiert, kann er die aufbewahrte alte Dateikopie außerhalb des aktuellen Arbeitsflusses verwenden.

Daher sind **vier verschiedene Maßnahmen** erforderlich:

1. **Freigabe für künftige Arbeit ändern:** Hauptverwaltung entfernt die Person bzw. deaktiviert ihr Gerät, signiert die neue Gruppenrevision und verteilt sie. Jeder aktuelle Offline-Arbeitsplatz muss sie selbst importieren.
2. **Aktuellen Projekt-Vault aktualisieren:** Eine nach dem Entzug noch berechtigte Person öffnet jeden betroffenen aktuellen Projekt-Vault und führt ausdrücklich den **Empfängerabgleich mit neuer Verschlüsselung** durch. Die neuen Vault-Bytes enthalten keinen neuen Zugang mehr für den ehemaligen Mitarbeiter. Das kann eine **alte Kopie nicht unbrauchbar machen**.
3. **Historische Kopien schützen:** Keine alte verschlüsselte Sicherung automatisch im gemeinsamen Projektordner ablegen. SieEncode verwendet für neue historische Vault-Sicherungen beim Abgleich ein gesondertes Verzeichnis im **lokalen Benutzerprofil des Ausführenden**; ein Ziel innerhalb des Projektordners wird abgewiesen. Diese Dateien **enthalten weiterhin den alten Empfängerkreis** und müssen durch die Verantwortlichen zugriffsgeschützt, gegebenenfalls getrennt gesichert und aufbewahrt werden. Der lokale Speicherort ist allein **keine** Garantie für sichere Zugriffsrechte.
4. **Bei tatsächlichem Sicherheitsentzug der Kartenschlüssel:** Sämtliche betroffenen Schlüssel **kontrolliert auf den Karten und in den zuständigen Hostsystemen bzw. Lesern ändern**. Bis zum wirksamen Austausch können zuvor bekannte Schlüssel weiter missbraucht werden. Eine bloße neue Vault-Verschlüsselung ersetzt **keinen** Karten-Schlüsselwechsel. Schlüsseldiversifikation gehört nicht zum Umfang von SieEncode 1.0.

**Unmögliches Versprechen:** Vollständig offline verteilte, bereits entschlüsselbare Daten können nicht nachträglich zentral zurückgerufen werden. Für einen **unmittelbaren, überprüfbaren Entzug** vor jeder Verwendung müssen Schlüsseloperationen von einer erreichbaren, vertrauenswürdigen Autorisierungsstelle bzw. einem entsprechend gesicherten Schlüsselgerät kontrolliert werden. Das würde den Betriebsmodus beeinflussen. Zeitlich begrenzte Offline-Freigaben und Hardwaremodule können das Risiko begrenzen, ersetzen aber nicht automatisch die sofortige Fernsperre alter frei kopierbarer Dateien.

## Schlüsselbibliothek oder Projekt-Vault?

Wählen Sie für einen neuen Entwurf einen der beiden Wege.

- **Projekt-Vault** für einen unabhängigen, eigenen Schlüsselbestand des Projekts. Der oben beschriebene Gruppenablauf gilt für diesen Weg.
- **Schlüsselbibliothek** für wiederverwendbare Kundenschlüssel. Unter „Schlüsselbibliothek“ → „Anleitung“ finden Sie die [Bedienanleitung](SCHLUESSELBIBLIOTHEK-1.0.md). Die Projektdatei hält Verweise auf festgelegte Schlüssel-IDs und Versionen. Ein zusätzlicher Projekt-Vault ist bei diesem Weg ausgeschlossen.

Der signierte Gruppenstand legt die Berechtigungen fest. Er enthält keinen Schlüsselbestand. Eine vorhandene verschlüsselte Kopie kann auch offline verwendet werden. Um einen bislang fehlenden Bestand über HTTPS abzurufen, muss eine Zentrale eingerichtet sein. Die Anbindung an die SieTask-Plattform und die Abnahme auf mehreren Arbeitsplätzen stehen noch aus.

Anzeige und Kopieren von Klartext benötigen persönliche Freigaben. Der Besitz des Verwaltungsschlüssels allein genügt dafür nicht. Die Anwendung zeigt den Status des lokalen Katalogs und des zentralen Abgleichs getrennt. Alte Offline-Kopien und bereits bekannte Werte bleiben bei einem Rechteentzug ein Risiko. Ein Statuswechsel in der Bibliothek ändert weder Karten noch Leser oder SIPORT.

## 1.0 – was wir bewusst nicht verlangen

Für die erste Nutzung sind **keine Altprojekt-Migration, keine bisherige Team-Empfängerliste, kein Vault aus einer früheren SieEncode-Version und keine Konvertierung einer alten RFiDGear-Datei** erforderlich. Nur die Funktionen für neue persönliche oder Gruppenprojekte und deren sicheren Lebenszyklus gehören in den normalen Ablauf. Technische Kompatibilitätsroutinen können im Entwicklungsquellcode verbleiben, sind aber **keine** Benutzeraufgabe für Version 1.0.

**Wichtig:** Diese Anleitung beschreibt den implementierten Entwicklungsweg; die endgültige Windows-, Zwei-Benutzer-, Recovery-, MSI- und Hardwareabnahme ist noch nicht erfolgt. Sie ist keine Produktivfreigabe.
