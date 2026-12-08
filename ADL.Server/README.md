# ADL.Server

Веб-сервер конфигуратора ADL на ASP.NET Core / Blazor Server / MudBlazor.

## Требования

- .NET 8 SDK или Runtime (в зависимости от способа запуска)
- Windows x64 или Linux x64/ARM64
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

Self-contained для Linux x64:

```bash
dotnet publish ADL.Server.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o publish/linux-x64
```

Self-contained для Linux ARM64:

```bash
dotnet publish ADL.Server.csproj -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o publish/linux-arm64
```

## Конфигурация

Параметры находятся в `appsettings.json`. Их также можно переопределять переменными окружения ASP.NET Core, например:

```bash
ASPNETCORE_URLS=http://0.0.0.0:5080
AdlNetwork__Ip=0.0.0.0
AdlNetwork__Block=1
AdlNetwork__Enabled=true
Database__Provider=SQLite
```

Для MySQL задайте `Database__Provider=MySQL` и `ConnectionStrings__Adl`.
SQLite по умолчанию хранится в каталоге `data/adl.db`.

## Сетевые требования

- Разрешить входящий TCP на порт 5080 (или выбранный HTTP-порт) для браузеров.
- Разрешить UDP-трафик, используемый протоколом ADL, между сервером и устройствами.
- На Linux запускать процесс с правами, достаточными для использования выбранного UDP-порта.
- Для Docker/контейнера discovery/broadcast может требовать `network_mode: host` (Linux) или отдельной настройки UDP-портов и broadcast.

## Текущее состояние переноса

Реализованы хост ASP.NET Core, MudBlazor, общая singleton-сессия сетевого ядра ADL, страница обзора, список обнаруженных устройств, health endpoint и API `GET /api/devices`.

Редакторы PU/Exec/NetGate, идентификация SID/UUID, multicast, прошивки, резервные копии и операции с БД ещё не перенесены в веб-компоненты. Существующий WinForms-проект не изменён.
