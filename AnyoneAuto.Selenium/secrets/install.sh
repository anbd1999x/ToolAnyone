#!/bin/bash

set -euo pipefail

RED='\033[0;31m'
GREEN='\033[0;32m'
CYAN='\033[0;36m'
BLUE_ANON='\033[38;2;2;128;175m'
NOCOLOR='\033[0m'

. /etc/os-release

if ! command -v sudo &>/dev/null; then
    echo -e "${RED}\nError: sudo command not found. Please make sure that you run the installation command with sudo.${NOCOLOR}"
    exit 1
fi

echo -e "${BLUE_ANON}==================================================${NOCOLOR}"
echo -e "${GREEN}           Starting ANON Installation             ${NOCOLOR}"
echo -e "${BLUE_ANON}==================================================${NOCOLOR}"

# Add repo + install anon
sudo mkdir -p /etc/apt/trusted.gpg.d /etc/apt/sources.list.d
wget -qO- https://deb.en.anyone.tech/anon.asc | sudo tee /etc/apt/trusted.gpg.d/anon.asc >/dev/null
echo "deb [signed-by=/etc/apt/trusted.gpg.d/anon.asc] https://deb.en.anyone.tech anon-live-$VERSION_CODENAME main" | sudo tee /etc/apt/sources.list.d/anon.list >/dev/null
sudo apt-get update --yes

sudo apt-get install -y debconf-utils
printf 'anon anon/accept-terms boolean true\nanon anon/terms boolean true\n' | sudo debconf-set-selections
sudo DEBIAN_FRONTEND=noninteractive \
  apt-get -yq \
  -o Dpkg::Options::=--force-confdef \
  -o Dpkg::Options::=--force-confold \
  install anon


if [ $? -ne 0 ]; then
    echo -e "${RED}\nFailed to install the Anon package. Quitting installation. Ensure $PRETTY_NAME $VERSION_CODENAME is supported.\n${NOCOLOR}"
    exit 1
fi

echo -e "${BLUE_ANON}==================================================${NOCOLOR}"
echo -e "${GREEN}           ANON Installation Complete             ${NOCOLOR}"
echo -e "${BLUE_ANON}==================================================${NOCOLOR}"

# --------- AUTO UFW SETUP (no prompts) ----------
echo -e "${BLUE_ANON}\n==================================================${NOCOLOR}"
echo -e "${CYAN}      Setting up Uncomplicated Firewall (UFW)     ${NOCOLOR}"
echo -e "${BLUE_ANON}==================================================${NOCOLOR}"

# Detect SSH port (default 22)
SSH_PORT=$(grep -E '^[^#]*Port ' /etc/ssh/sshd_config | awk '{print $2}' | head -n 1 || true)
SSH_PORT=${SSH_PORT:-22}

# Default ORPort you plan to use initially; adjust if you change later
OR_PORT=${OR_PORT:-9001}
UI_PORT=${OR_PORT:-80}

# Install and configure UFW
sudo apt-get install -y ufw
sudo ufw allow "${OR_PORT}" || true
sudo ufw allow "${SSH_PORT}" || true
sudo ufw allow "${UI_PORT}" || true

# Enable ufw non-interactively
yes | sudo ufw enable >/dev/null 2>&1 || true

echo -e "${GREEN}UFW installed and enabled.${NOCOLOR}"
echo -e "${GREEN}Allowed ports:${NOCOLOR} ORPort ${OR_PORT}, SSH ${SSH_PORT}"
echo -e "${CYAN}Show rules: ${NOCOLOR}sudo ufw status"
echo -e "${CYAN}Delete old rule: ${NOCOLOR}sudo ufw delete allow <port>"

echo -e "${BLUE_ANON}\n==================================================${NOCOLOR}"
echo -e "${GREEN} Next steps:${NOCOLOR}"
echo -e "${CYAN}  1) Manually edit: ${NOCOLOR}/etc/anon/anonrc"
echo -e "${CYAN}  2) Restart service: ${NOCOLOR}sudo systemctl restart anon.service"
echo -e "${CYAN}  3) If you change ORPort, also run:${NOCOLOR} sudo ufw allow <new-port>"
echo -e "${BLUE_ANON}==================================================${NOCOLOR}"
