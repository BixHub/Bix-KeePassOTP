# KeePassOtpBridge 2.0.1

- Accept ready Windows fixed and removable drives for KDBX imports without checking the provider, volume label or file system. Network drives and UNC paths remain unsupported.
- Show the local backup location for removable media before confirmation. Abort if the drive type changes. Keep raw QR image imports on fixed drives only.

# KeePassOtpBridge 2.0.0

First standalone release. No previous plugin version is required.

- Review Google Authenticator transfer batches and individual setup QR codes from a webcam or local images. Match existing entries, search by folder and login, or explicitly create a new entry.
- Keep native KeePass TOTP fields and entry history, verify an encrypted pre-import backup and leave saving to the user.
- Show a live 2FA column, copy a fresh code or reveal a single setup QR after confirmation.
- New since the personal 1.x builds: German and English UI, full dependency package, pinned compiler, synthetic tests and Windows CI.

Target: KeePass 2.61 on Windows with .NET Framework 4.8. No Android plugin, browser extension, mobile export, HOTP or custom periods. Binaries are unsigned. See SECURITY.md before use.
