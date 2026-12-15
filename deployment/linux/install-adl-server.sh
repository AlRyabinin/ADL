#!/usr/bin/env bash
# Устанавливает уже опубликованный ADL Server в /opt/adl и настраивает systemd.
set -Eeuo pipefail

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly PACKAGE_DIR="$(cd -- "${SCRIPT_DIR}/.." && pwd)"
readonly APP_DIR="/opt/adl"
readonly DATA_DIR="/var/lib/adl"
readonly SERVICE_NAME="adl-server"

log() { printf '\n[%s] %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*"; }
fail() { printf '\nОШИБКА: %s\n' "$*" >&2; exit 1; }

[[ "$EUID" -eq 0 ]] || fail "Запусти скрипт: sudo bash ${BASH_SOURCE[0]}"
[[ -x "${PACKAGE_DIR}/ADL.Server" ]] || fail "Не найден Linux apphost: ${PACKAGE_DIR}/ADL.Server"
[[ -d "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot" ]] || fail "Не найден каталог wwwroot в пакете."
[[ -f "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot/_content/MudBlazor/MudBlazor.min.css" ]] || fail "В пакете отсутствует CSS MudBlazor."
[[ -f "${PACKAGE_DIR}/Setup/adl-server.service" ]] || fail "Не найден файл службы systemd."
[[ -s "${DATA_DIR}/Configuration/database-settings.json" ]] || fail "Нет конфигурации MySQL. Сначала выполни install-adl-prerequisites.sh."
id adl >/dev/null 2>&1 || fail "Системный пользователь adl не создан. Сначала выполни подготовительный скрипт."
systemctl is-active --quiet mysql || fail "MySQL не запущен. Проверь: sudo systemctl status mysql"

log "Остановка предыдущей версии ADL Server (если она установлена)"
systemctl stop "$SERVICE_NAME" 2>/dev/null || true

log "Установка приложения в ${APP_DIR}"
install -d -o root -g root -m 0755 "$APP_DIR"
install -m 0755 "${PACKAGE_DIR}/ADL.Server" "${APP_DIR}/ADL.Server"

# Обновляется только код приложения. /var/lib/adl не удаляется и не перезаписывается.
rm -rf "${APP_DIR}/Projects/ADL.Server"
install -d -o root -g root -m 0755 "${APP_DIR}/Projects"
cp -a "${PACKAGE_DIR}/Projects/ADL.Server" "${APP_DIR}/Projects/"
chown -R root:root "$APP_DIR"
chmod 0755 "${APP_DIR}/ADL.Server"

log "Проверка и защита настроек подключения к MySQL"
chown adl:adl "${DATA_DIR}"
chmod 0750 "${DATA_DIR}"
chown -R adl:adl "${DATA_DIR}/Configuration" "${DATA_DIR}/Database" "${DATA_DIR}/Network" "${DATA_DIR}/Logs" "${DATA_DIR}/Backups"
chmod 0750 "${DATA_DIR}/Configuration" "${DATA_DIR}/Database" "${DATA_DIR}/Network" "${DATA_DIR}/Logs" "${DATA_DIR}/Backups"
chown adl:adl "${DATA_DIR}/Configuration/database-settings.json"
chmod 0640 "${DATA_DIR}/Configuration/database-settings.json"

log "Установка и запуск systemd-службы"
install -m 0644 "${PACKAGE_DIR}/Setup/adl-server.service" "/etc/systemd/system/${SERVICE_NAME}.service"
systemctl daemon-reload
systemctl enable "$SERVICE_NAME"
systemctl restart "$SERVICE_NAME"

log "Проверка состояния службы"
systemctl --no-pager --full status "$SERVICE_NAME" || true
printf '\nПоследние сообщения журнала:\n'
journalctl -u "$SERVICE_NAME" -n 30 --no-pager || true

printf '\nУстановка ADL Server завершена.\n'
printf 'Веб-интерфейс: http://<IP-АДРЕС-СЕРВЕРА>:5080\n'
printf 'Статус: sudo systemctl status %s\n' "$SERVICE_NAME"
printf 'Журнал: sudo journalctl -u %s -f\n' "$SERVICE_NAME"
printf '\nСкрипт не меняет базу данных и не удаляет файлы в %s.\n' "$DATA_DIR"
