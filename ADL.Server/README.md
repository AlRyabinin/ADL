# ADL.Server

Веб-сервер конфигуратора ADL на ASP.NET Core / Blazor Server / MudBlazor.

## Требования

- .NET 10 SDK или Runtime (в зависимости от способа запуска)
- Windows x64 или Linux x64 (первая Linux-публикация)
- Сетевой доступ сервера к устройствам ADL

## Запуск из исходников

```bash
dotnet restore
dotnet run --project ADL.Server.csproj
```

По умолчанию веб-интерфейс слушает `http://0.0.0.0:5080`.

## Публикация

Framework-dependent:

```bash
dotnet publish ADL.Server.csproj -c Release -o publish
```

Self-contained для Windows x64:

```bash
dotnet publish ADL.Server.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/win-x64
```

Self-contained для Linux x64 с подготовкой комплекта, включая systemd и установочный скрипт:

```bash
./publish-linux.sh
```

На Windows можно выполнить `publish-linux.ps1` из PowerShell. Для установки сформированного пакета на Ubuntu используется `Setup/install-adl-server.sh`.

Для ручной публикации:

```bash
dotnet publish ADL.Server.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
```

## Платформа и СУБД

Для нового Linux-сервера целевая конфигурация — Ubuntu Desktop 26.04 LTS x86_64, .NET 10 LTS и MySQL Community Server 8.4 LTS. MySQL устанавливается отдельно от ADL Server и слушает только `127.0.0.1:3306`.

Для EF Core 10 используется `Microting.EntityFrameworkCore.MySql`. Настольные приложения (`AdlpdsConfig`, `AdlpDBConfigurator`, `ADLDeviceEmulator`) переписаны на Avalonia UI и работают в Windows и Linux; в публикацию ADL.Server они не входят.

## Постоянные данные

Файлы, которые должны сохраняться при обновлении приложения, хранятся отдельно от каталога публикации:

- Windows: `%ProgramData%\ADL` (обычно `C:\ProgramData\ADL`).
- Linux: `/var/lib/adl`.
- Для разработки: `ADL.Server/data`.

Структура каталога данных:

```text
ADL/
├── Configuration/       # database-settings.json
├── Network/             # networksettings.json
├── Logs/
└── Backups/
```

Корневой каталог можно переопределить переменной окружения `ADL_DATA_PATH`. Например, на Windows:

```powershell
$env:ADL_DATA_PATH = 'D:\ADL-Data'
```

При первом запуске существующие `database-settings.json` и `data/networksettings.json` копируются из старой структуры в новый каталог данных, если целевые файлы ещё не существуют. Исходные файлы не удаляются.

## Конфигурация

Параметры веб-сервера находятся в `appsettings.json`. Их можно переопределять переменными окружения ASP.NET Core, например:

```bash
ASPNETCORE_URLS=http://0.0.0.0:5080
AdlNetwork__Ip=0.0.0.0
AdlNetwork__Block=1
AdlNetwork__Enabled=true
```

Настройки базы данных находятся вне каталога публикации в `Configuration/database-settings.json`. Для первоначальной настройки скопируйте опубликованный `database-settings.example.json` в каталог данных как `Configuration/database-settings.json`, затем задайте параметры MySQL и замените `CHANGE_ME` на пароль отдельного пользователя БД. В шаблоне включено применение EF Core migrations при запуске. Не храните заполненный `database-settings.json` в публикуемом комплекте или системе контроля версий.

ADL.Server и общие репозитории ADL используют MySQL как единственную СУБД. SQLite-провайдер, локальная SQLite-схема и автоматическое копирование файла `adl.db` удалены. Существующие SQLite-файлы не удаляются, но их данные необходимо перенести в MySQL отдельно до обновления сервера; автоматического импорта нет.

## Сетевые требования

- Разрешить входящий TCP на порт 5080 (или выбранный HTTP-порт) для браузеров.
- Разрешить UDP-трафик, используемый протоколом ADL, между сервером и устройствами.
- На Linux запускать процесс с правами, достаточными для использования выбранного UDP-порта.
- Для Docker/контейнера discovery/broadcast может требовать `network_mode: host` (Linux) или отдельной настройки UDP-портов и broadcast.

## Текущее состояние переноса

Реализованы хост ASP.NET Core, MudBlazor, общая singleton-сессия сетевого ядра ADL, страница обзора, список обнаруженных устройств, health endpoint и API `GET /api/devices`.

Редакторы PU/Exec/NetGate, идентификация SID/UUID, multicast, прошивки, резервные копии и операции с БД ещё не перенесены в веб-компоненты. Полнофункциональным остаётся настольный конфигуратор `AdlpdsConfig` (Avalonia).
