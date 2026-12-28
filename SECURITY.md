# Security and privacy

This unsigned plugin runs with the privileges of KeePass. Only install a build you trust. Checksums check bytes, not authorship. The build downloads pinned dependencies; the plugin itself has no network client or telemetry. KeePass, the OS, other plugins, cloud clients and camera drivers remain outside its control.

## What the importer changes

* QR contents are credentials. Keep them out of chats, public tickets, logs, synced folders and screenshots. Camera frames are processed in memory. Image files you selected still exist after import. File pickers, thumbnails, memory dumps and OS caches may retain information; managed memory cannot guarantee immediate erasure.
* A title/host and login match is a suggestion, not proof of account ownership. Verify issuer, login and destination. Native OTP fields and common third-party OTP labels block a target. Proprietary storage in another vault or plugin may not be detectable. Duplicate targets in one selection are refused, not merged. This is not global deduplication of seeds.
* Review precedes a byte-for-byte encrypted snapshot of the **saved** KDBX. The file hash must match KeePass before any entry is changed. Local snapshots sit next to the file; recognized removable pCloud volumes use `%LOCALAPPDATA%\OtpBridge\Backups`. No automatic save. Keep an independent recovery copy. A matching drive label and format are not a device identity or evidence of remote sync. Even fixed drives can contain synced folders. Avoid concurrent editors and wait for sync before and after the operation.
* To undo before saving, close without saving only if there are no other wanted edits. After saving, preserve the current file, open a separate copy of the pre-import backup with the original credentials and reconcile changes before replacing anything. Never blindly overwrite a synchronized vault. Manage retention of encrypted backups yourself.
* The optional 2FA column can reveal short-lived codes on screen. Copy uses KeePass clipboard handling for current digits, not setup keys; clipboard managers or sync may retain them. The separately confirmed setup QR contains the long-term secret. Scanning creates another copy, not an independently revocable factor. Rotate the enrollment at the provider if it was exposed.
* Keeping both factors in one vault changes your threat model. Retain independent recovery codes or a separate hardware factor where appropriate. Keep the original authenticator until you have verified each account.

## Reporting

Use a private channel to the repository owner, or GitHub private vulnerability reporting if enabled. Use synthetic data only. Do not send database files, QR codes, setup URIs, live codes or credential-bearing screenshots, even privately. Include KeePass, Windows and plugin versions and minimal reproduction steps.
