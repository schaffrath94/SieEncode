# Release-Signierung

Ein extern verteiltes Produktionspaket darf nur mit gültiger Authenticode-Signatur
freigegeben werden. Ein ausschließlich intern eingesetztes Release darf die fehlende
Signatur ausdrücklich als akzeptierte interne Grenze dokumentieren. Der Build signiert Studio-EXE und MSI mit
SHA-256 und prüft jede Signatur unmittelbar.

Die [Eingangsprüfung](design/RFIDGEAR-UMSTELLUNG-2026-12-27.md#installer)
kann vorab ohne Signierung und Paketbau ausgeführt werden. Im folgenden
Beispiel alle Platzhalter vor dem echten Paketbau ersetzen.

```powershell
.\Build-Release.ps1 `
  -PackageVersion '<FREIGEGEBENE-PAKETVERSION>' `
  -MsiProductVersion '<NUMERISCHE-MSI-VERSION>' `
  -WixBin '<PFAD-ZU-WIX-3-BIN>' `
  -RequireSignature `
  -CodeSigningCertificateThumbprint '<THUMBPRINT>' `
  -TimestampUrl 'http://timestamp.digicert.com'
```

RFiDGear wird separat installiert. Der Studio-Build verändert und signiert
keine Datei dieser Installation. Die alten Parameter `-RuntimeSource` und
`-AcceptanceCandidateRuntime` sind gesperrt. Die Paketprüfung ersetzt
weder eine Prüfung der Weitergaberechte noch die Abnahme der Zielversion.

Ohne Thumbprint entsteht ausschließlich ein ausdrücklich als unsigniert
gekennzeichnetes internes Paket. `artifacts/package/SIGNING.json`
enthält den maschinenlesbaren Status. `-RequireSignature` verhindert in diesem
Fall fail-closed die Paketerzeugung.

Der Zertifikats-Private-Key und seine PIN gehören nicht in Repository,
Projektdefinition, Vault, Buildskript oder CI-Log. Der Thumbprint ist kein
Geheimnis; das Zertifikat muss im Windows-Zertifikatsspeicher des ausführenden
Kontos verfügbar sein.
