#!/usr/bin/env bash
# Публикует ADL.Server для Linux x64 и формирует комплект графической установки.
set -Eeuo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
SERVER_PROJECT="$ROOT/ADL.Server/ADL.Server.csproj"
DESKTOP_PROJECTS=(
    "AdlpdsConfig|AdlpdsConfig"
    "AdlpDBConfigurator|AdlpDBConfigurator"
    "ADLDeviceEmulator|ADLDeviceEmulator"
)
LINUX_SERVER_DIR="$ROOT/LinuxServer"
OUTPUT_DIR="${1:-$ROOT/release/ADL-Linux-x64}"
TEMP_DIR="$ROOT/.build-temp/linux-server"
CONTENT_DIR="$OUTPUT_DIR/Projects/ADL.Server"
SETUP_DIR="$OUTPUT_DIR/Setup"

log() { printf '\n[%s] %s\n' "$(date '+%H:%M:%S')" "$*"; }
fail() { printf '\nОШИБКА: %s\n' "$*" >&2; exit 1; }

command -v dotnet >/dev/null 2>&1 || fail "Не найден .NET SDK 10 или 11."
[[ -f "$SERVER_PROJECT" ]] || fail "Не найден проект: $SERVER_PROJECT"
SDK_VERSION="$(dotnet --version)"
SDK_MAJOR="${SDK_VERSION%%.*}"
[[ "$SDK_MAJOR" =~ ^[0-9]+$ && "$SDK_MAJOR" -ge 10 ]] || fail "Требуется .NET SDK 10 или новее, обнаружен $SDK_VERSION"

REQUIRED_FILES=(
    "$LINUX_SERVER_DIR/Launcher/install-adl"
    "$LINUX_SERVER_DIR/Launcher/install-adl.c"
    "$LINUX_SERVER_DIR/Scripts/install-adl-gui.sh"
    "$LINUX_SERVER_DIR/Scripts/install-adl-gui-root.sh"
    "$LINUX_SERVER_DIR/Scripts/install-adl-prerequisites.sh"
    "$LINUX_SERVER_DIR/Scripts/install-adl-server.sh"
    "$LINUX_SERVER_DIR/Scripts/run-adl-server.sh"
    "$LINUX_SERVER_DIR/Scripts/run-adl-server-session.sh"
    "$LINUX_SERVER_DIR/Scripts/open-adl-server-terminal.sh"
    "$LINUX_SERVER_DIR/README.md"
    "$LINUX_SERVER_DIR/Documentation/INSTALLATION-GUIDE-RU.md"
)
for file in "${REQUIRED_FILES[@]}"; do
    [[ -f "$file" ]] || fail "Не найден обязательный файл: $file"
done

log "Очистка предыдущей публикации"
rm -rf "$OUTPUT_DIR" "$TEMP_DIR"
mkdir -p "$OUTPUT_DIR" "$CONTENT_DIR" "$TEMP_DIR" "$SETUP_DIR" "$OUTPUT_DIR/Projects"

log "Публикация ADL.Server для linux-x64 (.NET $SDK_VERSION)"
dotnet publish "$SERVER_PROJECT" \
    --configuration Release \
    --runtime linux-x64 \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    --output "$TEMP_DIR"

[[ -f "$TEMP_DIR/ADL.Server" ]] || fail "Публикация не создала ADL.Server"
[[ -d "$TEMP_DIR/wwwroot" ]] || fail "Публикация не содержит wwwroot"

log "Копирование исполняемого файла и веб-ресурсов"
install -m 0755 "$TEMP_DIR/ADL.Server" "$OUTPUT_DIR/ADL.Server"
cp -a "$TEMP_DIR/." "$CONTENT_DIR/"
rm -f "$CONTENT_DIR/ADL.Server"
rm -rf "$CONTENT_DIR/data"
rm -f "$CONTENT_DIR/database-settings.json"

[[ -f "$CONTENT_DIR/appsettings.json" ]] || fail "В публикации отсутствует appsettings.json"

log "Публикация настольных приложений Avalonia для linux-x64"
for entry in "${DESKTOP_PROJECTS[@]}"; do
    IFS='|' read -r project_name executable_name <<< "$entry"
    project_file="$ROOT/$project_name/$project_name.csproj"
    app_temp="$TEMP_DIR/$project_name"
    app_output="$OUTPUT_DIR/Projects/$project_name"

    [[ -f "$project_file" ]] || fail "Не найден проект: $project_file"
    mkdir -p "$app_temp" "$app_output"

    log "Публикация $project_name"
    dotnet publish "$project_file" \\
        --configuration Release \\
        --runtime linux-x64 \\
        --self-contained true \\
        -p:UseAppHost=true \\
        -p:DebugType=None \\
        -p:DebugSymbols=false \\
        --output "$app_temp"

    [[ -f "$app_temp/$executable_name" ]] || fail "Не найден исполняемый файл $project_name/$executable_name"
    cp -a "$app_temp/." "$app_output/"
    chmod 0755 "$app_output/$executable_name"
done
[[ -f "$CONTENT_DIR/wwwroot/_content/MudBlazor/MudBlazor.min.css" ]] || fail "Не найден статический ресурс MudBlazor"

log "Копирование графического установщика, runtime-скриптов и Markdown-документации"
install -m 0755 "$LINUX_SERVER_DIR/Launcher/install-adl" "$OUTPUT_DIR/install-adl"
install -m 0644 "$LINUX_SERVER_DIR/README.md" "$OUTPUT_DIR/README.md"

install -m 0755 "$LINUX_SERVER_DIR/Scripts/install-adl-gui.sh" "$SETUP_DIR/install-adl-gui.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/install-adl-gui-root.sh" "$SETUP_DIR/install-adl-gui-root.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/install-adl-prerequisites.sh" "$SETUP_DIR/install-adl-prerequisites.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/install-adl-server.sh" "$SETUP_DIR/install-adl-server.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/run-adl-server.sh" "$SETUP_DIR/run-adl-server.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/run-adl-server-session.sh" "$SETUP_DIR/run-adl-server-session.sh"
install -m 0755 "$LINUX_SERVER_DIR/Scripts/open-adl-server-terminal.sh" "$SETUP_DIR/open-adl-server-terminal.sh"
install -m 0644 "$LINUX_SERVER_DIR/Documentation/INSTALLATION-GUIDE-RU.md" "$SETUP_DIR/INSTALLATION-GUIDE-RU.md"

log "Публикация завершена"
printf 'Каталог: %s\n' "$OUTPUT_DIR"
printf 'Графический установщик: %s/install-adl\n' "$OUTPUT_DIR"
printf 'Файлы приложения: %s\n' "$CONTENT_DIR"
printf 'Файлы установки: %s\n' "$SETUP_DIR"
