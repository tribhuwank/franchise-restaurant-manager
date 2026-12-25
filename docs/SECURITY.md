# Security check (December 2026)

A review of the API, the HQ and shop website, the phone app and the server setup. What was checked, what was fixed, and what is left for you.

## Fixed in this round

- **Password guessing on one account.** Staff and customer sign-ins were limited per address (10 a minute), but someone using many addresses could keep guessing one account. Now 10 wrong passwords in a row lock that account for 15 minutes. A staff member can get back in at once with a reset code from their manager; a correct sign-in clears the count.
- **Telling real usernames from made-up ones by timing.** An unknown username used to answer faster than a wrong password. It now takes about as long.
- **Development signing key in production.** The API now refuses to start outside Development if `Jwt:Key` is still the development key.
- **Browser safety headers.** The API sends `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` and `Referrer-Policy: no-referrer`. The server's Caddy adds HSTS (HTTPS only, one year), nosniff and a referrer policy to both addresses. The website can only be framed by itself and may only ask for the camera (AR menu) and location (checkout pin). The `Server` and `X-Powered-By` headers are removed.

## Added later in December 2026

- **Two-step sign-in.** Managers and head office can switch on a code from a free authenticator app (menu under their name, Two-step sign-in). A code works once. Eight recovery codes cover a lost phone; the owner or head office can switch it off for someone on the Users page, and `docker compose run --rm api two-step-off <username>` does it for the owner. Nobody is forced to use it yet.
- **Failed sign-ins are in the audit log**, with the reason. A name that doesn't exist is logged without what was typed, in case it was a password.
- **Tax records are locked in the database** (triggers): issued invoices, the items and amounts behind them, credit notes and khata lines.
- **Backups can be locked** with a passphrase (AES-256) before they are copied anywhere. Set `BACKUP_PASSPHRASE`.
- **Stored secrets.** Authenticator keys and the CBMS password are encrypted with a key made from `JWT_KEY`. Changing `JWT_KEY` means setting those up again.
- **Content-Security-Policy** on the website: no plug-ins, no foreign base address, framed only by itself. Scripts aren't restricted yet, because the pages carry inline scripts.
- **Fridge sensor calls** (`/api/iot/temps`) are limited per address, so keys can't be guessed at speed.
- **Spreadsheet formulas** in customer names can't run when a tax book is opened in Excel.

This round read the code that changed and the lists of routes. It was not a second full review of every endpoint.

## Checked and fine

- **Access to outlets.** Every outlet endpoint checks the user's role and outlet. Records looked up by id are also checked against that outlet or country. Head office pages need a head office role. Live kitchen updates check the outlet too.
- **Sign-in tokens.** Tokens are signed with a key of at least 32 characters and last 12 hours. A disabled account or a changed password ends every session at once. Staff who were given a password must change it before doing anything else.
- **Passwords.** Stored with ASP.NET Core Identity's hasher (PBKDF2). At least 8 characters, common ones refused. Reset codes are 8 digits, last 30 minutes, allow 5 tries and are stored hashed.
- **Customer phone numbers.** Customers sign in with a code texted to their number, on the website and in the app, so nobody can use someone else's number. A password works only while no code can be sent, and an account made that way can't see or spend wallet money until the number is confirmed. Codes are hashed, hidden in the message log, limited to 5 tries, deleted within two days, and texts are limited per number and per day. The app has no permission to read texts.
- **Customer sessions.** Random tokens, stored only as SHA-256 hashes. Wallet payment codes are 6 digits, hashed, short-lived, with limited tries and compared in constant time.
- **Payments.** eSewa, Fonepay and Razorpay replies and webhooks are signature-checked in constant time. Nothing is marked paid on the browser's word alone.
- **Database.** All queries go through EF Core or parameterised SQL. No string-built SQL.
- **Uploads.** AR models and checklist photos have size limits and file-type checks, get random names and are served only by a strict name pattern (no path tricks).
- **Audit log.** Request bodies are never stored, so passwords and codes stay out.
- **Public website endpoints.** Order, booking, complaint, gift card and table QR actions are rate-limited per address. Tracking, booking and gift links use random codes that can't be guessed.
- **Phone app.** The sign-in token is kept in the device keychain (SecureStore). The HQ website keeps it only for the browser tab.
- **Offline kitchen link.** Tills sign tickets with the outlet's own key (HMAC-SHA256). The tablet refuses unsigned, foreign or old tickets, and a repeated ticket shows only once. Only staff of that outlet can read the key, and a manager can replace it.
- **Packages.** The .NET packages and the website have no known vulnerabilities (`dotnet list package --vulnerable`, `npm audit`). The phone app has 7 moderate warnings, all in build tools and the QR drawing library (css-what, minimatch). None is reachable from user input in the app; they will clear with the next Expo update.
- **Secrets.** No keys or passwords are in the repository. `deploy/.env` and the Play Store key file are git-ignored.

## Left for you

- Turn on disk encryption on the computer that runs the server: customers' phone numbers and addresses are readable in the database. What to do after a leak is in [CUSTOMER-RULES.md](CUSTOMER-RULES.md).
- Switch on two-step sign-in for the owner and head office accounts first: they can see everything.
- Use long random values for `JWT_KEY`, `POSTGRES_PASSWORD` and the payment secrets in `deploy/.env` (DEPLOY.md shows how), and keep that file off shared drives.
- Give head office and owner accounts strong passwords. Turn off accounts of staff who leave (Staff page).
- Keep the server patched. `server-setup.sh` turns on automatic security updates; run `update.sh` after each release.
- Try restoring a backup once a month (`restore.sh`), so you know it works.
- Before going live with real money, consider a paid outside penetration test. This review is a code read plus automated checks, not a test against a live server.
