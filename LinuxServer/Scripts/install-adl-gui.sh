#!/usr/bin/env bash
# Графический установщик ADL Server для Ubuntu Desktop.
# Не требует ввода команд в терминале. Привилегированные действия выполняются через pkexec.
set -Eeuo pipefail

# GTK/GLib requires valid UTF-8 strings in its process environment. Remove only
# environment entries containing invalid byte sequences before starting Zenity/Polkit.
if command -v python3 >/dev/null 2>&1; then
    while IFS= read -r -d '' invalid_name; do
        unset "$invalid_name" 2>/dev/null || true
    done < <(python3 - <<'PY'
import os
import sys
for key, value in os.environb.items():
    try:
        key.decode("utf-8", errors="strict")
        value.decode("utf-8", errors="strict")
    except UnicodeDecodeError:
        sys.stdout.buffer.write(key + bytes([0]))
PY
)
fi
# Ubuntu provides the C.UTF-8 locale; keep GTK messages and installer text UTF-8.
export LANG=C.UTF-8
export LC_ALL=C.UTF-8

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly PACKAGE_DIR="$(cd -- "${SCRIPT_DIR}/.." && pwd)"
readonly ROOT_HELPER="${SCRIPT_DIR}/install-adl-gui-root.sh"
readonly SETTINGS_FILE="/var/lib/adl/Configuration/database-settings.json"

GUI_LOG="/var/log/adl-installer-$(id -u).log"
AUTH_ERROR=""
CONFIG_FILE=""

cleanup() {
    [[ -n "$CONFIG_FILE" && -f "$CONFIG_FILE" ]] && rm -f "$CONFIG_FILE"
    [[ -n "$AUTH_ERROR" && -f "$AUTH_ERROR" ]] && rm -f "$AUTH_ERROR"
}
trap cleanup EXIT

show_error() {
    zenity --error --title="Установка ADL Server" --width=480 --text="$1" 2>/dev/null || true
}

[[ "$EUID" -ne 0 ]] || { echo "Графический установщик нельзя запускать от root." >&2; exit 1; }
command -v zenity >/dev/null 2>&1 || { echo "Не найден Zenity. На Ubuntu Desktop установщик требует пакет zenity." >&2; exit 1; }
command -v pkexec >/dev/null 2>&1 || { show_error "Не найден Polkit (pkexec). Установите штатные компоненты Ubuntu Desktop."; exit 1; }
command -v python3 >/dev/null 2>&1 || { show_error "Не найден Python 3. Он нужен для безопасной подготовки настроек установки."; exit 1; }
[[ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]] || { show_error "Установщик нужно запускать из графической сессии Ubuntu Desktop."; exit 1; }
[[ -f "${PACKAGE_DIR}/ADL.Server" ]] || { show_error "В комплекте не найден исполняемый файл ADL.Server."; exit 1; }
[[ -d "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot" ]] || { show_error "В комплекте не найден каталог веб-файлов wwwroot."; exit 1; }
[[ -f "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot/_content/MudBlazor/MudBlazor.min.css" ]] || { show_error "В комплекте отсутствует CSS MudBlazor."; exit 1; }
[[ -f "$ROOT_HELPER" ]] || { show_error "Не найден привилегированный компонент графического установщика."; exit 1; }

# GLib's D-Bus string arguments must be UTF-8. Reject package paths that
# contain undecodable filesystem bytes instead of failing later inside Polkit.
if ! python3 - "$SCRIPT_DIR" "$PACKAGE_DIR" <<'PY'
import os
import sys
for path in sys.argv[1:]:
    try:
        os.fsencode(path).decode("utf-8", errors="strict")
    except UnicodeDecodeError:
        print("Путь к установщику содержит символы, не являющиеся UTF-8. Переместите пакет ADL в каталог с корректным UTF-8 именем.", file=sys.stderr)
        raise SystemExit(1)
PY
then
    show_error "Путь к установщику содержит некорректную UTF-8 последовательность. Переместите пакет ADL в обычный каталог пользователя и повторите запуск."
    exit 1
fi

if [[ -z "${XDG_RUNTIME_DIR:-}" || ! -d "$XDG_RUNTIME_DIR" ]]; then
    show_error "Не удалось определить временный защищённый каталог пользовательской сессии. Войдите в Ubuntu Desktop и повторите запуск."
    exit 1
fi

MODE="install"
AUTOSTART="no"
DB_NAME=""
DB_USER=""
DB_PASSWORD=""

# A previous system-service installation may have /var/lib/adl owned by
# the dedicated 'adl' account. In that case the desktop user cannot inspect
# the settings file, but the data directory itself is visible in /var/lib.
EXISTING_INSTALLATION="false"
if [[ -s "$SETTINGS_FILE" ]] || { [[ -d /var/lib/adl ]] && [[ ! -x /var/lib/adl ]]; }; then
    EXISTING_INSTALLATION="true"
fi

if [[ "$EXISTING_INSTALLATION" == "true" ]]; then
    if ! zenity --question --title="ADL уже установлен" --width=500 \
        --text="Обнаружены существующие данные ADL.\\n\\nОбновить только файлы приложения? База MySQL, настройки и пользовательские данные будут сохранены. Если это старая установка как системная служба, права на данные будут перенесены текущему пользователю Ubuntu." \
        --ok-label="Обновить приложение" --cancel-label="Отмена"; then
        exit 0
    fi
    MODE="update"
    AUTOSTART="preserve"
else
    FORM_RESULT=""
    FORM_RESULT="$(zenity --forms \
        --title="Установка ADL Server" \
        --width=560 \
        --text="Введите параметры новой базы MySQL.\\nПустые имена будут заменены значениями по умолчанию." \
        --separator='|' \
        --add-entry="Имя базы данных (по умолчанию adl_server_db)" \
        --add-entry="Пользователь MySQL (по умолчанию adl_server_user)" \
        --add-password="Пароль MySQL" \
        --add-password="Повторите пароль")" || exit 0

    IFS='|' read -r DB_NAME DB_USER PASSWORD1 PASSWORD2 <<< "$FORM_RESULT"
    DB_NAME="${DB_NAME:-adl_server_db}"
    DB_USER="${DB_USER:-adl_server_user}"
    unset FORM_RESULT

    [[ "$DB_NAME" =~ ^[A-Za-z][A-Za-z0-9_]{0,63}$ ]] || { show_error "Недопустимое имя базы данных. Используйте латинские буквы, цифры и _, имя должно начинаться с буквы, максимум 64 символа."; exit 1; }
    [[ "$DB_USER" =~ ^[A-Za-z][A-Za-z0-9_]{0,31}$ ]] || { show_error "Недопустимое имя пользователя MySQL. Используйте латинские буквы, цифры и _, имя должно начинаться с буквы, максимум 32 символа."; exit 1; }
    [[ "$PASSWORD1" == "$PASSWORD2" ]] || { show_error "Пароли не совпадают."; exit 1; }
    [[ ${#PASSWORD1} -ge 5 && ${#PASSWORD1} -le 128 ]] || { show_error "Пароль должен содержать от 5 до 128 символов."; exit 1; }
    [[ "$PASSWORD1" =~ ^[A-Za-z0-9._!@%+=:,?-]+$ ]] || { show_error "Пароль содержит недопустимые символы. Разрешены латинские буквы, цифры и . _ ! @ % + = : , ? -"; exit 1; }
    [[ "$PASSWORD1" =~ [A-Z] && "$PASSWORD1" =~ [a-z] && "$PASSWORD1" =~ [0-9] ]] || { show_error "Пароль должен содержать заглавную букву, строчную букву и цифру."; exit 1; }

    if zenity --question --title="Автозапуск ADL" --width=500 \
        --text="Автоматически открывать терминал ADL Server после входа пользователя в Ubuntu?\\n\\nСам сервер будет работать в отдельном окне терминала, а не как системная служба." \
        --ok-label="Да" --cancel-label="Нет"; then
        AUTOSTART="yes"
    else
        AUTOSTART="no"
    fi

    if ! zenity --question --title="Подтверждение установки" --width=520 \
        --text="Будет установлено:\\n\\n• MySQL Server и Python 3\\n• новая база: ${DB_NAME}\\n• пользователь MySQL: ${DB_USER}\\n• ADL Server в /opt/adl\\n• данные и настройки в /var/lib/adl\\n• ярлык запуска ADL Server\\n\\nMySQL будет работать как системная служба. ADL Server будет запускаться в интерактивном терминале.\\n\\nДля установки потребуется пароль администратора Ubuntu." \
        --ok-label="Установить" --cancel-label="Отмена"; then
        exit 0
    fi
fi

CONFIG_FILE="$(mktemp "${XDG_RUNTIME_DIR}/adl-installer-XXXXXX.json")"
chmod 0600 "$CONFIG_FILE"

if [[ "$MODE" == "install" ]]; then
    printf '%s\\0' "$MODE" "$DB_NAME" "$DB_USER" "$PASSWORD1" "$AUTOSTART" |
        python3 -c '
import json, os, sys
values = sys.stdin.buffer.read().split(bytes([0]))
if len(values) != 6:
    raise SystemExit("Invalid installer form data")
mode, db_name, db_user, password, autostart = [v.decode("utf-8") for v in values[:5]]
config = {"mode": mode, "db_name": db_name, "db_user": db_user, "db_password": password, "autostart": autostart}
with open(sys.argv[1], "w", encoding="utf-8") as stream:
    json.dump(config, stream)
' "$CONFIG_FILE"
    unset PASSWORD1 PASSWORD2 DB_PASSWORD
else
    printf '%s\\0' "$MODE" "$AUTOSTART" |
        python3 -c '
import json, sys
values = sys.stdin.buffer.read().split(bytes([0]))
mode, autostart = [v.decode("utf-8") for v in values[:2]]
with open(sys.argv[1], "w", encoding="utf-8") as stream:
    json.dump({"mode": mode, "autostart": autostart}, stream)
' "$CONFIG_FILE"
fi

chmod 0600 "$CONFIG_FILE"
AUTH_ERROR="$(mktemp "${XDG_RUNTIME_DIR}/adl-installer-auth-XXXXXX.log")"

set +e
pkexec /bin/bash "$ROOT_HELPER" --config-file "$CONFIG_FILE" \
    2>"$AUTH_ERROR" |
    zenity --progress --title="Установка ADL Server" --width=540 \
        --pulsate --no-cancel --auto-close \
        --text="Подготовка установки...\\nНе выключайте компьютер до завершения." \
        --percentage=0
PIPE_STATUS=("${PIPESTATUS[@]}")
set -e
ROOT_STATUS="${PIPE_STATUS[0]:-1}"

rm -f "$CONFIG_FILE"
CONFIG_FILE=""

if [[ "$ROOT_STATUS" -ne 0 ]]; then
    if [[ -s "$AUTH_ERROR" ]]; then
        show_error "Не удалось выполнить административную операцию.\\n\\n$(cat "$AUTH_ERROR")"
    elif [[ -s "$GUI_LOG" ]]; then
        zenity --text-info --title="Журнал установки ADL" --width=900 --height=600 \
            --filename="$GUI_LOG" --ok-label="Закрыть" 2>/dev/null || true
    else
        show_error "Установка не завершилась. Повторите запуск установщика или обратитесь к администратору."
    fi
    exit "$ROOT_STATUS"
fi

IP_ADDRESSES="$(hostname -I 2>/dev/null | xargs || true)"
[[ -n "$IP_ADDRESSES" ]] || IP_ADDRESSES="не удалось определить автоматически"
REBOOT_NOTE=""
[[ ! -f /var/run/reboot-required ]] || REBOOT_NOTE=$'\\n\\nUbuntu рекомендует перезагрузить компьютер.'
zenity --info --title="ADL Server установлен" --width=540 \
    --text="Установка завершена.\\n\\nADL Server можно запустить ярлыком «ADL Server» на рабочем столе или через меню приложений.\\n\\nВеб-интерфейс: http://IP-АДРЕС-СЕРВЕРА:5080\\nIP-адреса компьютера: ${IP_ADDRESSES}\\n\\nMySQL работает как системная служба. Сам ADL Server запускается в интерактивном терминале.${REBOOT_NOTE}" \
    --ok-label="Готово"
