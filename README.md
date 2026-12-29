# Bix KeePassOTP

**Import Google Authenticator accounts into the KeePass entries you already have.** Scan a multi-page export, review suggested matches and choose which entries should receive a TOTP key. After saving, KeePass can generate codes with `{TIMEOTP}` even if you uninstall the plugin.

[Windows download · v2.1.0](https://github.com/BixHub/Bix-KeePassOTP/releases/tag/v2.1.0) · [Deutsch](README.de.md) · [Security & recovery](SECURITY.md) · [Build](BUILD.md) · [Changelog](CHANGELOG.md)

**Name change:** This is the project formerly called **KeePassOtpBridge**, independent of [KeePassOTP by Rookiestyle](https://github.com/Rookiestyle/KeePassOTP). The published **2.1.0** ZIP still uses the original name and the **Tools → OTP Bridge** menu. The screenshots below show the renamed development build, **Tools → Bix KeePassOTP**. The workflow is the same.

![Five fictional accounts, two selected matches and one account without a unique destination](docs/images/mapping-en.png)

*In this example, only Orion and Harbor are selected. Atlas has no unique match. Choose a destination or leave it unchecked.*

<details>
<summary>See the import options and final review</summary>

![Choose a webcam, a screen region, a local file or manual input](docs/images/setup-en.png)

![Final review showing a username mismatch after manually assigning Atlas](docs/images/review-en.png)

</details>

## What's in 2.1.0

- Scan a selected screen region, drop a local image, enter a masked Base32 key or open a supported plaintext Aegis or 2FAS export.
- Reopen the database and compare it with the original source without making changes.
- Find duplicate keys and conflicting settings, or convert supported legacy fields after review.
- Enable Smart Copy to wait for the next code when fewer than five seconds remain.

## Install on Windows

[Download the Windows ZIP and checksums](https://github.com/BixHub/Bix-KeePassOTP/releases/tag/v2.1.0)

Target: KeePass **2.61**, .NET Framework **4.8**. Independent third-party plugin, not KeePassXC or an Android app. The interface uses English unless the Windows display language is German. The unsigned DLLs have full access to your unlocked vault. Use a disposable test installation and synthetic accounts first. Keep an independent backup and separate recovery codes.

1. Compare `Get-FileHash .\KeePassOtpBridge-2.1.0-Windows.zip` in PowerShell with `SHA256SUMS.txt`. Checksums do not prove authorship. Extract outside KeePass.
2. In KeePass open **Tools → Plugins → Open Folder**. Save and close KeePass. If upgrading, move your old OtpBridge folder outside the plugins directory first.
3. Copy the entire **OtpBridge** folder (all five DLLs) into that plugins directory. Start KeePass and check **Tools → Plugins**. To uninstall, close KeePass and remove that folder.

## Import and verify

Open **Tools → Bix KeePassOTP → Import 2FA** (in 2.1.0: **Tools → OTP Bridge → Import 2FA**).

1. Open a saved KDBX. Stop screen sharing. Keep the original accounts on your phone. In Google Authenticator choose **Transfer accounts → Export accounts**, or use a site's single TOTP setup QR.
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
