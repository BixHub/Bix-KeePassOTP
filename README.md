# KeePassOtpBridge

**Move Google Authenticator accounts into the KeePass entries you already have.** Scan a transfer QR, review suggested matches and choose exactly which entries to update. No CSV, temporary transfer database or online decoder. After saving, the native KeePass TOTP fields work without the plugin.

[Deutsch](README.de.md) · [Download 2.0.1](https://github.com/BixHub/KeePassOtpBridge/releases/tag/v2.0.1) · [Security & recovery](SECURITY.md) · [Build](BUILD.md)

![Reviewing suggested matches with synthetic accounts](docs/images/mapping-en.png)

## Install on Windows

Target: KeePass **2.61**, .NET Framework **4.8**. Independent third-party plugin, not KeePassXC or an Android app. English and German follow the Windows UI culture. The DLLs are unsigned and have full access to your unlocked vault. Verify the release and keep an independent backup.

1. Download `KeePassOtpBridge-2.0.1-Windows.zip` from Releases, **not** the GitHub source archive. Compare `Get-FileHash .\KeePassOtpBridge-2.0.1-Windows.zip` with `SHA256SUMS.txt`.
2. In KeePass open **Tools → Plugins → Open Folder**. Close KeePass after saving. Extract the archive outside the plugins directory. If upgrading, move your old OtpBridge plugin outside the plugins directory first.
3. Copy the entire **OtpBridge** folder (all five DLLs) into that plugins directory. Start KeePass and check Tools → Plugins. Do not copy the source, tests or licenses into KeePass.

## Import

1. Open a saved `.kdbx`. In Google Authenticator choose **Transfer accounts → Export accounts**. Keep the originals and avoid screen sharing. For one new account, use the site's TOTP setup QR instead.
2. Open **Tools → OTP Bridge**. Scan each page once or choose one local PNG/JPEG per page. Complete a multi-page transfer before reviewing. Use only a trusted, non-synced location for setup images.
3. Verify every destination. Only an unambiguous service and login match is suggested. Search folders, title, login or host to change it. New records are optional. No box starts checked. A mismatched login needs particular attention.
4. Check only the desired rows. Review the final list and confirm, or cancel. The plugin verifies an encrypted backup first. Existing passwords are not changed. The import is still **in memory**: save with **Ctrl+S** and verify a code before relying on it.

## Daily use

Enable **View → Configure Columns → 2FA** for a live code and countdown. Double-click to copy a fresh code. The entry context menu offers masking, copying, viewing and a separately confirmed, time-limited setup QR. Never share that QR: it duplicates the second factor.

**Limits:** 30-second TOTP, 6 or 8 digits, SHA-1/256/512. No HOTP, custom periods or bulk export. Windows must report the KDBX drive as ready and fixed or removable. The plugin does not filter by volume label or file system. Network drives, UNC paths and reparse points are excluded. On fixed drives the encrypted backup goes beside the database. On removable drives it stays on this PC in `%LOCALAPPDATA%\OtpBridge\Backups`. Keep the drive connected until saving finishes. QR image files still require a fixed drive. Read [SECURITY.md](SECURITY.md) for backup locations and sync limitations. Uninstall by closing KeePass and removing the plugin folder; saved fields remain.

GPL-3.0-or-later · [License](LICENSE) · [Dependencies and attribution](THIRD-PARTY.md)
