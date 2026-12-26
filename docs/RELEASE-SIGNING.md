# Release-Signierung

Ein extern verteiltes Produktionspaket darf nur mit gültiger Authenticode-Signatur
freigegeben werden. Ein ausschließlich intern eingesetztes Release darf die fehlende
Signatur ausdrücklich als akzeptierte interne Grenze dokumentieren. Der Build signiert Studio-EXE, Runtime-EXE und MSI mit
SHA-256 und prüft jede Signatur unmittelbar.

Die [Eingangsprüfung](design/ABNAHME-LOKAL-2026-12-26.md#installer-vorbereiten)
kann vorab ohne Signierung und Paketbau ausgeführt werden. Im folgenden
Beispiel alle Platzhalter vor dem echten Paketbau ersetzen.

```powershell
.\Build-Release.ps1 `
  -RuntimeSource '<PFAD-ZUR-ABGENOMMENEN-RUNTIME>' `
  -PackageVersion '<FREIGEGEBENE-PAKETVERSION>' `
  -MsiProductVersion '<NUMERISCHE-MSI-VERSION>' `
  -WixBin '<PFAD-ZU-WIX-3-BIN>' `
  -RequireSignature `
  -CodeSigningCertificateThumbprint '<THUMBPRINT>' `
  -TimestampUrl 'http://timestamp.digicert.com'
```

`RuntimeSource` ist absichtlich verpflichtend. Der Releasebau prüft EXE und DLL
gegen `BUILD-IDENTITY.json`. Lokale Änderungen oder übersprungene Tests beim
Runtime-Build lösen eine Warnung aus. Ein gültiger Hash ersetzt keinen
Testnachweis. Vor Weitergabe einen sauberen, getesteten Stand belegen.
Ein interner Hardware-Abnahmekandidat wird ausschließlich mit
`-AcceptanceCandidateRuntime` gebaut. Diese Freischaltung ist in normalen
Builds nicht enthalten.

Ohne Thumbprint entsteht ausschließlich ein ausdrücklich als unsigniert
gekennzeichnetes internes Paket. `artifacts/package/SIGNING.json`
enthält den maschinenlesbaren Status. `-RequireSignature` verhindert in diesem
Fall fail-closed die Paketerzeugung.

Der Zertifikats-Private-Key und seine PIN gehören nicht in Repository,
Projektdefinition, Vault, Buildskript oder CI-Log. Der Thumbprint ist kein
Geheimnis; das Zertifikat muss im Windows-Zertifikatsspeicher des ausführenden
Kontos verfügbar sein.
