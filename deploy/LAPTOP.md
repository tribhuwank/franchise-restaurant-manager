# Running the server on a Windows laptop (free)

Used instead of a cloud machine. Everything is free and needs no card.

| Part | What |
|---|---|
| Linux | Ubuntu 24.04 inside Windows (WSL), distro `Ubuntu-24.04`, runs as root with systemd |
| Containers | Docker Engine inside Ubuntu (not Docker Desktop) |
| Public HTTPS address | Tailscale Funnel, machine name `nepaligrains`: shop on `https://<name>.<tailnet>.ts.net`, API on port `8443` of the same name. No router changes needed |
| Compose files | `docker-compose.yml` + `docker-compose.laptop.yml` (Caddy is off; Funnel does HTTPS) |
| Backups | Nightly 02:30 Kathmandu into `deploy/backups/` |

## Keeping it on

- Power plan (plugged in): never sleep, never hibernate, closing the lid does nothing.
- Task Scheduler task **Nepali Grains server** runs at Windows sign-in and starts `D:\server\start-server.vbs`, which keeps Ubuntu running in the background. Docker and Tailscale start with Ubuntu; the containers and Funnel restart by themselves.
- After a power cut, someone must sign in to Windows once.

## Everyday commands (PowerShell)

```powershell
wsl -d Ubuntu-24.04 -u root -- bash -c "cd /mnt/d/server/app/deploy && docker compose ps"
```

Update to the latest code:

```powershell
wsl -d Ubuntu-24.04 -u root -- bash -c "cd /mnt/d/server/app && git pull --no-edit origin main && cd deploy && docker compose -f docker-compose.yml -f docker-compose.laptop.yml up -d --build"
```

(`git pull` needs GitHub access; run `git pull --no-edit origin main` from Windows in `D:\server\app` if Ubuntu has none.)

Make the owner account (you type the password):

```powershell
wsl -d Ubuntu-24.04 -u root -- bash -c "cd /mnt/d/server/app/deploy && docker compose -f docker-compose.yml -f docker-compose.laptop.yml run --rm api create-owner owner 'Your name'"
```

Run a backup now: `docker compose exec backup sh /scripts/backup.sh` (inside the same `bash -c`).

## First-time setup (what was done)

1. `wsl --install -d Ubuntu-24.04 --no-launch`, then `[boot] systemd=true` in `/etc/wsl.conf`.
2. Docker Engine from Docker's apt repository; `systemctl enable --now docker`.
3. Tailscale (`curl -fsSL https://tailscale.com/install.sh | sh`), `tailscale up --hostname=nepaligrains`, Funnel enabled in the Tailscale admin, then
   `tailscale funnel --bg --https=443 http://127.0.0.1:3000` and `tailscale funnel --bg --https=8443 http://127.0.0.1:8080`.
4. `.env` from `.env.example` with long random `POSTGRES_PASSWORD` and `JWT_KEY`; `SHOP_DOMAIN=<name>.ts.net`, `API_DOMAIN=<name>.ts.net:8443`.
5. `docker compose -f docker-compose.yml -f docker-compose.laptop.yml up -d --build`.

Shell scripts must keep Unix line endings (`.gitattributes`), or the backup container fails with `set: illegal option -`.
