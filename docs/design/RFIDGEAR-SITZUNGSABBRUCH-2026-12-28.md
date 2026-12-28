# Abbruch einer vorbereiteten Kodiersitzung

Stand vom 28.12.2026 auf `codex/offline-vault-groups`.
Geprüft wurde die Vorbereitung im Studio und im isolierten Testclient.
Die installierte RFiDGear-Anwendung hat keine Schlüssel oder Kartenaufträge
erhalten. Alle Tests verwendeten synthetische Projekte.

## Was bei einem Abbruch passieren muss

| Zeitpunkt | Erwartetes Verhalten |
| --- | --- |
| Vor der ersten Nutzdatendatei | Studio kennzeichnet den Datensatz als gesperrt. Bis zum Abschluss können sich Daten im Ausgabeordner befinden. |
| Nach dem Schreiben | Studio vergleicht alle Nutzdaten mit den vorbereiteten Werten. Erst nach den Begleitdateien und der erneuten Sitzungsprüfung darf der Status auf `Prepared` wechseln. |
| Bei einer fehlgeschlagenen Vorbereitung | Studio entfernt die vorbereiteten Nutzdatendateien, soweit möglich. Es gibt keine gültige Sitzung zurück. |
| Vor dem Verwerfen | Die laufende Vorbereitung und ihre Kopien verlieren die Freigabe. Die Dateinamen stammen aus der ursprünglichen Vorbereitung. |
| Datei noch geöffnet | Kann die Datei nicht entfernt werden, bleibt die Bereinigung unbestätigt. Ist die Statusdatei selbst gesperrt, kann sie noch den alten Zustand zeigen. Die laufende Sitzung verweigert die weitere Nutzung trotzdem. |
| Nach dem Schließen des fremden Dateizugriffs | Die Bereinigung mit derselben Projektsperre kann erneut versucht werden. Für weitere Aufträge ist eine neue Vorbereitung erforderlich. |

Der Status `NotPrepared` mit `ContainsCardData=true` bedeutet, dass noch
Daten vorhanden sein können. `false` bezieht sich nur auf die erwarteten
Nutzdatendateien. Der Status bestätigt weder die Löschung aller Projekt-
oder Berichtsdaten noch eine Änderung an einer Karte. Ein Abbruch nimmt
keine schon ausgeführte Kartenaktion zurück. Keinen Schreibauftrag
automatisch wiederholen.

## Reproduzierte Fehler und Korrekturen

1. [Bindung an die Projektsperre](https://github.com/schaffrath94/SieEncode/commit/ed951cacf912e02f17c33ded04704eb258a02156).
   Zwei gleichzeitig vorbereitete Testprojekte zeigten, dass eine
   ausgetauschte Sperre oder Projektdefinition akzeptiert wurde. Bei einem
   nachträglich bearbeiteten Ziel löschte die Bereinigung eine fremde
   Testdatei und ließ die vorbereitete liegen. Jetzt gilt die ursprüngliche
   Sperre. Geänderte Zuordnungen, unbekannte Versionen, doppelte Felder
   und fehlende Ausgabelisten sperren den Datensatz.
2. [Unterbrechung und Bereinigung](https://github.com/schaffrath94/SieEncode/commit/1bac3e424875535f10a1ee1add66068a678ea2ac).
   Ein absichtlich blockierter Abschluss hinterließ eine Nutzdatendatei.
   Bei einer offenen Datei konnte der vorige Zustand noch als bereit
   gelten. Die Prüfung deckt den Fehler nach der Dateierstellung, je eine
   Windows-Sperre der Status- und Nutzdatendatei, das erneute Bereinigen
   und die anschließende neue Vorbereitung ab.
3. [Prüfung vor der Auskunft](https://github.com/schaffrath94/SieEncode/commit/5d093486a71347104f9e31feeeafcfd130499a1a).
   Im Fall `flow-cancel` hält der Testclient die Eingaben noch zum Lesen
   geöffnet, während der Datensatz bei der Schlüsselanfrage verworfen wird.
   Der Client verlangt weiterhin lesbare Eingaben, den gesperrten Status
   und eine abgelehnte Auskunft. Der simulierte Reader darf keine Nutzdaten
   schreiben und keine Schlüssel ändern. Die Prüfung zählt die Starts,
   die angebundenen Lesevorgänge und die Auftragsbelege.

4. [Kurzzeitige Windows-Dateisperre](https://github.com/schaffrath94/SieEncode/commit/7cc9d975034b0143b8eebb71346eeb5e37c26265).
   Im Gesamtlauf unter `5d09348` scheiterte das Umbenennen der
   temporären Statusdatei mit „Zugriff verweigert“, obwohl der Test seine
   absichtliche Sperre bereits aufgehoben hatte. Der sperrende Prozess ist
   unbekannt. Von 125 Studio-Tests bestanden 124. Derselbe Test bestand
   danach mit unveränderten Binärdateien im selben temporären Verzeichnis.
   Das Ergebnis dieses Einzeltests ersetzt den fehlgeschlagenen Lauf nicht.

Nur beim Setzen von `NotPrepared` ohne Vorbereitungszeit darf Studio
das Umbenennen unter Windows bei einer Freigabeverletzung oder
verweigertem Zugriff noch zweimal versuchen. Es wartet zunächst 50 und
dann 150 Millisekunden. Vor jedem Versuch müssen sowohl der vorherige
Zustand der Zieldatei als auch der Inhalt der temporären Datei mit dem
erwarteten Stand übereinstimmen. Zum Vergleich dienen Existenz und
SHA-256. Die Projektsperre bleibt notwendig. Die Prüfung ersetzt keine
Zugriffskontrolle für den Ordner.

Die drei gezielten Studio-Tests bestanden. Sie prüfen unter anderem eine
bestehenbleibende und eine aufgehobene Dateisperre sowie eine Änderung
an Quelle oder Ziel zwischen zwei Versuchen. Ein Wechsel zu `Prepared`
wird nie wiederholt. Dasselbe gilt für Kartenbefehle.

## Ergebnisse auf Windows x64

Die [Testanleitung](../AUTOMATISCHE-PRUEFUNGEN.md#originales-rfidgear-im-isolierten-softwaretest)
beschreibt die Aufrufe. Die vier überprüften Originalbibliotheken kommen
aus dem [Setup 2.3.0 x64](RFIDGEAR-230-2026-12-28.md). Alle Abläufe mit
Reader verwenden den simulierten Reader im Testprozess.

| Prüfung | [5d09348](https://github.com/schaffrath94/SieEncode/commit/5d093486a71347104f9e31feeeafcfd130499a1a) | [7cc9d97](https://github.com/schaffrath94/SieEncode/commit/7cc9d975034b0143b8eebb71346eeb5e37c26265) |
| --- | --- | --- |
| Studio in `Test-CI.ps1` | 124/125, Abbruch beim Sperrstatus | 126/126, darunter 34 zur Originalschnittstelle |
| Schnittstelle | 115/115 im Gesamtlauf | 30/30 mit `-CodingFlowOnly` |
| Erweiterungen und Oberfläche | 45/45 | nicht erneut ausgeführt |
| Reader und Dateiprüfung | 199/199 | nicht erneut ausgeführt |

Der Gesamtlauf zur Schnittstelle enthält 85 weitere Prüfungen. In beiden
Läufen wurden die vier Originalbibliotheken sowie die [29 Kodierfälle](RFIDGEAR-KODIERLAEUFE-2026-12-28.md#prüfmatrix-für-die-drei-kartenstände)
geprüft. Sechs Abläufe mussten vollständig gelingen und 23 am vorgesehenen
Punkt stoppen. Die Ergebnisdateien enthalten keine übersprungenen Tests.
Der Build der Originaltests meldete jeweils 134 Warnungen.

Im vollständigen Studio-Lauf unter `7cc9d97` waren alle Builds ohne Warnungen.
Die CLI-Prüfung deckte sieben Archive, vier erfolgreiche Builds und drei
Ablehnungen ab. Das Bibliothekslabor durchlief 13 Phasen unter einem
Windows-Konto. Die lokale HTTPS-Prüfung umfasste auch Wiederanlauf,
Wiederherstellung und erneute Verbindung.

## SHA-256 der lokalen Testläufe

Die Prüfsummen gelten für diese Builds und diese Ergebnisdateien. Die
Protokolle bleiben lokal. Bei einem neuen Durchlauf ändern sich unter
anderem die Laufzeiten. Die Prüfsummen sind keine Freigabe für ein MSI.

| Datei | 5d09348 | 7cc9d97 |
| --- | --- | --- |
| Studio-Testclient | `2D34808D468DD664292CB4A68F1B5C50C6E2441C9DB45E65399B98F0A143DE20` | `60B035C8D64405E471605B7297B38C11CC271980979AA6B913C5323AF2BBE584` |
| Core | `F5560C6836C569E1284A09FFCA32AA58788B1E637B97F6BF2F3ED4C72838FDC9` | `B043F3190D4D7AB55A74BE3F0733589D0E32DB39F5DC25D159906115E58DB202` |
| RfPrj | `AB7F0F479952748CC9BA7FC2B8C02EB1CBBF1335774A1CEA162B044530AF212C` | `F603E33479CA201532E9A99EFDD0EA7FC761FBD813B7DDE030497C85F19C0083` |
| Runtime | `C455BCD89326C1FE09498E6FFD336D70A93551414800F9F48A4BAAEBC46DB446` | `A626F3D58D48154F6B222DC581F39C0E79C0D34583BF38C1F5F10BEDD72D9667` |
| RFiDGear.dll | `384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE` | `384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE` |
| interop.trx | `ED8FC53C7DA402CF072D0832B72BD97B558B94A9FB61947DF847F10E290EB696` | `BC2DE13C8EACBA58FB332B9537B1B3C2A6DC7A188564FF3AD607FEA7F029A0EE` |
| extensions.trx | `6725C19344A1E8AC60543363549D5CB6D69CA16C49CAB041FC45AB95FD1173F4` | – |
| readers.trx | `26143EA549EE4F682B509715AF3E24C81233B3CCBFBEEB06B586F76A7C572A71` | – |

SHA-256 des vollständigen lokalen Studio-Protokolls zu `7cc9d97` ist
`08EC79DF4A85DE09BC81A0B467D3704594BF9CE9A2E56E1DC86F5565283A4AF9`.

Die [offenen Nachweise für den Kartenbetrieb](FREIGABE-KARTENBETRIEB-1.0.md)
bleiben erforderlich. Weder der Zugriff mit einem zweiten Windows-Konto
noch SieTask, eine physische Kartenentnahme oder eine reale Kodierung
wurden durch diese Tests belegt.
