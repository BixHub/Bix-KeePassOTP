# Build from source

Use a clean checkout, Python 3.11+ and Windows with .NET Framework 4.8. No installed KeePass or personal database is needed. Use a disposable interactive test session: the synthetic test suite opens WinForms and creates temporary encrypted test databases. It does not activate a webcam. Do not copy test binaries to a KeePass installation.

```powershell
python build.py
Get-FileHash out/OtpBridge.dll
```

Compare the result with `release.sha256`. The first run downloads checksum-pinned inputs from NuGet and SourceForge to `.cache`. The executable inside the official portable archive must also match its pinned hash. To rebuild with no downloads use `python build.py --offline`. On failure, ignore any previous output. Never install the whole `out` directory: it also holds the reference executable and a test harness.

`build.py` invokes the pinned Roslyn compiler deterministically with C# 5, checked arithmetic, warnings as errors and explicit Microsoft framework references. A metadata pass resolves type references and assembly identities before the functional run. Synthetic tests include QR files, multi-page camera callbacks, mapping and cancellation, existing OTP protection, encrypted backup and KDBX reopen, live code behavior, language selection and the KeePass plugin loader. GitHub Actions runs the Windows build and checks the expected DLL hash. It cannot publish a release or change repository visibility.

## Additional Linux verification

The portable suite checks synthetic region geometry and cancellation (no desktop capture), manual entry, JSON limits, legacy conversion and source comparison after reopening. The integration suite adds Smart Copy rollover and cancellation against a disposable KeePass window. Neither suite proves Windows display scaling or mobile interoperability.

Use Mono 6.12 with development assemblies, WinForms, libgdiplus, fonts, Xvfb and xauth. Run `python3 build.py --integration` from a disposable session. This starts an isolated X server for tests including clipboard and period rollover. Only synthetic inputs are used. This is a verification environment, not a Linux webcam support claim.

## Packaging a release

From the clean, tested Git checkout, run `python package.py`. The script requires the recorded plugin digest, four unmodified NuGet libraries and a clean source tree. It writes the installation ZIP, matching source ZIP and external checksums to `out`. The installation ZIP contains no KeePass executable, test harness, build cache or user data. Nothing is uploaded or installed by these commands.
