# RFiDGear und SieEncode · Rechte vor der Weitergabe

Stand 28.12.2026 (MEZ). Technische Bestandsaufnahme für SieEncode 1.0.
Eine Freigabe zur Weitergabe liegt nicht vor.

## Aktueller Paketvergleich

Studio setzt eine separate Installation des [Originals 2.3.0 für Windows x64](https://github.com/c3rebro/RFiDGear/releases/tag/v2.3.0)
voraus. Der Studio-Installer übernimmt weder das Originalprogramm noch die
bisherige Runtime, die Reader-Bibliotheken oder den Card Check Assistant.
Die folgenden Befunde beziehen sich auf das
[geprüfte Originalpaket](RFIDGEAR-230-2026-12-28.md).

- Die aus dem Bundle entnommene `license.rtf` hat die SHA-256
  `1E719640B4AFFEC5D286821DF3FA4AA179422A54086F10A8353774ED08DCC017`.
  Der Text des MSI-Dialogs `LicenseAgreementDlg/LicenseText` hat denselben
  Inhalt wie die [RTF im Quellstand](https://github.com/c3rebro/RFiDGear/blob/v2.3.0/RFiDGear/Resources/license.rtf)
  und die Bundle-Datei. Geprüft wurde der Text nach Vereinheitlichung der
  Zeilenenden und ohne äußere Leerzeichen.
- Die im MSI enthaltene Datei `Licenses/RFiDGear-LICENSE.txt` stimmt nach
  Vereinheitlichung der Zeilenenden mit der [MIT-Lizenz](https://github.com/c3rebro/RFiDGear/blob/v2.3.0/LICENSE)
  überein. SHA-256 der ausgelieferten Datei
  `049516138592C5FF34B9FD9DD11A1C9D9DBAC48146240DE2A49413D056F3E6AA`.
- Die [Hinweise zu Drittkomponenten](https://github.com/c3rebro/RFiDGear/blob/v2.3.0/RFiDGear/Licenses/THIRD-PARTY-NOTICES.txt)
  stimmen bei gleicher Textprüfung mit der installierbaren Fassung überein.
  SHA-256 der ausgelieferten Datei
  `AC49175B72D3DEDA3038AAA0D6CAF43E6F5240F2621CAF4D465885D202C167CE`.
  Die Abschnitte zu Wrapper, nativem Paket und cppkcs11 wurden ergänzt.
  Der Herausgeber beschreibt weiterhin offene Fragen zur Lizenzzuordnung.

Die Prüfung belegt den Textbestand des separaten Setups. Für eine
Weitergabe von Studio sind eigene Nutzungsbedingungen, übernommene
Quellteile, Vorlagen und alle tatsächlich enthaltenen Komponenten
gesondert zu prüfen. Aus den Pakettexten folgt keine Freigabe für eine
Bündelung, eine Store-Ausgabe oder eine Übernahme von Reader-Bibliotheken.

## Historische Prüfung bis zum 27.12.2026

Die folgenden Angaben zum kombinierten Paket, zur damaligen Releasefolge
und zu den Anfragen gelten jeweils für die dort genannten Stände.

Die Fragen zur Free Edition, zur Herkunft der LibLogicalAccess-Komponenten und zu übernommenen Quellteilen wurden am 26.12.2026 direkt im Originalprojekt unter [c3rebro/RFiDGear #480](https://github.com/c3rebro/RFiDGear/issues/480) an den Entwickler gerichtet. Die Anfrage dokumentiert offene Nachweise. Die eigenen Verteilbedingungen, die endgültige Datei- und Lizenzliste und die Auswahl der nativen Reader-Komponenten sind separat in SieEncode zu prüfen.

**Ergebnis.** Die Hauptlizenz des öffentlichen RFiDGear-Quelltexts ist weiterhin MIT. Die Store-Ausgabe hat einen eigenen Vertriebs- und Lizenzweg. Für eine Weitergabe des derzeit kombinierten SieEncode-Pakets fehlen noch Nachweise zu übernommenem Code, zum LibLogicalAccess-Wrapper und zu den eigenen Nutzungsbedingungen. Die Entwicklung am Studio kann weitergehen. Eine Verwendung des offiziellen freien Hosts wird nach 1.0 separat geprüft. [Original-Lizenz](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/LICENSE) · [Editionen](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/README.md#editions) · [Vergleich der Funktionen](RFIDGEAR-ORIGINAL-2026-12-26.md)

## Was geprüft wurde

- Öffentlich sichtbarer Branch `master` bei [f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605) und 58 Tags. 1.838 eindeutige erreichbare Commits, davon 1.723 auf `master` und 115 weitere aus älteren Tag-Historien. Zum Stichtag war [v2.1.1](https://github.com/c3rebro/RFiDGear/releases/tag/v2.1.1) die jüngste GitHub-Veröffentlichung. Die 220 zusätzlichen Commits auf `master` mit Versionsstand 2.2.0.0 sind Entwicklungsstand.
- Alle Commitnachrichten und 15.610 Dateideltas erfasst. Der Filter für Lizenz-, Hinweis- und Rechtepfade ergab 68 Commits mit 79 Pfaden. Die Suchmenge umfasst auch technische Store-Prüfungen. 347 Commits berührten Paket-, Build- oder Installationsdateien. Mengen überschneiden sich, Merge-Deltas sind gegenüber dem ersten Elternteil erfasst.
- 7.934 unterschiedliche Textstände aus Quellcode, Projektdateien, Installation, Dokumentation und Lizenzdateien nach Urheberschaft, Herkunft und Nutzungsbedingungen durchsucht. 1.111 Stände enthielten Suchtreffer. Auffällige Fundstellen, die Hauptlizenzvarianten und die Setup-Verweise gezielt gelesen und mit den übernommenen Quellen abgeglichen. Der Filter erfasst auch allgemeine Begriffe wie Zugriffsrechte. Kein manuelles Zeilenreview aller Dateien, keine Rechtebestätigung für Grafiken, Binärarchive, fremde Forks oder unerreichbare Commits.
- Vier zusätzliche, isolierte Testklassen des Originals bestanden ohne Überschneidung mit den bisherigen 2.113 Test-IDs. `ThirdPartyNoticesTests` 15/15, `LicenseGateTests` 34/34, `LicenseUiTests` 10/10 und `StoreLicenseTests` 9/9. Damit 2.181 verschiedene bestandene Softwaretests am selben Commit. Testdoubles belegen weder ein tatsächliches Store-Abonnement noch Rechte an fremdem Code.
- Reproduktion in einem vollständigen Checkout mit denselben Referenzen über `git rev-list --all --count`, `git rev-list master --count` und `git log --all --root --raw --no-abbrev --diff-merges=first-parent --no-renames`. Für die Lizenztexte zusätzlich `git log --all --raw -- LICENSE RFiDGear/LICENSE RFiDGear/Resources/license.rtf RFiDGear/Resources/gpl_v3_license.rtf`. Für die vier Klassen gelten die [Testparameter des Originals](RFIDGEAR-ORIGINAL-2026-12-26.md#lokale-isolierte-prüfung-des-originals).

## Lizenzhistorie und Editionen

| Stand | Relevanz |
| --- | --- |
| [Dezember 2016](https://github.com/c3rebro/RFiDGear/blob/f5730c7284be0383b6d84f5d9a2e5ae0074388bb/LICENSE), [Januar 2017](https://github.com/c3rebro/RFiDGear/blob/8355b5a821bf0b4491b683e0ae470852106dd7c4/LICENSE) | MIT mit Copyright 2016 zunächst Steven, danach c3rebro. Beide historischen Hinweise bleiben erhalten. |
| [März 2018](https://github.com/c3rebro/RFiDGear/blob/105f4f6a1c133138421c900092304f7295d01a4e/LICENSE), [neue Wurzel April 2018](https://github.com/c3rebro/RFiDGear/blob/195d71e22fab7d853d03ad62ec71dde0998996c9/LICENSE), [März 2021](https://github.com/c3rebro/RFiDGear/blob/74847b2380cf7ceeb5b31c54f76510c0419c3bad/RFiDGear/LICENSE) | MIT mit Copyright 2018 Steven. Seit 2021 auch im Projektunterordner derselbe Text. Der aktuelle Git-Blob `842a4168f27e201ca48f37c707bc319a33af2797` stimmt nach Zeilenendenabgleich mit der Studio-Beilage und der geprüften Runtime-Lizenz überein. |
| [v2.1.1 Bundle](https://github.com/c3rebro/RFiDGear/blob/v2.1.1/RFiDGearBundleSetup/Bundle.wxs), [x64-MSI](https://github.com/c3rebro/RFiDGear/blob/v2.1.1/RFiDGearSetup/RFiDGear_Setup_x64/Product.wxs) | Im Tag verweist das Bundle auf eine GPL-v3-RTF, das MSI auf eine ältere EULA mit Einschränkungen u. a. für Übertragung und Bearbeitung. Im selben Tag steht die MIT-Hauptlizenz. Das ist ein Widerspruch in den Setup-Quellen. Der konkret angezeigte Text eines veröffentlichten Installers wurde hier nicht geprüft. Vor einer Empfehlung genau dieser Binärfassung klären. |
| [#430](https://github.com/c3rebro/RFiDGear/pull/430) bis [#437](https://github.com/c3rebro/RFiDGear/pull/437), [#439](https://github.com/c3rebro/RFiDGear/pull/439) und [#440](https://github.com/c3rebro/RFiDGear/pull/440) | Kostenpflichtige Store-Ausgabe mit Testzeitraum, eigener Identität, Updatepfad und paketierten Erweiterungen. Keine Übernahme von Store-Bestandteilen, Identitäten, privaten Paketen oder Vertriebsrechten in SieEncode. |
| [#438 vom 16.12.2026](https://github.com/c3rebro/RFiDGear/commit/20967b8002bfcbc79079824d99ebf09acac76846) | Ab diesem Stand verwenden Bundle und MSI den MIT-Text. Das freie Setup nach 2.1.1 liefert keine Erweiterungen mehr mit. Card Check Assistant ist als separates Paket vorgesehen. Eigene Erweiterungen erfordern eine eigene Prüfung von Inhalt, Lizenz und Verteilweg. |
| [#443](https://github.com/c3rebro/RFiDGear/pull/443), [#444](https://github.com/c3rebro/RFiDGear/pull/444), [#445](https://github.com/c3rebro/RFiDGear/pull/445) | Versionsbezogene Hinweise, Prüfungen und Texte für Erweiterungen. SieEncode braucht seine eigene Liste passend zu seiner abweichenden Paketmenge. |
| [#447](https://github.com/c3rebro/RFiDGear/pull/447) bis [#451](https://github.com/c3rebro/RFiDGear/pull/451) | Das Original verwendet ein angepasstes natives x64-Paket `3.7.0.3-rfidgear.2` mit geändertem `mifareultralightcards.dll`. Für diesen Stand gelten der [Bauhinweis](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605/ThirdParty/LibLogicalAccess) und der [Patchstand](https://github.com/c3rebro/liblogicalaccess/commit/0808a70a2b85f3cd85058ffebe2416f114a4a468). Keine Übernahme in die bisherige Runtime. |

## Welche Entscheidungen noch fehlen

1. **Eigene Rechte und Empfängerkreis.** Die MIT-Lizenz gestattet u. a. Änderung und Weitergabe ihrer Bestandteile bei Erhalt des vollständigen Copyright- und Erlaubnishinweises. Das Projekt ist öffentlich. Für eigene SieEncode-Beiträge ist laut [LICENSE.md](../../LICENSE.md) keine allgemeine Open-Source-Lizenz festgelegt. Den zuständigen Rechteinhaber, zulässige interne Nutzung, Weitergabe, Beiträge Dritter, Produktbezeichnung, Logos und ggf. externe Bedingungen gesondert klären. Eine Pflicht zur Veröffentlichung des gesamten eigenen Studios ergibt sich aus der MIT-Lizenz allein nicht. [MIT](https://opensource.org/license/mit) · [GitHub zum öffentlichen Repository](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository)
2. **Übernommene Quellteile.** In den Entwicklungsquellen der bisherigen Runtime finden sich die unten genannten Herkunftshinweise ebenfalls. Für jeden Teil die belegte Erlaubnis für Änderungen und Verteilung samt Bedingungen archivieren. Bei fehlendem Nachweis vor Weitergabe fachlich und rechtlich über Ersatz oder Herausnahme entscheiden. Ein Copyright-Vermerk allein beweist weder einen Verstoß noch die notwendige Erlaubnis.
3. **LibLogicalAccess.** Vor Weitergabe des Wrappers den konkreten Quellstand, die Lizenzfassung, das Bereitstellungsverfahren für den zugehörigen Quellcode und die Bauanleitung dokumentieren. Eine passende Austauschmöglichkeit und die Rechte zur Fehlersuche bei Änderungen prüfen. Keinen pauschalen Ausschluss von Reverse Engineering über diese Rechte legen. Lizenztexte und Links allein reichen als Nachweis nicht aus. [LGPL 2.1 §§ 4 und 6](https://opensource.org/license/lgpl-2-1) · [LGPL 3 § 4](https://opensource.org/license/lgpl-3-0) · [GPL 3 § 6](https://www.gnu.org/licenses/gpl-3.0.html#section6)
4. **GemBox.Pdf.** Die Free-Version erlaubt nach Ziffer 2.5 auch gewerbliche Nutzung. Die Weitergabe hat zusätzliche Bedingungen in Ziffer 3, insbesondere zugelassene Objektdateien als Teil einer eigenständigen Anwendung mit wesentlicher Hauptfunktion, Copyright-Hinweis, Markenverwendung, Haftungsfreistellung und Ausschluss einer Weitergabe als Entwicklungsbibliothek. Die Eignung unseres konkreten Verteilwegs ist noch zu bestätigen. Maßgeblich für den Vergleich ist `licenses/EULA.txt` im [Paket 2025.12.101](https://www.nuget.org/packages/GemBox.Pdf/2025.12.101), SHA-256 `451BB776BD5428615F5C7680F70EAFAB23889C76E67816DAC7F3E00FEC51C906`. Der [Herstellertext](https://www.gemboxsoftware.com/EULA.pdf) kann sich ändern. Die bisherige PDF-Funktion bleibt unverändert.
5. **Konkreter Verteilweg.** Vor einem neuen Paket einen sauberen Quellstand, die tatsächlichen MSI-Dateien, die sichtbare Lizenzseite, die Beilagen und alle benötigten Rechte abnehmen. Bei einem separaten Original-Host später exakt dokumentieren, wer die Software installiert und welche eigenen Bestandteile und Erweiterungen weitergegeben werden. Eine getrennte Installation ändert keine Pflichten für weiterhin selbst ausgelieferten Code.

### Rückmeldung zum Erweiterungssystem

Der Entwickler hat [in #480 zur Herkunft Stellung genommen](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8103055503).
Er ordnet sieben Bestandteile einem älteren MefMvvm-Beispiel zu. Eine
ausdrückliche Lizenz dafür konnte er bislang nicht nachweisen. Für den
Locator verweist er auf einen weiteren Artikel bei CodeProject. Dessen
Nutzungsbedingungen sind noch zu prüfen. Laut seiner Rückmeldung enthalten die veröffentlichten Fassungen bis v2.1.1 den bisherigen
Code. Nach der [Klarstellung zur Store-Ausgabe 2.2.0](https://github.com/c3rebro/RFiDGear/commit/99e21a8f46f3a263389a3f1b6fc75d8ff159b720)
ist auch diese Ausgabe betroffen. [PR #481](https://github.com/c3rebro/RFiDGear/pull/481)
enthält einen [neuen Entwurf](https://github.com/c3rebro/RFiDGear/tree/cf8bbb800a541fb8645c984fa4e23a5d64298c03)
mit beibehaltenen Schnittstellennamen. Die erste damit ausgelieferte Version
steht zum Zeitpunkt der Prüfung noch aus.

Der schreibgeschützte Vergleich des Runtime-Quellstands `a514a14` mit
[dem Original auf f70eaa9](https://github.com/c3rebro/RFiDGear/tree/f70eaa9439a17c8e334dd8fee47a07a032161605)
ergab nach Entfernen von BOM und Vereinheitlichen der Zeilenenden folgende Befunde.

| Vergleich | Dateien der Runtime |
| --- | --- |
| Übereinstimmender Text | `ExportViewModel.cs`, `IViewModelMetadata.cs`, `IUIExtension.cs` |
| Textabweichungen | `MefHelper.cs`, `ViewModelLocator.cs`, `UiExtensionAttribute.cs`, `IUIExtensionDetails.cs` |

Die Metadaten der untersuchten Runtime-DLL mit dem [dokumentierten Hash von
Kandidat 7](offline-groups-candidate7-verification.json) enthalten alle sieben
Typnamen. Ein Typname erlaubt keine Aussage über den genauen Quelltext eines
Binaries. Die Änderungen im Original klären die Herkunft früherer Übernahmen
in SieEncode nicht rückwirkend. Vor Weitergabe sind eine belegte Erlaubnis
oder der geprüfte Ersatz der betroffenen Teile und eine erneute Prüfung des
konkreten Pakets erforderlich. Der Stand dieser Untersuchung enthält keinen
Port aus #481. Die übrigen Punkte in #480 werden separat verfolgt.

### Zusammenführung am 27.12.2026

Der Entwickler hat alle vier unten beschriebenen Änderungen in
[`eb690a4`](https://github.com/c3rebro/RFiDGear/commit/eb690a475e074da03da4d668ac352ecebdac5749)
zusammengeführt. Das [Bundle](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGearBundleSetup/Bundle.wxs#L12)
und der [MSI-Dialog](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGearSetup/RFiDGear_Setup_x64/LicenseAgreementDlg_HK.wxs#L21)
verweisen im Quellstand für 2.3.0.0 auf dieselbe Datei `Resources/license.rtf`.
Die Datei enthält den MIT-Text und blieb gegenüber `f70eaa9` unverändert.
Neu sind unter anderem die Erläuterungen im
[Update-Manifest](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/update.xml)
und die ergänzten [Herkunftsangaben](https://github.com/c3rebro/RFiDGear/blob/eb690a475e074da03da4d668ac352ecebdac5749/RFiDGear/Licenses/THIRD-PARTY-NOTICES.txt).

Die [geänderten Dateien](https://github.com/c3rebro/RFiDGear/compare/f70eaa9439a17c8e334dd8fee47a07a032161605...eb690a475e074da03da4d668ac352ecebdac5749)
enthalten keine neuen nativen Bibliotheken. Für die verwendeten Versionen
des Wrappers und von cppkcs11 bleiben die unten genannten Fragen offen.
Für die bisherige SieEncode.Runtime ergibt sich aus der Zusammenführung
keine Änderung. Beim tatsächlichen Installer sind die eingebetteten Texte
und ausgelieferten Dateien unabhängig von der Quellprüfung abzugleichen.

### Änderungen als Antwort auf #480

Am 27.12.2026 (MEZ) lagen vier offene Vorschläge auf Basis von `f70eaa9` vor.
Die geprüften Originalstände v2.1.1 und `f70eaa9` enthalten diese Änderungen
noch nicht. Für die [gesonderte Softwareprüfung](RFIDGEAR-KARTENFREIGABE-2026-12-27.md)
wurden die vier Vorschläge lokal kombiniert. Der Maintainer hat den Stand
in [#480](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8105908302)
zusammengefasst.

| Vorschlag | Was er ändert | Was für SieEncode zu prüfen bleibt |
| --- | --- | --- |
| [#481](https://github.com/c3rebro/RFiDGear/pull/481/files) · [cf8bbb8](https://github.com/c3rebro/RFiDGear/tree/cf8bbb800a541fb8645c984fa4e23a5d64298c03) | Überarbeitet die sieben Bausteine und die Hilfsmethode in `DialogBehavior.cs`. Ergänzt Tests und Herkunftsangaben. | Die vorhandene Runtime separat bewerten. Vor einem Wechsel den tatsächlich ausgelieferten Ersatz und die übrigen übernommenen Quellen abgleichen. |
| [#482](https://github.com/c3rebro/RFiDGear/pull/482/files) · [85c8253](https://github.com/c3rebro/RFiDGear/tree/85c8253b1055baf9958f969d93ada2756e482fbf) | Zwei README-Dateien und die Hinweise zu Drittkomponenten erklären die neu gebaute `mifareultralightcards.dll`, die Quellen des Wrappers und die PKCS-11-Header. Der Build bleibt gleich. | Der Maintainer fragt zur [Lizenz des Wrappers](https://github.com/liblogicalaccess/liblogicalaccess-swig/issues/5) nach. Bei cppkcs11 1.2 gilt `9110977` weiter als wahrscheinlich. Der Beleg zur tatsächlich gebauten Revision fehlt. |
| [#483](https://github.com/c3rebro/RFiDGear/pull/483/files) · [afa266f](https://github.com/c3rebro/RFiDGear/tree/afa266f7fc354b1fc0908d4d1ad9cd165044e3d4) | Nur `update.xml` erläutert die Abweichung zwischen MIT im Quellbaum und den beiden älteren Setup-Texten bis v2.1.1. | Den späteren Installer und die Hinweise der tatsächlich gewählten Ausgabe prüfen. Der Entwurf ersetzt keine alte Installationsdatei. |
| [#484](https://github.com/c3rebro/RFiDGear/pull/484/files) · [b86839b](https://github.com/c3rebro/RFiDGear/tree/b86839b274cd51f60af9b79167a8c122351fc88c) | Der Entwurf hebt Store und Setup gemeinsam auf 2.3.0.0 an. | Eine gemeinsame Nummer belegt weder eine Änderung der Nutzungsbedingungen noch die Freigabe zur Weitergabe. Die konkrete Ausgabe bleibt zu prüfen. |

Bei einer getrennten Installation kann SieEncode ohne Kopie der Hostdateien
mit der Bridge sprechen. Für die eigenen Pakete bleiben die darin enthaltenen
Dateien und die Herkunft des bereits übernommenen Codes maßgeblich.

### Zu klärende Herkunft

| Quelle | Konkreter Prüfbedarf |
| --- | --- |
| [MefHelper.cs](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Infrastructure/MefHelper.cs#L17-L18) | Rechtevorbehalt Computer DJ 2009, historischer [CompDJ-Vermerk 2011](https://github.com/c3rebro/RFiDGear/blob/195d71e22fab7d853d03ad62ec71dde0998996c9/PluginSystem/Properties/AssemblyInfo.cs). Die [Rückmeldung](#rückmeldung-zum-erweiterungssystem) nennt weitere betroffene Teile. Der Nutzungsnachweis bleibt offen. |
| [MVVMDialogs](https://github.com/c3rebro/RFiDGear/blob/195d71e22fab7d853d03ad62ec71dde0998996c9/MVVMDialogs/Properties/AssemblyInfo.cs) | Historischer Vermerk © 2014 Mark Feldman. Nach der [Entfernung 2022](https://github.com/c3rebro/RFiDGear/commit/0e6a800c257d6c86ee3d293aa1d4b6f648c15618) und der [Integration 2025](https://github.com/c3rebro/RFiDGear/commit/a7e203cc749133b6c8c10762fa686394a0f860ed) verbleibende Teile und deren ursprüngliche Lizenz bestimmen. |
| [DialogBehavior.cs](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/UI/MVVMDialogs/Behaviors/DialogBehavior.cs#L359) | Der Kommentar verweist auf die [Antwort von James Fraumeni von 2009](https://stackoverflow.com/questions/74616/how-to-detect-if-type-is-another-generic-type#1075059) mit Bearbeitung 2012. Relevante Revision, Schutzumfang, Namensnennung und mögliche Share-Alike-Bedingungen des konkreten Ausschnitts prüfen. [Versionsabhängige Lizenz](https://stackoverflow.com/help/licensing) |
| [ByteArray.cs](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Helpers/ByteArray.cs#L488-L500) | Der CRC-Kommentar verweist auf Erasmus MC, Marcel de Wijs und eine Bearbeitung durch Jim Blackler. Die Angabe kostenloser Nutzung lässt die Bedingungen für Bearbeitung und Weitergabe offen. |

## Abgleich am bisherigen Entwicklungspaket

Als **unveränderte Referenz** diente der frühere Kandidat `1.3.0-offline-groups.7`, kein aktueller Release. Seine Runtime-Bauidentität meldet lokale Änderungen. Dieser Stand ist daher keine reproduzierbare Freigabebasis.

| Datei | SHA-256 |
| --- | --- |
| `Studio/SieEncode.deps.json` | `93D939E56C251D64E7AA00D0A5C5A23D457D17079F2D635ACCC0F74CED6C73FD` |
| `Runtime/SieEncode.Runtime.deps.json` | `6D1FF543BE1C773B57EC84DAFA9F27E0534B6EF14A055C8C3049A418526E3A0D` |
| `Runtime/SieEncode.Runtime.dll` | `453EC36354ED7647B0846E855C259EA655FE6CDA27FC2874D7F38AA4251B9F69` |
| `Runtime/LibLogicalAccessNetCE.dll` | `336345C93B3DA61F95FB6984E10A369BBF5832959F4EB7E8227BFD969E50C397` |

- Das neue Verzeichnis [legal](../../legal/THIRD-PARTY-NOTICES.md) wurde gegen die beiden historischen Ausgabeverzeichnisse geprüft. Studio hat zwei externe Laufzeitpakete, Runtime 30. Die vier .NET-Laufzeitpakete tragen die Versionen 8.0.33 und 8.0.34. Alle 30 Dateien der übrigen 28 Pakete stimmen per SHA-256 mit den jeweiligen Paketdateien überein. Die 28 NuGet-Inhaltshashes stimmen ebenfalls mit den Paketmetadaten überein.
- Der Wrapper meldet `3.7.0+69e43b5e487d7ced57a889a3b3a0e4514ed19cd9`. Das [Paket](https://www.nuget.org/packages/LibLogicalAccessNetCE/3.7.0) verweist auf das [Hauptprojekt unter LGPL 3](https://github.com/liblogicalaccess/liblogicalaccess/blob/3.7.0/LICENSE). Der Commit ist im [Wrapper-Projekt mit Versionsangabe 3.6.0](https://github.com/liblogicalaccess/liblogicalaccess-swig/blob/69e43b5e487d7ced57a889a3b3a0e4514ed19cd9/sources/LibLogicalAccessNet/LibLogicalAccessNet.csproj) zu finden. Der [Tag 3.7.0](https://github.com/liblogicalaccess/liblogicalaccess-swig/compare/69e43b5e487d7ced57a889a3b3a0e4514ed19cd9...3.7.0) ist einen Commit weiter. Beide Stände enthalten den [LGPL-2.1-Text](https://github.com/liblogicalaccess/liblogicalaccess-swig/blob/3.7.0/LICENSE). Keiner dieser Verweise allein bestätigt den exakten Bauzustand der DLL.
- `LibLogicalAccessNetCE.Native/3.7.0.2` steht ohne Dateien im ausgewählten Ziel. Im Runtime-Verzeichnis liegt keine der 46 nativen Dateien des Windows-x64-Paketordners. Ein isoliertes .NET-8-Restore mit `UseRidGraph=true` ergab 0 native Dateien für `win-x64` und 46 für `win10-x64`. Das ist ein Risiko für den entsprechenden PC/SC-Pfad. Ob eine bestimmte Station diesen Pfad nutzt, ist offen. Die Auswahl der benötigten nativen Dateien, deren weitere Abhängigkeiten und der Readerbetrieb sind getrennt zu prüfen. Keine Binärdateien übernommen und kein Reader gestartet. [RID-Auswahl](https://learn.microsoft.com/en-us/dotnet/core/rid-catalog) · [NETSDK1206](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/netsdk1206)

### Prüfung bei Änderungen

`Test-CI.ps1` prüft den [Katalog](../../legal/components.json) und synthetische Fehlerfälle. `Build-Release.ps1` wendet [dieselbe Prüfung](../../tools/Test-DistributionNotices.ps1) vor Signatur und WiX auf die bereitgestellten Verzeichnisse an. Standalone in PowerShell mit `./tools/Test-DistributionNotices.ps1 -Studio <Studio-Ordner> -Runtime <Runtime-Ordner>`. Die neue Prüfung bestätigt die Zuordnung der Beilagen. Sie prüft keine vertraglichen Erlaubnisse, eingebetteten Ressourcen, statisch eingebundenen Bibliotheken oder jede einzelne Datei der .NET-Laufzeitpakete.

Bei einer neuen Version zuerst Herkunft, Paketinhalt, eingebettete Komponenten und Verteilbedingungen prüfen. Danach Beilagen und Katalog gemeinsam aktualisieren. Die Felder `sha512` entsprechen dem NuGet-`contentHash` in `.deps.json` mit Präfix. Unter `files` steht der SHA-256 jeder ausgewählten externen Paketdatei. Die Texte unter `components/` werden bytegenau geprüft, die obersten Textdateien mit LF-Zeilenenden. Das Fehlen von nativen LibLogicalAccess-Dateien wird sichtbar gemeldet. Eine neu hinzukommende, ungeprüfte DLL stoppt den Paketbau.

Die Komponentenhinweise stammen aus den jeweiligen NuGet-Paketen. Ergänzungen sind die Texte von [WPF](https://github.com/dotnet/wpf/blob/v8.0.34/THIRD-PARTY-NOTICES.TXT), [Windows Forms](https://github.com/dotnet/winforms/blob/v8.0.34/THIRD-PARTY-NOTICES.TXT) (jeweils identisch für 8.0.33 und 8.0.34), [Portable.BouncyCastle](https://github.com/novotnyllc/bc-csharp/blob/0f827cc3e74a8f45669fba5c525adacd6b897503/crypto/License.html), die historischen MIT-Hinweise und die genannten LGPL-/GPL-Texte. [Apache 2.0](https://www.apache.org/licenses/LICENSE-2.0) und das Pkcs11Interop-NOTICE liegen bei. Die GemBox-EULA wird über den Paketstand referenziert.

## Rückmeldung zum bisherigen Stand f70eaa9

Die folgenden Hinweise beziehen sich auf den geprüften Ausgangsstand. Der
[Entwickler](https://github.com/c3rebro/RFiDGear/issues/480#issuecomment-8103055503)
hat die Angaben zu cppkcs11 und der geänderten nativen DLL in #482 ergänzt.
Für das ausgelieferte Paket bleibt die Herkunft der konkreten Binärdatei
zu belegen.

- Im [README](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/README.md#third-party-components) steht noch, LibLogicalAccess werde unverändert verwendet. Die [ausführlichen Hinweise](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Licenses/THIRD-PARTY-NOTICES.txt#L26-L52) dokumentieren die ausgetauschte native DLL. Die Kurzfassung sollte diese Ausnahme ebenfalls nennen.
- Im [Abschnitt zu cppkcs11](https://github.com/c3rebro/RFiDGear/blob/f70eaa9439a17c8e334dd8fee47a07a032161605/RFiDGear/Licenses/THIRD-PARTY-NOTICES.txt#L68-L76) fehlt ein Lizenznachweis. [LibLogicalAccess 3.7.0](https://github.com/liblogicalaccess/liblogicalaccess/blob/3.7.0/conanfile.py) nennt Version 1.2. Ein [1.2-Rezept](https://github.com/liblogicalaccess/cppkcs11/blob/9110977989d52cf27dfeaf435ebf5bed432c9d7c/conanfile.py) hat ein leeres Lizenzfeld, im selben Stand liegt jedoch [LICENSE.LGPL.txt](https://github.com/liblogicalaccess/cppkcs11/blob/9110977989d52cf27dfeaf435ebf5bed432c9d7c/LICENSE.LGPL.txt). Bitte den tatsächlich verwendeten Commit und die mitgelieferten Header prüfen. Das [spätere Rezept 1.4](https://github.com/liblogicalaccess/cppkcs11/blob/72414df62dcf300e738893c9f462ea133b901790/conanfile.py) nennt zusätzlich eine RSA-PKCS11-Bedingung. Daraus allein folgt keine rückwirkende Zuordnung zu 1.2.
- Für die oben aufgeführten Quellteile und den Wrapper wäre ein Link auf die ursprünglichen Nutzungsbedingungen und die genaue Build-Herkunft hilfreich. Dies ist eine Bitte um Nachweise, keine Feststellung eines Lizenzverstoßes.
