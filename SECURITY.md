# Security Policy

30 December 2026

## Supported versions

Only the latest release is supported: a security fix ships as a new release.

## Reporting a vulnerability

Use GitHub **private vulnerability reporting**: **Security** tab of the repository,
**Report a vulnerability**. Never open a public issue for a vulnerability, and do not
disclose it before a fix is released. There is no e-mail address for security reports.

## Known limits

Known design limits, not vulnerabilities:

- **The database key is protected by Windows DPAPI (current user).** Any program running in
  your session can use it: Clypher protects the data at rest and from other accounts, not
  from the software you run as yourself.
- **Exports are not encrypted.** JSON exports and `.dto` exports (Ditto format) are written
  in clear text; they are only as safe as the folder you put them in.
- **Logs may contain copied text.** An error log in `logs\` can include excerpts of the
  content being handled when the error occurred. Check a log before sharing it.
- **The executable is not code-signed.** Windows SmartScreen may warn on first launch. Each
  release publishes the SHA-256 checksum of the executable: compare it before trusting a
  download.
