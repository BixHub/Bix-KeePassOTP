# Dependency notices

Format references only, not linked libraries: [Aegis vault](https://github.com/beemdevelopment/Aegis/blob/master/docs/vault.md) and [2FAS Android backup schema](https://github.com/twofas/2fas-android/blob/master/data/services/src/main/java/com/twofasapp/data/services/domain/BackupContent.kt). Import reads a limited plaintext subset; neither app is required.

The plugin is GPL-3.0-or-later. KeePass itself is not included in the release. [KeePass 2.61](https://keepass.info/) is the build/test reference (official portable archive). This project is independent of KeePass, Google and storage providers.

## Distributed without modification

- [ZXing.Net 0.16.11](https://github.com/micjahn/ZXing.Net) — Apache-2.0, [license](third-party/ZXing-Apache-2.txt). QR decoding and rendering. NuGet `lib/net48/zxing.dll`.
- [AForge.NET 2.2.5](https://github.com/andrewkirillov/AForge.NET/tree/38c64fe217b9550223d52b01fa467fc96a872490) — AForge, AForge.Video and AForge.Video.DirectShow, LGPL v3. DirectShow webcam capture. Legacy dependencies; no FFMPEG component. The separate assemblies can be replaced with compatible builds. Reverse engineering for debugging such changes is permitted. [Copyright](third-party/AForge-Copyright.txt), [license notice](third-party/AForge-License.txt), [LGPL](third-party/AForge-lgpl-3.0.txt), [GPL](third-party/AForge-gpl-3.0.txt) and [component sources](third-party/AForge-2.2.5-source.zip) are included.

## Build and verification only

Microsoft .NET Framework 4.8 reference assemblies, Roslyn compiler toolset, Mono.Cecil and KeePass are not installed with the plugin. Exact upstream downloads and SHA-256 values are in [dependencies.json](dependencies.json). The compiler and dependencies are restored by the build tool only, never by the plugin.
