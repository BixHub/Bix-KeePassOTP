# KeePassOtpBridge

Übernimm zeitbasierte Codes aus Google Authenticator direkt in deine **vorhandenen KeePass-Einträge**. Du prüfst die Zuordnung und entscheidest pro Konto. Nach dem Speichern bleiben die nativen OTP-Felder auch ohne das Plugin nutzbar.

[English](README.md) · [Download 2.0.0](https://github.com/BixHub/KeePassOtpBridge/releases/tag/v2.0.0) · [Sicherheit](SECURITY.md) · [Build](BUILD.md)

![Zuordnung mit erfundenen Testkonten](docs/images/mapping-de.png)

## Installation und Update

Für **KeePass 2.61 unter Windows mit .NET Framework 4.8**. Kein Plugin für KeePassXC oder Android. Die Oberfläche folgt der Windows-Anzeigesprache (Deutsch, sonst Englisch). Die DLLs sind nicht signiert und laufen mit den Rechten von KeePass. Halte unabhängig vom Plugin eine Sicherung bereit.

1. Lade `KeePassOtpBridge-2.0.0-Windows.zip` unter Releases herunter. Vergleiche in PowerShell `Get-FileHash .\KeePassOtpBridge-2.0.0-Windows.zip` mit `SHA256SUMS.txt`.
2. Öffne in KeePass über **Extras → Plugins** den Plugin-Ordner. Speichere und schließe KeePass. Entpacke die ZIP separat. Verschiebe beim Update den alten OtpBridge-Ordner zuerst aus dem Plugin-Verzeichnis heraus.
3. Kopiere den kompletten Ordner **OtpBridge** mit allen fünf DLLs in den Plugin-Ordner. Starte KeePass und prüfe unter Extras → Plugins, ob OTP Bridge geladen ist. Zum Entfernen bei geschlossenem KeePass nur diesen Plugin-Ordner entfernen.

## Übernahme

1. Öffne eine gespeicherte KDBX. In Google Authenticator: **Konten übertragen → Konten exportieren**. Originale behalten. Bildschirmfreigabe vorher beenden. Für eine Neuregistrierung geht auch der einzelne TOTP-QR des Dienstes.
2. In KeePass: **Extras → OTP Bridge**. Jede Seite einmal vor die Kamera halten oder einzeln als lokales PNG/JPEG öffnen. Nur vertrauenswürdige Bilder aus nicht synchronisierten Ordnern verwenden. Das Plugin löscht die Dateien nicht.
3. Prüfe Dienst, Benutzername und Ziel. Nutze bei Bedarf die Ordner- und Eintragssuche. Hake nur die gewünschten Zeilen an. Ein Vorschlag allein ist keine Freigabe. Ein neuer Eintrag ist ebenfalls möglich.
4. Prüfe die Schlussansicht und bestätige oder verwirf. Vor Änderungen prüft das Plugin eine verschlüsselte Kopie der gespeicherten Datenbank. Bestehende Passwörter bleiben unverändert. **Erst Strg+S in KeePass speichert die Änderungen.** Vergleiche anschließend Codes mit dem Original.

Bei lokalen Festplatten liegt die Sicherung neben der KDBX. Für ein als Wechsellaufwerk erkanntes pCloud Drive (exFAT) liegt sie unter `%LOCALAPPDATA%\OtpBridge\Backups`. Warte vor und nach Änderungen auf den Sync. Nicht parallel bearbeiten. Laufwerksname und Format sind kein Identitäts- oder Synchronisierungsnachweis. Zur Wiederherstellung eine Kopie der Sicherung separat öffnen, nicht blind die aktuelle Datei ersetzen.

## Im Alltag

Unter **Ansicht → Spalten konfigurieren → 2FA** kannst du die Live-Spalte aktivieren. Doppelklick kopiert einen frischen Code. Das Kontextmenü des Eintrags bietet Anzeige, Kopieren, Maskierung und einen separat freizugebenden Einrichtungs-QR. Dieser enthält den dauerhaften Schlüssel. Ein weiteres Gerät bekommt dieselbe Registrierung, keinen separat widerrufbaren zweiten Faktor.

Unterstützt: TOTP mit 30 Sekunden, 6 oder 8 Stellen und SHA-1/256/512. Kein HOTP, kein Sammelexport. Passwort und zweiter Faktor im selben Tresor erhöhen die Folgen eines Zugriffs auf diesen Tresor. Bewahre Wiederherstellungscodes getrennt auf.
