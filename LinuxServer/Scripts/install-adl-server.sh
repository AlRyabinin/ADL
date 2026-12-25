#!/usr/bin/env bash
# Устанавливает ADL Server и пользовательские ярлыки запуска.
# ADL Server работает в интерактивном терминале; systemd-служба ADL не создаётся.
# MySQL остаётся системной службой.
set -Eeuo pipefail

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly PACKAGE_DIR="$(cd -- "${SCRIPT_DIR}/.." && pwd)"
readonly APP_DIR="/opt/adl"
readonly DATA_DIR="/var/lib/adl"
readonly SETTINGS_FILE="${DATA_DIR}/Configuration/database-settings.json"
readonly SERVICE_NAME="adl-server"

INSTALL_USER_ARG=""
AUTOSTART_ARG="prompt"

fail() { printf '\nОШИБКА: %s\n' "$*" >&2; exit 1; }
log() { printf '\n[%s] %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*"; }

while [[ $# -gt 0 ]]; do
    case "$1" in
        --install-user)
            [[ $# -ge 2 ]] || fail "Не задан пользователь после --install-user."
            INSTALL_USER_ARG="$2"
            shift 2
            ;;
        --autostart)
            [[ $# -ge 2 ]] || fail "Не задан параметр после --autostart."
            AUTOSTART_ARG="$2"
            [[ "$AUTOSTART_ARG" =~ ^(yes|no|preserve|prompt)$ ]] || fail "Допустимые значения --autostart: yes, no, preserve, prompt."
            shift 2
            ;;
        -h|--help)
            printf 'Использование: install-adl-server.sh [--install-user USER] [--autostart yes|no|preserve|prompt]\n'
            exit 0
            ;;
        *) fail "Неизвестный параметр: $1" ;;
    esac
done

[[ "$EUID" -eq 0 ]] || fail "Установщик должен выполняться с правами администратора."
command -v setcap >/dev/null 2>&1 || fail "Не найдена команда setcap. Установи пакет libcap2-bin и повтори установку."

if [[ -n "$INSTALL_USER_ARG" ]]; then
    readonly INSTALL_USER="$INSTALL_USER_ARG"
elif [[ -n "${SUDO_USER:-}" && "$SUDO_USER" != "root" ]]; then
    readonly INSTALL_USER="$SUDO_USER"
else
    fail "Не удалось определить обычного пользователя Ubuntu."
fi

id "$INSTALL_USER" >/dev/null 2>&1 || fail "Пользователь Ubuntu '${INSTALL_USER}' не найден."
readonly INSTALL_UID="$(id -u "$INSTALL_USER")"
readonly INSTALL_GROUP="$(id -gn "$INSTALL_USER")"
readonly USER_HOME="$(getent passwd "$INSTALL_USER" | cut -d: -f6)"
[[ -n "$USER_HOME" && -d "$USER_HOME" ]] || fail "Не удалось определить домашний каталог пользователя ${INSTALL_USER}."

[[ -f "${PACKAGE_DIR}/ADL.Server" ]] || fail "Не найден исполняемый файл: ${PACKAGE_DIR}/ADL.Server"
[[ -f "${PACKAGE_DIR}/AdlpdsConfig" ]] || fail "Не найден конфигуратор устройств: ${PACKAGE_DIR}/AdlpdsConfig"
[[ -f "${PACKAGE_DIR}/AdlpDBConfigurator" ]] || fail "Не найден конфигуратор БД: ${PACKAGE_DIR}/AdlpDBConfigurator"
[[ -d "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot" ]] || fail "Не найден каталог wwwroot в пакете."
[[ -f "${PACKAGE_DIR}/Projects/ADL.Server/wwwroot/_content/MudBlazor/MudBlazor.min.css" ]] || fail "В пакете отсутствует CSS MudBlazor."
[[ -d "${PACKAGE_DIR}/Projects/Configurator/Libraries" ]] || fail "Не найдены библиотеки конфигуратора."
[[ -d "${PACKAGE_DIR}/Projects/DBConfigurator/Libraries" ]] || fail "Не найдены библиотеки конфигуратора БД."
[[ -s "$SETTINGS_FILE" ]] || fail "Нет конфигурации MySQL: ${SETTINGS_FILE}. Сначала выполни установку MySQL."
[[ "$(stat -c '%U' "$SETTINGS_FILE")" == "$INSTALL_USER" ]] || fail "Файл настроек БД принадлежит не пользователю ${INSTALL_USER}."

python3 -m json.tool "$SETTINGS_FILE" >/dev/null || fail "Файл настроек MySQL содержит некорректный JSON."
systemctl is-active --quiet mysql || fail "MySQL не запущен. Проверь состояние службы MySQL."

# Нельзя заменять исполняемые файлы, пока интерактивный экземпляр ADL работает.
if [[ -e "${DATA_DIR}/adl-server.lock" ]] && command -v flock >/dev/null 2>&1; then
    flock --nonblock "${DATA_DIR}/adl-server.lock" -c true ||
        fail "ADL Server сейчас запущен. Закрой окно терминала ADL (команда shutdown или Ctrl+C) и повтори установку/обновление."
fi

# Отключаем прежнюю службу ADL, если она была установлена старой версией.
if [[ -f "/etc/systemd/system/${SERVICE_NAME}.service" ]]; then
    log "Отключение прежней systemd-службы ADL Server"
    systemctl disable --now "$SERVICE_NAME" 2>/dev/null || true
    rm -f "/etc/systemd/system/${SERVICE_NAME}.service"
    systemctl daemon-reload
    systemctl reset-failed "$SERVICE_NAME" 2>/dev/null || true
fi

log "Установка файлов ADL Server в ${APP_DIR}"
install -d -o root -g root -m 0755 "$APP_DIR"
install -m 0755 "${PACKAGE_DIR}/ADL.Server" "${APP_DIR}/ADL.Server"
install -m 0755 "${PACKAGE_DIR}/AdlpdsConfig" "${APP_DIR}/AdlpdsConfig"
install -m 0755 "${PACKAGE_DIR}/AdlpDBConfigurator" "${APP_DIR}/AdlpDBConfigurator"

# Заменяются только опубликованные файлы приложений; постоянные данные не затрагиваются.
rm -rf "${APP_DIR}/Projects/ADL.Server" "${APP_DIR}/Projects/Configurator" "${APP_DIR}/Projects/DBConfigurator"
install -d -o root -g root -m 0755 "${APP_DIR}/Projects"
cp -a "${PACKAGE_DIR}/Projects/ADL.Server" "${APP_DIR}/Projects/"
cp -a "${PACKAGE_DIR}/Projects/Configurator" "${APP_DIR}/Projects/"
cp -a "${PACKAGE_DIR}/Projects/DBConfigurator" "${APP_DIR}/Projects/"

for script in run-adl-server.sh open-adl-server-terminal.sh; do
    [[ -f "${SCRIPT_DIR}/${script}" ]] || fail "Не найден вспомогательный скрипт ${script}."
    install -m 0755 "${SCRIPT_DIR}/${script}" "${APP_DIR}/${script}"
done

chown -R root:root "$APP_DIR"
find "${APP_DIR}/Projects" -type d -exec chmod 0755 {} +
find "${APP_DIR}/Projects" -type f -exec chmod 0644 {} +
chmod 0755 "${APP_DIR}/ADL.Server" \
    "${APP_DIR}/AdlpdsConfig" \
    "${APP_DIR}/AdlpDBConfigurator" \
    "${APP_DIR}/run-adl-server.sh" \
    "${APP_DIR}/open-adl-server-terminal.sh"

# L2-захват через libpcap требует CAP_NET_RAW и CAP_NET_ADMIN.
# Права назначаются уже установленному бинарному файлу, чтобы обычный пользователь
# мог запускать ADL без sudo. После обновления файла установщик назначает их заново.
log "Выдача ADL Server прав для L2-захвата пакетов"
setcap 'cap_net_raw,cap_net_admin=eip' "${APP_DIR}/ADL.Server" ||
    fail "Не удалось назначить CAP_NET_RAW и CAP_NET_ADMIN файлу ${APP_DIR}/ADL.Server."
CAPABILITIES="$(getcap "\${APP_DIR}/ADL.Server" || true)"
[[ "$CAPABILITIES" == *"cap_net_raw"* && "$CAPABILITIES" == *"cap_net_admin"* && "$CAPABILITIES" == *"=eip"* ]] ||
    fail "Не удалось проверить права захвата пакетов для ADL Server. Получено: \${CAPABILITIES:-пустой результат}"
printf 'Права L2-захвата: %s\n' "$CAPABILITIES"

log "Настройка постоянных данных для ${INSTALL_USER}"
install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0750 "$DATA_DIR"
for directory in Configuration Database Network Logs Backups; do
    install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0750 "${DATA_DIR}/${directory}"
done
chown -R "${INSTALL_USER}:${INSTALL_GROUP}" "$DATA_DIR"
chmod 0750 "$DATA_DIR" "${DATA_DIR}/Configuration" "${DATA_DIR}/Database" \
    "${DATA_DIR}/Network" "${DATA_DIR}/Logs" "${DATA_DIR}/Backups"
chown "${INSTALL_USER}:${INSTALL_GROUP}" "$SETTINGS_FILE"
chmod 0600 "$SETTINGS_FILE"

log "Создание команд запуска"
ln -sfn "${APP_DIR}/run-adl-server.sh" /usr/local/bin/adl-server
ln -sfn "${APP_DIR}/open-adl-server-terminal.sh" /usr/local/bin/adl-server-window

# Ярлыки трёх приложений в меню GNOME и на рабочем столе.
APPLICATIONS_DIR="${USER_HOME}/.local/share/applications"
DESKTOP_DIR=""
if command -v xdg-user-dir >/dev/null 2>&1; then
    DESKTOP_DIR="$(runuser -u "$INSTALL_USER" -- env HOME="$USER_HOME" xdg-user-dir DESKTOP 2>/dev/null || true)"
fi
[[ -n "$DESKTOP_DIR" ]] || DESKTOP_DIR="${USER_HOME}/Desktop"
install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0755 "$APPLICATIONS_DIR" "$DESKTOP_DIR"

create_launcher() {
    local id="$1" name="$2" comment="$3" executable="$4" icon="$5" category="$6"
    local application_file="${APPLICATIONS_DIR}/${id}.desktop"
    local desktop_shortcut="${DESKTOP_DIR}/${name}.desktop"

    cat > "$application_file" <<DESKTOP
[Desktop Entry]
Version=1.0
Type=Application
Name=${name}
Comment=${comment}
Exec=${executable}
Icon=${icon}
Terminal=false
Categories=${category};
StartupNotify=true
DESKTOP
    chown "$INSTALL_USER:$INSTALL_GROUP" "$application_file"
    chmod 0644 "$application_file"

    install -m 0755 -o "$INSTALL_USER" -g "$INSTALL_GROUP" "$application_file" "$desktop_shortcut"

    # Доверие GVFS устанавливается от имени владельца ярлыка в его графической сессии.
    if command -v gio >/dev/null 2>&1 && [[ -S "/run/user/${INSTALL_UID}/bus" ]]; then
        runuser -u "$INSTALL_USER" -- env \
            HOME="$USER_HOME" \
            XDG_RUNTIME_DIR="/run/user/${INSTALL_UID}" \
            DBUS_SESSION_BUS_ADDRESS="unix:path=/run/user/${INSTALL_UID}/bus" \
            gio set "$desktop_shortcut" metadata::trusted true >/dev/null 2>&1 || true
    fi
}

create_launcher "adl-server" "ADL Server" \
    "Запуск ADL Server в отдельном терминале" \
    "/opt/adl/open-adl-server-terminal.sh" "utilities-terminal" "System;Network"
create_launcher "adl-configurator" "ADL Configurator" \
    "Конфигуратор устройств ADL" \
    "/opt/adl/AdlpdsConfig" "applications-engineering" "Utility"
create_launcher "adl-db-configurator" "ADL DB Configurator" \
    "Конфигуратор базы данных ADL" \
    "/opt/adl/AdlpDBConfigurator" "preferences-system" "Utility"

# Автозапуск только открывает отдельное окно терминала после входа в GNOME.
# Сам ADL по-прежнему не является системной службой.
AUTOSTART_DIR="${USER_HOME}/.config/autostart"
AUTOSTART_FILE="${AUTOSTART_DIR}/adl-server.desktop"
install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0755 "$AUTOSTART_DIR"

if [[ "$AUTOSTART_ARG" == "prompt" ]]; then
    [[ -t 0 ]] || fail "Для запуска без терминала укажи --autostart yes или --autostart no."
    printf '\nАвтоматически открывать терминал ADL после входа в Ubuntu?\n'
    read -r -p "Автозапуск терминала? [Y/n]: " AUTOSTART_ANSWER
    if [[ -z "$AUTOSTART_ANSWER" || "$AUTOSTART_ANSWER" =~ ^[YyДд]$ ]]; then
        AUTOSTART_ARG="yes"
    else
        AUTOSTART_ARG="no"
    fi
fi

if [[ "$AUTOSTART_ARG" == "yes" ]]; then
    cat > "$AUTOSTART_FILE" <<'DESKTOP'
[Desktop Entry]
Version=1.0
Type=Application
Name=ADL Server Console
Comment=Запуск ADL Server после входа в Ubuntu
Exec=/opt/adl/open-adl-server-terminal.sh
Terminal=false
X-GNOME-Autostart-enabled=true
DESKTOP
    chown "$INSTALL_USER:$INSTALL_GROUP" "$AUTOSTART_FILE"
    chmod 0644 "$AUTOSTART_FILE"
elif [[ "$AUTOSTART_ARG" == "no" ]]; then
    rm -f "$AUTOSTART_FILE"
fi

log "Установка завершена"
printf '\nADL Server установлен без systemd-службы.\n'
printf 'Запуск в терминале: adl-server\n'
printf 'Открыть отдельное окно: adl-server-window\n'
if [[ -n "${DESKTOP_SHORTCUT:-}" ]]; then
    printf 'Ярлык рабочего стола: %s\n' "$DESKTOP_SHORTCUT"
else
    printf 'Ярлык рабочего стола: не создавался\n'
fi
printf 'Веб-интерфейс: http://<IP-СЕРВЕРА>:5080\n'
printf 'Постоянные данные: %s\n' "$DATA_DIR"
printf 'MySQL продолжает работать как системная служба.\n'
