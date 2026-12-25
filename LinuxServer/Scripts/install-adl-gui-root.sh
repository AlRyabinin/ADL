#!/usr/bin/env bash
# Привилегированный помощник GUI-установщика. Вызывается только через pkexec.
set -Eeuo pipefail

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly PACKAGE_DIR="$(cd -- "${SCRIPT_DIR}/.." && pwd)"
readonly UID_FROM_POLKIT="${PKEXEC_UID:-}"
readonly CONFIG_FILE="${1:-}"

[[ "$EUID" -eq 0 ]] || { echo "Root privileges required." >&2; exit 1; }
[[ "$UID_FROM_POLKIT" =~ ^[0-9]+$ ]] || { echo "Polkit user identity is missing." >&2; exit 1; }
[[ "$UID_FROM_POLKIT" -ne 0 ]] || { echo "Root desktop sessions are not supported." >&2; exit 1; }

INSTALL_USER="$(getent passwd "$UID_FROM_POLKIT" | cut -d: -f1)"
[[ -n "$INSTALL_USER" ]] || { echo "Could not resolve the desktop user." >&2; exit 1; }
INSTALL_GROUP="$(id -gn "$INSTALL_USER")"
RUNTIME_DIR="/run/user/${UID_FROM_POLKIT}"
[[ -d "$RUNTIME_DIR" ]] || { echo "User runtime directory is unavailable." >&2; exit 1; }
[[ -f "$CONFIG_FILE" && ! -L "$CONFIG_FILE" ]] || { echo "Installer configuration file not found." >&2; exit 1; }
CONFIG_REAL="$(realpath -e "$CONFIG_FILE")"
case "$CONFIG_REAL" in
    "${RUNTIME_DIR}"/*) ;;
    *) echo "Installer configuration must be inside the user's runtime directory." >&2; exit 1 ;;
esac
[[ "$(stat -c '%u' "$CONFIG_FILE")" == "$UID_FROM_POLKIT" ]] || { echo "Installer configuration owner mismatch." >&2; exit 1; }
[[ "$(stat -c '%a' "$CONFIG_FILE")" == "600" ]] || { echo "Unsafe permissions on installer configuration." >&2; exit 1; }

readonly USER_HOME="$(getent passwd "$INSTALL_USER" | cut -d: -f6)"
readonly LOG_FILE="/var/log/adl-installer-${UID_FROM_POLKIT}.log"
readonly PREREQUISITES_SCRIPT="${SCRIPT_DIR}/install-adl-prerequisites.sh"
readonly APPLICATION_SCRIPT="${SCRIPT_DIR}/install-adl-server.sh"

[[ -f "${PACKAGE_DIR}/ADL.Server" ]] || { echo "ADL.Server was not found." >&2; exit 1; }
[[ -d "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot" ]] || { echo "Published wwwroot was not found." >&2; exit 1; }
[[ -f "$PREREQUISITES_SCRIPT" && -f "$APPLICATION_SCRIPT" ]] || { echo "Required installation scripts were not found." >&2; exit 1; }

exec 3>&1
install -o root -g root -m 0600 /dev/null "$LOG_FILE"
exec >>"$LOG_FILE" 2>&1

cleanup() {
    rm -f "$CONFIG_FILE"
    chown "${INSTALL_USER}:${INSTALL_GROUP}" "$LOG_FILE" 2>/dev/null || true
    chmod 0640 "$LOG_FILE" 2>/dev/null || true
}
trap cleanup EXIT

progress() {
    printf '# %s\n' "$1" >&3
    printf '%s\n' "${2:-0}" >&3
}

verify_mysql_adl_setting() {
    local value
    value="$(mysql --protocol=socket --user=root --batch --skip-column-names \
        -e "SELECT @@GLOBAL.log_bin_trust_function_creators;" 2>/dev/null)" || {
        echo "Не удалось проверить настройку MySQL для ADL."
        exit 1
    }

    [[ "$value" == "1" ]] || {
        echo "MySQL не применил log_bin_trust_function_creators=1. Установка ADL остановлена."
        exit 1
    }

    echo "Проверка MySQL пройдена: log_bin_trust_function_creators=1."
}

on_error() {
    local status=$?
    printf '\nГрафическая установка прервана (код %s, строка %s).\n' "$status" "${BASH_LINENO[0]:-unknown}" >> "$LOG_FILE"
    printf '# Ошибка установки. Подготовка журнала...\n' >&3 || true
    exit "$status"
}
trap on_error ERR

python3 -m json.tool "$CONFIG_FILE" >/dev/null
MODE="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["mode"], end="")' "$CONFIG_FILE")"
AUTOSTART="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["autostart"], end="")' "$CONFIG_FILE")"
[[ "$AUTOSTART" =~ ^(yes|no|preserve)$ ]] || { echo "Invalid autostart option."; exit 1; }

if [[ "$MODE" == "install" ]]; then
    progress "Проверка системы и установка MySQL" 10
    bash "$PREREQUISITES_SCRIPT" \
        --install-user "$INSTALL_USER" \
        --config-file "$CONFIG_FILE" \
        --non-interactive

    verify_mysql_adl_setting

    progress "Установка файлов ADL Server" 70
    bash "$APPLICATION_SCRIPT" \
        --install-user "$INSTALL_USER" \
        --autostart "$AUTOSTART"
elif [[ "$MODE" == "update" ]]; then
    progress "Проверка существующей установки" 20
    # Repair the MySQL routine-creator setting on older installations too.
    # This avoids granting the ADL database user the global SUPER privilege.
    progress "Исправление настройки прав MySQL" 35
    bash "$PREREQUISITES_SCRIPT" --install-user "$INSTALL_USER" --repair-mysql
    verify_mysql_adl_setting

    SETTINGS_FILE="/var/lib/adl/Configuration/database-settings.json"
    DATA_DIR="/var/lib/adl"
    [[ -s "$SETTINGS_FILE" ]] || { echo "Existing ADL database settings were not found."; exit 1; }

    SETTINGS_OWNER_UID="$(stat -c '%u' "$SETTINGS_FILE")"
    INSTALL_UID="$(id -u "$INSTALL_USER")"
    if [[ "$SETTINGS_OWNER_UID" != "$INSTALL_UID" ]]; then
        # Migration from the previous system-service layout, where the
        # persistent ADL data was owned by the dedicated Linux account 'adl'.
        LEGACY_ADL_UID="$(id -u adl 2>/dev/null || true)"
        if [[ -n "$LEGACY_ADL_UID" && "$SETTINGS_OWNER_UID" == "$LEGACY_ADL_UID" ]]; then
            progress "Остановка старой службы и перенос прав данных текущему пользователю" 45
            systemctl disable --now adl-server.service 2>/dev/null || true
            chown -R "${INSTALL_USER}:${INSTALL_GROUP}" "$DATA_DIR"
            chmod 0750 "$DATA_DIR" \
                "$DATA_DIR/Configuration" "$DATA_DIR/Database" \
                "$DATA_DIR/Network" "$DATA_DIR/Logs" "$DATA_DIR/Backups"
            chown "${INSTALL_USER}:${INSTALL_GROUP}" "$SETTINGS_FILE"
            chmod 0600 "$SETTINGS_FILE"
        else
            echo "Existing ADL data belongs to a different user. Update was cancelled to protect its data."
            exit 1
        fi
    fi

    progress "Обновление файлов ADL Server. База и данные сохраняются." 65
    bash "$APPLICATION_SCRIPT" \
        --install-user "$INSTALL_USER" \
        --autostart preserve
else
    echo "Unknown installation mode: ${MODE}"
    exit 1
fi

progress "Завершение установки" 100
printf '\nУстановка успешно завершена.\n'
