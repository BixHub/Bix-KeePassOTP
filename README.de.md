# KeePassOtpBridge · 2.1.0

Übernimm TOTP-Konten in **bestehende KeePass-Einträge**. Die Bridge vergleicht die Quelle mit deinem Tresor. Du entscheidest pro Konto. Nach dem Speichern bleiben die nativen OTP-Felder auch ohne das Plugin nutzbar.

[English](README.md) · [Sicherheit und Wiederherstellung](SECURITY.md) · [Build](BUILD.md)

![Zuordnung mit erfundenen Testkonten](docs/images/mapping-de.png)

## Installation unter Windows

[Windows-ZIP und Prüfsummen herunterladen](https://github.com/BixHub/KeePassOtpBridge/releases/tag/v2.1.0)

Ziel: **KeePass 2.61 und .NET Framework 4.8**. Die Oberfläche folgt der Windows-Anzeigesprache (Deutsch, sonst Englisch). Kein Plugin für KeePassXC oder Android. Die DLLs sind nicht signiert und laufen mit den Rechten von KeePass. Erst in einer separaten Testinstallation mit künstlichen Einträgen ausprobieren. Eine unabhängige Sicherung und Wiederherstellungscodes getrennt aufbewahren.

1. Vergleiche in PowerShell `Get-FileHash .\KeePassOtpBridge-2.1.0-Windows.zip` mit `SHA256SUMS.txt`. Eine Prüfsumme belegt nicht die Herkunft. Entpacke die ZIP außerhalb von KeePass.
2. Öffne über **Extras → Plugins** den Plugin-Ordner. Speichere und schließe KeePass. Verschiebe beim Update den bisherigen OtpBridge-Ordner aus dem Plugin-Verzeichnis heraus.
3. Kopiere den Ordner **OtpBridge** mit allen fünf DLLs in den Plugin-Ordner. Starte KeePass und prüfe unter **Extras → Plugins**, ob die Bridge geladen ist. Zum Entfernen bei geschlossenem KeePass nur diesen Ordner herausnehmen.

## Extras → OTP Bridge

**2FA importieren**

1. Öffne eine gespeicherte KDBX. Beende Bildschirmfreigaben. Wähle in Google Authenticator **Konten übertragen → Konten exportieren** oder nutze den Einrichtungs-QR eines einzelnen Dienstes. Behalte die Originale.
2. Scanne jede Seite einmal per Kamera, markiere einen sichtbaren Bildschirmbereich auf einem Monitor oder öffne bzw. ziehe eine PNG-/JPEG-Datei ins Fenster. Alternativ kannst du einen Base32-Schlüssel verdeckt eingeben oder einen unterstützten Export laden. Erst vollständige Übertragungen lassen sich übernehmen.
3. Prüfe Dienst, Login und Ziel. Nutze bei Bedarf die Suche nach Ordner, Titel, Login oder Host. Du kannst einen Eintrag neu anlegen. Ein Vorschlag ist keine Freigabe: Hake nur die gewünschten Zeilen an. Vorhandene OTP-Konfigurationen werden nicht überschrieben.
4. Prüfe die Schlussansicht und bestätige oder verwirf. Die Bridge erstellt und prüft vor der Änderung eine verschlüsselte Kopie der gespeicherten KDBX. Passwörter bleiben unverändert. **Erst Strg+S in KeePass speichert die Änderungen.**

**Übernahme prüfen** – Öffne die gespeicherte KDBX erneut und lies dieselbe Quelle nochmals ein. Der Abgleich vergleicht Schlüssel und Parameter lokal, ohne zu schreiben. Er ersetzt weder die Prüfung des Zielkontos noch den Anmeldetest beim Dienst.

**OTP-Bestand durchsuchen** – Finde Einträge, doppelte Schlüssel, Altformate und unklare Konfigurationen. Der Test der nativen Codeerzeugung in KeePass bestätigt keine Android-Kompatibilität.

**Altformate migrieren** – Wähle nur eindeutig erkannte Einträge. Nach Bestätigung ersetzt die Bridge die angezeigten alten OTP-Felder durch native Felder im selben Eintrag. Vorherige Werte können im Eintragsverlauf verbleiben. Das alte Plugin erkennt die neuen Felder eventuell nicht. Prüfe die Codes vor dem Wechsel.

## Unterstützte Daten

- TOTP mit 6–8 Stellen, 5–300 Sekunden und SHA-1/256/512. Kein HOTP, Steam, Sammelexport oder Entschlüsseln von Sicherungen.
- Unverschlüsselte Aegis-Exporte (Vault 1, Inhalt 3) und 2FAS (Schema 4) mit unterstützten TOTP-Konten und Login, bis 4 MiB und 256 Konten. Bei nicht unterstützten Konten wird die gesamte Datei abgewiesen. Solche Dateien enthalten dauerhafte Schlüssel. Nur vertrauenswürdige lokale, nicht synchronisierte Dateien nutzen. Die Bridge löscht sie nicht.
- Altformate: `otp` mit TOTP-URI (KeePassXC bzw. KeePassOTP) oder KeeOtp/KeeOtp2-Parametern; KeeTrayTOTP mit `TOTP Seed` und optional `TOTP Settings` als `Intervall;Stellen`. Keine gemischten Konfigurationen oder externen OTP-Tresore.
- KDBX auf verfügbaren Fest- oder Wechsellaufwerken. Keine Netzlaufwerke, UNC-Pfade oder Reparse Points. Bilder und Klartextexporte nur von Festlaufwerken. Dort liegt die verschlüsselte KDBX-Sicherung neben der Datenbank, bei Wechsellaufwerken auf diesem PC unter `%LOCALAPPDATA%\OtpBridge\Backups`. Nicht parallel bearbeiten. Vorher und nachher die Synchronisation abwarten. Laufwerk bis zum Speichern verbunden lassen.

## Im Alltag

Unter **Ansicht → Spalten konfigurieren → 2FA** aktivierst du Code und Restzeit. Ein Doppelklick kopiert den aktuellen Code. Optional wartet **Einstellungen → Smart Copy** bei weniger als fünf Sekunden auf den nächsten Code. Ein Fensterwechsel bricht das Warten ab. Der separat freizugebende Einrichtungs-QR im Kontextmenü enthält den dauerhaften Schlüssel. Das andere Gerät erhält dieselbe Registrierung, keinen unabhängig widerrufbaren Faktor. Passwort und zweiter Faktor im selben Tresor erhöhen die Folgen eines unbefugten Zugriffs.
