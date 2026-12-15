#!/usr/bin/env bash
# Запускает ADL Server в текущем интерактивном терминале.
set -Eeuo pipefail

readonly APP_DIR="/opt/adl"
readonly DATA_DIR="/var/lib/adl"
readonly SETTINGS_FILE="${DATA_DIR}/Configuration/database-settings.json"

fail() { printf '\nОШИБКА: %s\n' "$*" >&2; exit 1; }

[[ "$EUID" -ne 0 ]] || fail "Не запускай ADL Server от root. Войди в Ubuntu под пользователем-владельцем данных."
[[ -t 0 && -t 1 ]] || fail "ADL Server должен запускаться из интерактивного терминала."
[[ -x "${APP_DIR}/ADL.Server" ]] || fail "Не найден исполняемый файл ${APP_DIR}/ADL.Server. Сначала выполни install-adl-server.sh."
[[ -s "$SETTINGS_FILE" ]] || fail "Не найден файл настроек MySQL: ${SETTINGS_FILE}. Сначала выполни install-adl-prerequisites.sh."

settings_owner="$(stat -c '%U' "$SETTINGS_FILE")"
current_user="$(id -un)"
[[ "$settings_owner" == "$current_user" ]] || fail "ADL должен запускаться от '${settings_owner}', текущий пользователь '${current_user}'."

export ADL_DATA_PATH="$DATA_DIR"
export ASPNETCORE_ENVIRONMENT="Production"
export DOTNET_ENVIRONMENT="Production"
export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://0.0.0.0:5080}"

cd "$APP_DIR"
printf 'Запуск ADL Server от пользователя %s\n' "$current_user"
printf 'Данные: %s\n' "$ADL_DATA_PATH"
printf 'Веб-интерфейс: %s\n' "$ASPNETCORE_URLS"
printf 'Для остановки используйте команду ADL> shutdown или Ctrl+C.\n\n'

command -v flock >/dev/null 2>&1 || fail "Не найдена утилита flock (обычно входит в util-linux)."

if command -v mysqladmin >/dev/null 2>&1; then
    printf 'Ожидание MySQL'
    mysql_ready=false
    for _ in $(seq 1 60); do
        if mysqladmin --protocol=tcp --host=127.0.0.1 --silent ping >/dev/null 2>&1; then
            mysql_ready=true
            break
        fi
        printf '.'
        sleep 1
    done
    printf '\n'
    [[ "$mysql_ready" == true ]] || fail "MySQL не ответил за 60 секунд. Проверь: sudo systemctl status mysql"
fi

set +e
flock --nonblock --conflict-exit-code 73 "${DATA_DIR}/adl-server.lock" "${APP_DIR}/ADL.Server" "$@"
status=$?
set -e

if [[ "$status" -eq 73 ]]; then
    fail "ADL Server уже запущен в другом терминале. Второй экземпляр не будет создан."
fi

exit "$status"
