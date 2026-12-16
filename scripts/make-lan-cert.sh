#!/usr/bin/env bash
# Генерує самопідписаний сертифікат для HTTPS-доступу до webui з локальної мережі (камера на телефоні).
# Використання (Git Bash): bash scripts/make-lan-cert.sh 192.168.31.70 [ще IP ...]
# Результат: backend/Microservices/certs/lan.crt і lan.key (у .gitignore), монтуються в контейнер webui.
# Після зміни IP ПК запустіть скрипт знову і перезапустіть webui: docker compose restart webui
set -euo pipefail

if [ "$#" -eq 0 ]; then
  echo "Вкажіть IP цього ПК у локальній мережі, наприклад: bash scripts/make-lan-cert.sh 192.168.31.70" >&2
  exit 1
fi

root_dir="$(cd "$(dirname "$0")/.." && pwd)"
cert_dir="$root_dir/backend/Microservices/certs"
mkdir -p "$cert_dir"
# У Git Bash openssl — Windows-програма: даємо їй шлях виду D:/..., бо перетворення шляхів вимкнене нижче
cert_dir="$(cd "$cert_dir" && (pwd -W 2>/dev/null || pwd))"

san="DNS:localhost,IP:127.0.0.1"
for ip in "$@"; do
  san="$san,IP:$ip"
done

# MSYS_NO_PATHCONV: інакше Git Bash перетворить "/CN=..." на шлях Windows
MSYS_NO_PATHCONV=1 openssl req -x509 -nodes -newkey rsa:2048 -sha256 -days 825 \
  -keyout "$cert_dir/lan.key" -out "$cert_dir/lan.crt" \
  -subj "/CN=OnlineShelf LAN" \
  -addext "subjectAltName=$san" \
  -addext "keyUsage=digitalSignature,keyEncipherment" \
  -addext "extendedKeyUsage=serverAuth"

echo "Готово: $cert_dir/lan.crt ($san)"
