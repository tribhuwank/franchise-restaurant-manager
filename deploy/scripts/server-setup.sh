#!/bin/bash
# First-time setup of a fresh Ubuntu 24.04 server (x86 or ARM): Docker, firewall, swap, automatic security updates.
# Run as the default user:  bash deploy/scripts/server-setup.sh
set -euo pipefail
sudo apt-get update
sudo apt-get install -y ca-certificates curl git unattended-upgrades
# Docker from Docker's own repository.
if ! command -v docker >/dev/null; then
  curl -fsSL https://get.docker.com | sudo sh
  sudo usermod -aG docker "$USER"
fi
# Oracle's Ubuntu images block web traffic in iptables even when the cloud firewall allows it: open 80 and 443.
if sudo iptables -L INPUT -n | grep -q "REJECT"; then
  sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 80 -j ACCEPT
  sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 443 -j ACCEPT
  sudo iptables -I INPUT 6 -m state --state NEW -p udp --dport 443 -j ACCEPT
  sudo apt-get install -y iptables-persistent && sudo netfilter-persistent save
fi
# 2 GB swap so builds don't run out of memory on small servers.
if ! swapon --show | grep -q /swapfile; then
  sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile
  echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
fi
sudo dpkg-reconfigure -f noninteractive unattended-upgrades
echo "Done. Log out and back in (so docker works without sudo), then follow DEPLOY.md step 4."
