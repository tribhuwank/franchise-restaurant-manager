# Going live

This guide puts Nepali Grains on one free server and the staff app on Google Play's internal testing track.

| Part | What it costs |
|---|---|
| Server: Oracle Cloud "Always Free" ARM machine (2 cores, 12 GB memory, 200 GB disk) | Free. Oracle asks for a card to check who you are and doesn't charge Always Free resources. |
| Web addresses: two DuckDNS names, e.g. `nepaligrains.duckdns.org` | Free. You can use your own domain later. |
| HTTPS certificates: Let's Encrypt, done by Caddy automatically | Free |
| Nightly backups on the server, plus an optional copy to Oracle Object Storage (20 GB free) | Free |
| App builds: Expo EAS free plan (a limited number of builds each month) | Free |
| Google Play developer account | **USD 25, once.** This is the one paid step; there is no free way onto Play. |

What runs on the server (`deploy/docker-compose.yml`): PostgreSQL, the API, the web gateway (`web`: the seven head office area apps as plain files, about 20 MB of memory), the customer website (`shop`), Caddy (HTTPS), and a backup job.

---

## 1. Make the server (about 20 minutes)

1. Sign up at [cloud.oracle.com/free](https://www.oracle.com/cloud/free/). Choose **India South (Hyderabad)** or **India West (Mumbai)** as the home region: it can't be changed later, and it's close to Nepal and India.
2. **Compute → Instances → Create instance**
   - Image: **Canonical Ubuntu 24.04**
   - Shape: **Ampere → VM.Standard.A1.Flex**, 2 OCPUs, 12 GB memory (the whole free allowance)
   - Add your SSH public key (or let Oracle make one and download it)
   - Boot volume: 100 GB is plenty
   - If it says "out of capacity", try another availability domain or try again later. This is common with the free ARM machines.
3. Open the web ports: **Networking → Virtual cloud networks →** your network **→ Security lists → Default → Add ingress rules**. Add source `0.0.0.0/0`, TCP, destination ports `80,443`.
4. Write down the machine's **public IP address**.

## 2. Make the web addresses (5 minutes)

1. Sign in at [duckdns.org](https://www.duckdns.org) with Google or GitHub.
2. Add two names, for example `nepaligrains` (website) and `nepaligrains-api` (API). Set both to the server's public IP.

Using your own domain instead: make two `A` records (for example `order.nepaligrains.com` and `api.nepaligrains.com`) pointing at the IP.

## 3. Prepare the server (10 minutes)

```bash
ssh ubuntu@<public IP>
git clone https://github.com/tribhuwank/franchise-restaurant-manager.git   # private repo: sign in with a GitHub token that can read it
cd franchise-restaurant-manager
bash deploy/scripts/server-setup.sh     # Docker, firewall, swap, automatic security updates
exit                                    # log out and back in so Docker works without sudo
```

## 4. Start it (first build about 10 minutes)

```bash
ssh ubuntu@<public IP>
cd franchise-restaurant-manager/deploy
cp .env.example .env
openssl rand -base64 48     # run twice: one value for POSTGRES_PASSWORD, one for JWT_KEY
nano .env                   # fill in SHOP_DOMAIN, API_DOMAIN, POSTGRES_PASSWORD, JWT_KEY
docker compose up -d --build
./scripts/check.sh          # waits until every part is running, and says so
```

Open `https://<SHOP_DOMAIN>/order`. The first visit can take a minute while the certificate is issued.

**Make the owner account** (you choose the password; nothing is stored in a file):

```bash
docker compose run --rm api create-owner owner "Your name"
```

Then sign in at `https://<SHOP_DOMAIN>/` and add the head office team, managers and staff on **Users**.

The first start loads a starter menu and four sample outlets (Thamel, Lakeside, Connaught Place, Koramangala). Rename or edit them on the **Outlets** and **Central menu** pages. No demo staff accounts are created on the server.

## 5. Backups

- **What and when:** every night at 02:30 Kathmandu time, a full database dump and a copy of uploaded photos and 3D models go to `deploy/backups/`. The last 14 days and the last 8 Sundays are kept.
- **Run one now:** `docker compose exec backup sh /scripts/backup.sh`
- **Check:** `cat backups/backup.log`
- **Keep a copy off the server (strongly recommended):** if the server is lost, backups kept only on it are lost too. Oracle Object Storage gives 20 GB free:
  1. **Storage → Buckets → Create bucket**, e.g. `nepaligrains-backups`.
  2. **Profile → User settings → Customer secret keys → Generate**. Copy the access key and secret.
  3. Fill in the `BACKUP_REMOTE` and `BACKUP_S3_*` lines in `.env`. The endpoint is `https://<namespace>.compat.objectstorage.<region>.oraclecloud.com`; the namespace is shown on the bucket page.
  4. Run `docker compose up -d backup`, then run a backup by hand and check that the files appear in the bucket.
- **Lock the backups (recommended, and before copying them anywhere):** put a long passphrase in `BACKUP_PASSPHRASE` in `.env` (make one with `openssl rand -base64 24`), then `docker compose up -d backup`. New files end in `.gpg`. **Write the passphrase down away from the server: without it nobody can open them.** `restore.sh` unlocks them with the passphrase in `.env`, and stops without changing anything if it's wrong. Backups made earlier stay unlocked until they are rotated out.
- **Missed ones:** if the computer was off or asleep at that time, the backup is made within 10 minutes of it coming back.
- **Restore** (replaces the live data, and asks you to type RESTORE first):
  `./scripts/restore.sh backups/daily/franchise-YYYY-MM-DD.dump backups/daily/uploads-YYYY-MM-DD.tar.gz`
- Try a restore once before going live, so you know it works.

## 6. Updating

```bash
cd franchise-restaurant-manager/deploy && ./scripts/update.sh
```

This takes a backup, pulls the latest code from `main`, builds it while the old version keeps working, and restarts. Database changes are applied automatically when the API starts. Then it checks that every part answers. If something doesn't within 5 minutes, it puts the previous version back and keeps what went wrong in `backups/failed-update-*.log`.

**Is it all right?** `./scripts/check.sh` only looks, so it is safe at any time: every part running and answering, a backup from the last two days, and at least 3 GB free on the disk.

**A message when something breaks.** The server looks at itself every 10 minutes. To get a message on your phone when the app, the website or the backups stop working, and when it is fixed:

1. Install the free, open-source [ntfy](https://ntfy.sh) app and subscribe to a topic with a long name nobody can guess (`openssl rand -hex 12`). There is no account.
2. Put `ALERT_URL=https://ntfy.sh/<that name>` in `.env`, then run `docker compose up -d backup`.

The messages hold no customer or sales details. A server that is switched off can't send anything: for that, a free outside monitor such as [UptimeRobot](https://uptimerobot.com) can open `https://<API_DOMAIN>/health` every 5 minutes.

To run each server module as its own service instead of one program, see [docs/HOSTING-MODULES.md](../docs/HOSTING-MODULES.md). `update.sh` uses the one-program setup unless you put `COMPOSE_FILE=docker-compose.yml:docker-compose.services.yml` in `.env`.

## 7. The staff app on Google Play (internal testing)

Internal testing lets up to 100 people you invite by email install the app from Play, with no review wait.

1. **Expo account** (free): sign up at [expo.dev](https://expo.dev). On your computer, in `mobile/`:
   ```bash
   npm install
   npx eas-cli login
   npx eas-cli init          # links the app to your Expo account and writes the projectId into app.json (this also switches on phone push alerts)
   ```
2. **Point the app at your server:** in `mobile/eas.json`, change `EXPO_PUBLIC_API_URL` and `EXPO_PUBLIC_SHOP_URL` (in both `preview` and `production`) to your two addresses.
3. **Quick test without Play:** `npx eas-cli build -p android --profile preview` makes an APK you can install directly on a phone.
   Without an Expo account, `KEYSTORE=... KEYSTORE_PASSWORD=... ./scripts/build-apk.sh` makes the same kind of file on any computer with Docker and Node. Keep the signing key safe and use the same one each time, or phones refuse the update. Push alerts stay off until the app is linked to Expo (step 1).
4. **Google Play Console:** register at [play.google.com/console](https://play.google.com/console) (USD 25 once). Use an organisation account if the business is registered: personal accounts must run a closed test with 12 testers for 14 days before they can publish publicly, though internal testing works straight away.
5. **Create the app** in Play Console: name "Nepali Grains", app (not game), free. Under **App content**, give the privacy policy link `https://<SHOP_DOMAIN>/privacy` (a draft is included; have it checked), and fill in the data safety form. The app uses location (clock-in and rider tracking), camera (hygiene photos) and Bluetooth (receipt printers).
6. **Build for Play:** `npx eas-cli build -p android --profile production` makes an `.aab` file. Expo keeps the signing key safe for you.
7. **First upload by hand:** Play Console **→ Testing → Internal testing → Create release**. Upload the `.aab`, add your testers' email addresses, and save. Testers get a link to install it.
8. **Later uploads** can go straight from your computer: create a Google Cloud service account with Play Console access, save its key as `mobile/play-service-account.json` (it's git-ignored), then run `npx eas-cli submit -p android --profile production`.

The Android package name is `com.nepaligrains.staff`. It can't be changed once the app is uploaded to Play, so change it in `mobile/app.json` before your first upload if you want something else.

## 8. Before real customers

The full list of what is ready and what isn't: [docs/QA.md](../docs/QA.md).

- Payments: put the live merchant keys in `.env`, then run `docker compose up -d`.
- Each outlet's SMS gateway phone: set it up on that outlet's phone, on the **Deliveries** tab. One phone in Nepal is enough for the sign-in codes on the website and in the customer app. Until there is one, customers sign in with a password and new ones can't use their wallet online. Share a customer app file that knows sign-in codes before switching it on. Indian numbers get no codes (see the README).
- Browser notifications: run `docker compose run --rm api vapid-keys` and put the keys in `.env`.
- Replace the placeholder fees, rates and limits.
- Have the privacy page and the tax settings checked by your accountant or lawyer.
