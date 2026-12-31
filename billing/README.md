# Nepal billing

A program that makes tax bills for Nepal, and nothing else: tax invoices, credit notes, cancellations, tax books, and sending bills to the tax department (CBMS). It runs by itself on a server in Nepal. Any other software, this restaurant app included, asks it for bills over the internet with a key, and can be hosted anywhere.

**It isn't on the Inland Revenue Department's (IRD) list of approved billing software yet.** A business that the law makes use listed software has to keep using that software until this is approved. What the rules ask and how far this program is: [docs/IRD.md](docs/IRD.md).

## Put it on a server in Nepal

You need:

- A Linux server (Ubuntu 24.04, 2 GB memory, 40 GB disk) that is **physically in Nepal**, from a company registered in Nepal. Ask the company to confirm both in writing: the application needs it.
- A second disk, or a disk from another machine in Nepal, for backups. A folder on the same disk is lost with it.
- A web address, such as `billing.yourcompany.com.np`, pointing at the server.
- Ports 80 and 443 open, and SSH open only for you.

Then, on the server:

```sh
# 1. Docker: https://docs.docker.com/engine/install/ubuntu/
# 2. The program. Only the billing folder is needed.
git clone <this repository> app && cd app/billing/deploy
# 3. The settings
cp .env.example .env && chmod 600 .env
openssl rand -hex 32     # once for each of POSTGRES_PASSWORD, BILLING_SECRET_KEY and BACKUP_PASSPHRASE
nano .env                # also set DOMAIN, BACKUP_DIR and LOG_DIR (folders on the second disk)
# 4. Start
docker compose up -d --build
# 5. A company, with its own database: code, legal name, PAN, address, first user. It asks for a first password.
docker compose exec app dotnet NepalBilling.dll create-company himal "Himal Foods Pvt Ltd" 301234567 "Thamel, Kathmandu" asha
```

Keep a copy of `.env` away from the server. Without `BACKUP_PASSPHRASE` nobody can open the backups.

Open the address, sign in with the company code, user name and password, choose a new password, and add a branch under **Settings**. The branch code (such as `KTM`) starts its bill numbers and can't be changed. The **Help** page explains daily use.

## Connect other software

In **Settings**, Connect other software, make a key for each program. It is shown once.

**This restaurant app:** set `NEPAL_BILLING_URL=https://billing.yourcompany.com.np` in its `deploy/.env` and restart it. Each outlet's manager then switches it on in **Tax books**, Billing server in Nepal, and pastes the key. The outlet's PAN must be the same in both programs.

**Any other software:** send the sale when it is paid.

```sh
curl https://billing.yourcompany.com.np/api/v1/bills \
  -H "Authorization: Bearer nb_himal_..." -H "Content-Type: application/json" \
  -d '{ "branch": "KTM", "saleRef": "till-1-20931", "slip": "214", "paymentMethod": "Cash",
        "lines": [{ "name": "Chicken momo", "quantity": 2, "unitPrice": 220 }] }'
```

- Prices include 13% VAT. The answer has the bill number, the VAT and `text`, ready for an 80 mm printer.
- `saleRef` is your own number for the sale. If the connection drops, send the same request again: you get the same bill, never a second one.
- From Rs 10,000 the bill needs `buyer` with a name, address and PAN.
- Refunds: `POST /api/v1/bills/{id}/credit-notes`. Cancelling: `POST /api/v1/bills/{id}/cancel`. Printing again: `POST /api/v1/bills/{id}/print`, which counts the copies. Tax books: `GET /api/v1/books/sales`.
- Everything the program can do is described in `/api/openapi.json`, which most tools can turn into code.
- Keep the key on your server, never in a web page or a phone app.

## Backups

Every night at 02:30 each company's database is saved, locked with the passphrase, and kept 30 days, plus the first of each month for a year. Between nights every change is copied to `LOG_DIR` within about 5 minutes. The tax records must be kept for years, so also move the monthly files to storage of your own in Nepal.

| What happened | What to run, in `billing/deploy` |
|---|---|
| One company's data must go back to a night | `sudo ./restore.sh /mnt/backup/billing/daily/billing_c_himal-2027-01-15.dump.gpg` |
| The disk broke, or everything must go back to a moment | `sudo ./recover.sh latest` or `sudo ./recover.sh "2027-01-15 14:30"` |

Run them with `sudo`: only the server's administrator can read the backups. Both ask before they replace anything. Bills made after the moment you go back to are lost, so compare the last bill number with the last paper bill before anyone bills again. Practise once on a spare server before the first real bill, and once a year after that.

## Updates

```sh
cd app && git pull && cd billing/deploy && docker compose exec backup sh /backup.sh && docker compose up -d --build
```

Once the program is listed, the IRD must be told about a new version before customers get it. So take updates for this program on purpose and keep a note of the version, which `/health` shows. The restaurant app can be updated at any time: it isn't part of this program.

## For developers

`dotnet test NepalBilling.slnx` needs PostgreSQL on localhost, or a connection string in `BILLING_TEST_DB`. `deploy/test.sh` starts the real server with Docker and checks that bills survive a restore and a lost disk. Never run it on the live server.
