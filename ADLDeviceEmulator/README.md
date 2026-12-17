# ADL Device Emulator (Avalonia)

Сетевой эмулятор нескольких устройств ADLPDS. Интерфейс переписан с WinForms на **Avalonia UI 12**, поэтому приложение работает в Ubuntu (X11/Wayland через XWayland), а также в Windows и macOS. Протокол (`Protocol/`), модели (`Models/`) и сетевая часть (`Runtime/`) остались прежними.

Функциональность не изменилась: периодическая рассылка `COMMAND_STATUS`, ответы на `GET_STATUS` / `GET_PARAM` / `SET_PARAM`, multicast и IGMP-подписки, несколько устройств с отдельными UDP-портами, сохранение в `devices.json`. Подробности по профилям (`IKB`, `PU`, `PU24`, `INDIGATE`) и границам первой версии — как в прежнем README: это эмулятор протокола конфигуратора, а не эмулятор микроконтроллера.

## Запуск в Ubuntu

Нужен .NET 10 SDK (пакет `dotnet-sdk-10.0` или установка с dot.net).

```bash
cd ADLDeviceEmulator
dotnet run
```

Самодостаточная сборка для раздачи:

```bash
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o publish
./publish/ADLDeviceEmulator
```

## Сеть и брандмауэр

1. В эмуляторе выбери локальный интерфейс (в Linux имена вида `enp3s0`, `wlp2s0`) и адрес назначения `STATUS` (по умолчанию `255.255.255.255:20000`).
2. Открой UDP-порты устройств и порт конфигуратора, если включён `ufw`:

   ```bash
   sudo ufw allow 21001:21004/udp
   sudo ufw allow 20000/udp
   ```
3. Для проверки на одной машине выбери `lo` / `127.0.0.1` и укажи его же адресом назначения `STATUS`.

## Что изменилось по сравнению с WinForms-версией

- **Привязка сокета.** В Linux сокет, привязанный к конкретному IP, не получает broadcast- и multicast-пакеты. Поэтому в `Runtime/VirtualDeviceServer.cs` на Linux устройство слушает свой UDP-порт на всех адресах (`0.0.0.0:порт`), а исходящий multicast направляется через выбранный интерфейс (`MulticastInterface`). В Windows поведение прежнее.
- **Расположение `devices.json`.** Если файл уже лежит рядом с программой, используется он. Иначе файл создаётся в `~/.config/ADLDeviceEmulator/devices.json`, потому что каталог установки в Linux обычно недоступен для записи.
- **Окна сообщений и выбор файла.** `MessageBox` и `OpenFileDialog` заменены окнами Avalonia (`Dialogs.cs`, `StorageProvider`).
- **«Параметры протокола».** Вместо `PropertyGrid` (в Avalonia его нет) поля строятся автоматически по свойствам `VirtualDeviceParameters`, с группировкой по `[Category]`.
- **Таблица устройств.** Состояние «Запущено/Остановлено» берётся из `DeviceRow` (вместо `CellFormatting`).

## Структура

| Файл | Назначение |
|---|---|
| `MainWindow.axaml(.cs)` | Главное окно: список устройств, управление, журнал |
| `DeviceEditorWindow.axaml(.cs)` | Создание и изменение профиля устройства |
| `DevicePartsWindow.axaml(.cs)` | Выбор раздела состава устройства |
| `DevicePartEditorWindow.axaml(.cs)` | Редактор разделов (таблицы и параметры протокола) |
| `DeviceRow.cs`, `Dialogs.cs` | Строка таблицы и окна сообщений |

XAML-окна редактируются в Visual Studio, Rider или VS Code (расширение Avalonia) через предпросмотр XAML.
