# KeePassOtpBridge · 2.1.0

**Match TOTP accounts to the KeePass entries you already have.** Review suggested destinations, compare a source with your vault and convert supported older OTP fields. No intermediate database or online decoder. Saved native fields work without the plugin.

[Deutsch](README.de.md) · [Security & recovery](SECURITY.md) · [Build](BUILD.md)

![Reviewing suggested matches with synthetic accounts](docs/images/mapping-en.png)

## Install on Windows

[Download the Windows ZIP and checksums](https://github.com/BixHub/KeePassOtpBridge/releases/tag/v2.1.0)

Target: KeePass **2.61**, .NET Framework **4.8**. Independent third-party plugin, not KeePassXC or an Android app. German or English follows Windows UI culture. The unsigned DLLs have full access to your unlocked vault. Use a disposable test installation and synthetic accounts first. Keep an independent backup and separate recovery codes.

1. Compare `Get-FileHash .\KeePassOtpBridge-2.1.0-Windows.zip` in PowerShell with `SHA256SUMS.txt`. Checksums do not prove authorship. Extract outside KeePass.
2. In KeePass open **Tools → Plugins → Open Folder**. Save and close KeePass. If upgrading, move your old OtpBridge folder outside the plugins directory first.
3. Copy the entire **OtpBridge** folder (all five DLLs) into that plugins directory. Start KeePass and check **Tools → Plugins**. To uninstall, close KeePass and remove that folder.

## Tools → OTP Bridge

**Import 2FA**

1. Open a saved KDBX. Stop screen sharing. In Google Authenticator choose **Transfer accounts → Export accounts**, or use a site's single TOTP setup QR. Keep the originals.
2. Scan each page once by camera, select the visible QR region on one monitor, or open/drop a local PNG or JPEG. Alternatively type a masked Base32 key or open a supported export. Complete multi-page transfers before review.
3. Check issuer, login and destination. Use folder, title, login or host search to change the suggestion. Creating a new record is optional. No row starts checked. Check only the rows you want. Ordinary import refuses existing OTP configurations.
4. Review the final list, then confirm or cancel. The plugin verifies an encrypted backup first and leaves passwords alone. The result is **in memory**: save with **Ctrl+S**.

**Verify migration** – Reopen your saved database and rescan the same source. Compare recognized keys and parameters without writing. Check the destination account yourself and test sign-in separately.

**Browse OTP inventory** – Find entries, duplicate keys, legacy fields and configurations needing attention. A local KeePass code generation check cannot verify a phone or provider.

**Migrate legacy fields** – Review each eligible record. On confirmation, the displayed legacy fields are replaced with native fields on the same entry. Old values may remain in history. The old plugin may stop recognizing the entry. Compare codes before switching.

## Format and storage limits

- TOTP: 6–8 digits, 5–300 seconds, SHA-1/256/512. No HOTP, Steam, bulk export or backup decryption.
- Plaintext Aegis vault 1/content 3 or 2FAS schema 4, supported TOTP accounts with a login only. Up to 4 MiB and 256 accounts. Unsupported accounts reject the whole file. These exports contain long-lived credentials. Only use trusted files in non-synced locations. Originals are not deleted.
- `otp` with a TOTP URI (KeePassXC or KeePassOTP) or KeeOtp/KeeOtp2 `key` with optional `step`, `size`, `otpHashMode`, `type=Totp`, `encoding=Base32`. KeeTrayTOTP `TOTP Seed` with optional `TOTP Settings` as `period;digits`. No mixed configurations or separate OTP vaults.
- KDBX on ready fixed or removable drives. No network drives, UNC paths or reparse points. Images and plaintext exports require fixed storage. An encrypted KDBX backup is kept beside a fixed-drive database or under `%LOCALAPPDATA%\OtpBridge\Backups` on this PC for removable media. Wait for sync before and after, avoid concurrent edits and keep the drive connected until saving finishes.

## Daily use

Enable **View → Configure Columns → 2FA** for a live code and countdown. Double-click to copy current digits. Optional **Settings → Smart Copy** waits for the next code when fewer than five seconds remain. Changing windows cancels the wait. The entry menu also offers a separately confirmed, time-limited setup QR. It duplicates the registration, not a separately revocable factor. Storing both factors together increases the impact of vault compromise.

GPL-3.0-or-later · [License](LICENSE) · [Dependencies and attribution](THIRD-PARTY.md)
