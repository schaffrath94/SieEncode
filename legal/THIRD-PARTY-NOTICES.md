# SieEncode – Lizenz- und Herkunftshinweise

SieEncode ist eine unabhängige Entwicklung. Teile der Ausführungsumgebung
beruhen auf [RFiDGear](https://github.com/c3rebro/RFiDGear) von Steven Hansen.
Für dessen unter MIT veröffentlichten Code gilt die
[MIT-Lizenz, Copyright (c) 2018 Steven](RFiDGear-MIT-LICENSE.txt).
Die historischen Hinweise von [Steven](components/RFiDGear-2016-Steven-MIT.txt)
und [c3rebro](components/RFiDGear-2016-c3rebro-MIT.txt) aus 2016 liegen ebenfalls bei.

Die Lizenz gilt nur für die entsprechend veröffentlichten Teile. Für die eigenen
SieEncode-Beiträge gilt der [Lizenzstatus des Projekts](../LICENSE.md).
SieEncode ist keine offizielle Ausgabe von RFiDGear. Das Paket enthält weder
eine Berechtigung für die Microsoft-Store-Ausgabe noch eine Lizenz für private
Erweiterungen.

## So lässt sich eine Datei zuordnen

Das aktuelle Studio-Paket enthält weder die Anwendung RFiDGear noch
SieEncode.Runtime. Die Studio-Bibliothek `RFiDGear.Builder.Runtime.dll` ist der
Adapter zur getrennten Anwendung. Für RFiDGear gelten die Hinweise der jeweiligen
separaten Installation.

Die Tabelle umfasst auch historische Paketstände für Windows x64. Welche davon
eine konkrete Installation verwendet, zeigt `SieEncode.deps.json` in Studio.
Bei früheren Paketen mit eigener Runtime kommt `SieEncode.Runtime.deps.json`
hinzu. Maßgeblich sind die Dateien des
ausgewählten Laufzeitziels. Der [Katalog](components.json) ordnet jeder
Paketversion ihre Textdateien zu. Identische Hinweise sind einmal enthalten.

| Paket und Version | Bedingungen und Hinweise |
| --- | --- |
| Microsoft.NETCore.App.Runtime.win-x64/8.0.33, Microsoft.NETCore.App.Runtime.win-x64/8.0.34 | [MIT](components/DotNet.txt), [Hinweise .NET 8](components/DotNet-8-Notices.txt) |
| Microsoft.WindowsDesktop.App.Runtime.win-x64/8.0.33, Microsoft.WindowsDesktop.App.Runtime.win-x64/8.0.34 | [MIT](components/DotNet-Desktop.txt), [WPF](components/DotNet-WPF-Notices.txt), [Windows Forms](components/DotNet-WinForms-Notices.txt) |
| Microsoft.Bcl.AsyncInterfaces/10.0.1, Microsoft.Win32.SystemEvents/10.0.1, System.ComponentModel.Composition/10.0.1, System.Diagnostics.DiagnosticSource/10.0.1 | [MIT](components/DotNet-Desktop.txt), [Hinweise](components/DotNet-10-Notices.txt) |
| Microsoft.Extensions.DependencyInjection/10.0.1, Microsoft.Extensions.DependencyInjection.Abstractions/10.0.1, Microsoft.Extensions.Logging/10.0.1, Microsoft.Extensions.Logging.Abstractions/10.0.1, Microsoft.Extensions.Options/10.0.1, Microsoft.Extensions.Primitives/10.0.1 | [MIT](components/DotNet-Desktop.txt), [Hinweise](components/DotNet-10-Notices.txt) |
| System.Drawing.Common/10.0.1 | [MIT](components/DotNet-Desktop.txt), [Hinweise](components/System.Drawing-Notices.txt) |
| System.IO.Ports/8.0.0 | [MIT](components/DotNet.txt), [Hinweise](components/System.IO.Ports-Notices.txt) |
| System.Runtime.WindowsRuntime/4.7.0, System.Runtime.WindowsRuntime.UI.Xaml/4.7.0 | [MIT](components/DotNet.txt), [Hinweise](components/System.Runtime.WindowsRuntime-Notices.txt) |
| CommunityToolkit.Mvvm/8.4.0 | [MIT](components/CommunityToolkit.txt), [Hinweise](components/CommunityToolkit-Notices.txt) |
| Elatec.NET/0.6.3 | [MIT, Copyright (c) 2022 Steven](components/Elatec.NET.txt) |
| Newtonsoft.Json/13.0.4 | [MIT, James Newton-King](components/Newtonsoft.Json.txt) |
| BouncyCastle.Cryptography/2.4.0 | [Lizenz der Legion of the Bouncy Castle Inc.](components/BouncyCastle.txt) |
| Portable.BouncyCastle/1.9.0 | [Bouncy Castle](components/Portable.BouncyCastle.txt), [Apache 2.0](components/Apache-2.0.txt) für die BZIP2-Anteile |
| Pkcs11Interop/5.1.1 | [Apache 2.0](components/Apache-2.0.txt), [NOTICE des Pkcs11Interop-Projekts](components/Pkcs11Interop-Notice.txt) |
| Serilog/4.3.0, Serilog.Sinks.File/7.0.0 | Copyright © Serilog Contributors, [Apache 2.0](components/Apache-2.0.txt) |
| SkiaSharp/2.88.9, SkiaSharp.NativeAssets.Win32/2.88.9, HarfBuzzSharp/7.3.0.3, HarfBuzzSharp.NativeAssets.Win32/7.3.0.3 | [MIT](components/SkiaSharp-HarfBuzzSharp.txt), [weitere Lizenzen und Hinweise](components/SkiaSharp-HarfBuzzSharp-Notices.txt) |
| GemBox.Pdf/2025.12.101 | Copyright © GemBox Ltd., [GemBox EULA](https://www.gemboxsoftware.com/EULA.pdf), Free-Limited-Modus |
| LibLogicalAccessNetCE/3.7.0 | Copyright (C) LibLogicalAccess 2026 laut Paket. Siehe die gesonderten Angaben zum Wrapper. |

### GemBox.Pdf

Für diese proprietäre Komponente sind die Bedingungen des konkreten
[NuGet-Pakets](https://www.nuget.org/packages/GemBox.Pdf/2025.12.101)
maßgeblich (`licenses/EULA.txt`). Die darin genannten Drittanbietertexte liegen bei.
Sie betreffen [Clipper2](components/GemBox-Clipper2.txt), [CSJ2K](components/GemBox-CSJ2K.txt),
[Curves](components/GemBox-Curves.txt), [JBig2Decoder.NET](components/GemBox-JBig2Decoder.NET.txt)
sowie [SixLabors.Fonts, ImageSharp und ImageSharp.Drawing](components/GemBox-SixLabors.txt).

### LibLogicalAccess

Die eigenständige Datei `LibLogicalAccessNetCE.dll` ist der verwaltete Wrapper.
Im [Wrapper-Quellprojekt](https://github.com/liblogicalaccess/liblogicalaccess-swig/tree/3.7.0)
liegt die [LGPL 2.1](components/LibLogicalAccessNet-LGPL-2.1.txt).
Die [Paketmetadaten](https://www.nuget.org/packages/LibLogicalAccessNetCE/3.7.0)
verweisen auf das [Hauptprojekt](https://github.com/liblogicalaccess/liblogicalaccess/tree/3.7.0)
mit [LGPL 3.0](LGPL-3.0.txt) und [GPL 3.0](GPL-3.0.txt).
Die Bedingungen für Änderung, Austausch und Fehlersuche nach der jeweils
anwendbaren Lizenz bleiben unberührt. Die verschiedenen Herkunftsangaben
und die Bereitstellung des passenden Quellstands sind vor Weitergabe zu klären.
Die Verweise allein belegen keinen vollständigen Quellnachweis.

### Weitere Herkunftshinweise aus dem RFiDGear-Quelltext

- MEF-Hilfsklasse aus `MefHelper.cs`, Copyright (c) 2009 Computer DJ. All rights reserved.
  Das frühere Projekt nennt zusätzlich CompDJ, 2011.
- Dialogkomponenten aus MVVMDialogs, historischer Hinweis © 2014 Mark Feldman.
  `DialogBehavior.cs` verweist auf [James Fraumenis Beitrag](https://stackoverflow.com/a/1075059)
  zu einer Lösung von Konrad Rudolph, später bearbeitet von Konrad Rudolph.
  Der integrierte Code wurde an den Dialog angepasst. Die
  [Stack-Overflow-Lizenz hängt vom Beitragsstand ab](https://stackoverflow.com/help/licensing).
  Für 2009 und 2012 sind [CC BY-SA 2.5](https://creativecommons.org/licenses/by-sa/2.5/)
  bzw. [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) zu prüfen.
- CRC-Teil in `ByteArray.cs`, Copyright (c) 2003 Thoraxcentrum, Erasmus MC,
  The Netherlands. Marcel de Wijs, u. a. mit Stefan Nelwan, Bearbeitung
  durch Jim Blackler laut Quellkommentar.

Diese Herkunftsangaben sind keine zusätzlichen Rechteerklärungen. Offene
Fragen und der geprüfte Stand stehen im [Prüfbericht](../docs/design/RFIDGEAR-RECHTE-2026-12-26.md).
