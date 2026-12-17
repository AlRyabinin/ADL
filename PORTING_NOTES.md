# Перенос ADL на Avalonia: что сделано и что проверить

## Состав архива
| Папка | Что это |
|---|---|
| `AdlpdsConfig` | Конфигуратор устройств (бывший WinForms, около 40 форм) — **перенесён полностью** |
| `AdlpDBConfigurator` | Настройка подключения к БД — перенесён |
| `ADLDeviceEmulator` | Эмулятор устройств — перенесён |
| `AdlpLib` | Библиотека, три небольшие правки под Linux (см. ниже) |

Все проекты целятся в `net10.0` (без `-windows`), UI — Avalonia 12.

## Правки в AdlpLib (для Linux)
1. `Network/UDPSocket.cs` — на Linux сокет слушает порт на всех адресах (`0.0.0.0:порт`). Привязка к конкретному IP не принимает broadcast-пакеты, а устройства рассылают STATUS именно ими.
2. `Network/NetworkSelector.cs` — список интерфейсов строится по сетевым адаптерам. В Ubuntu `Dns.GetHostAddresses(Dns.GetHostName())` обычно возвращает только `127.0.1.1`, и реальный адрес в локальной сети не находился.
3. `Configuration/Application/AppConfigService.cs` — на Linux `ConfigDirectory` указывает в `~/.config/ADL/...`: `CommonApplicationData` там это `/usr/share`, куда нельзя писать без root.

## Как устроен перенос AdlpdsConfig
- `Service/AdlpdsService.cs`, `Controls/Database/DeviceViews.cs`, `ViewHeaders.cs`, `Controls/DevicesGroup/DeviceRow.cs` — без изменений логики (в сервисе только каталоги `backups`/`firmware`: в Linux, если их нет рядом с программой, используется `~/.local/share/AdlpdsConfig`).
- `MessageBox`, `CenteredMessageBox` (Win32-хуки) → `Utils/Dialogs.cs` (`Message`, `Confirm`, `Prompt`).
- `OpenFileDialog`/`SaveFileDialog` → `Utils/FileDialogs.cs` (на основе `StorageProvider`).
- `DataGridView` → `Controls/EditableGrid.cs`: явные колонки, кнопки «Добавить»/«Удалить» (строки-заготовки для новой записи в Avalonia нет), колонка с выпадающим списком.
- Небольшие диалоги (`fNameDialog`, `fUuidDialog`, `fMacDialog`, `fNetDialog`, `fNetSelectDialog`, `GroupNameDialog`, `fDeviceIdentityDialog`, `ConveyorPropertiesForm`) строятся в коде на базе `DialogWindow`. Для `fMain` и `miDevicesGroup` есть `.axaml`.
- Модальные диалоги теперь `await dlg.ShowDialog<bool>(this)`, поэтому методы стали `async`.
- Колбэки службы приходят из сетевого потока: везде возвращаются в UI через `Dispatcher.UIThread.Post` (вместо `BeginInvoke`).
- `Timer` → `DispatcherTimer`; `ListView` главного окна → `DataGrid` со строками `DeviceListRow`.
- `MaskedTextBox` для SN (`ListUuidManagerForm`) → обычное поле: принимается полный формат `SN :NNN-NNNN-NNNNNN` или 13 цифр.
- Выбор сетевого интерфейса при первом запуске показывается после открытия главного окна, а не в конструкторе.
- `config.yaml` — рядом с программой, если уже есть, иначе `~/.config/AdlpdsConfig/config.yaml`.

## Отличия в поведении
- Таблицы «Группы», «Картины», «Кнопки», «Потоки» в `fConfSaver` только для просмотра (как и в WinForms-версии); таблицы в редакторах (`EditDeviceParametersForm`, `EditPuParametersForm`, `EditNetGateParametersForm`, `fPuEditor`, `fExecEditor`) редактируются, добавление и удаление строк — кнопками.
- В таблице устройств главного окна колонка Backup не подкрашивается зелёным/серым.
- Конвейеры NetGate в таблице только для просмотра: правка — двойным щелчком или кнопкой «Свойства конвейера…».
- Проверка полей `Mac/Ip/Mask` в `EditDeviceParametersForm` выполняется при сохранении, а не при уходе фокуса с поля.
- `AdlpDBConfigurator`: флажок «Вход по учётной записи Windows» скрыт вне Windows.

## Не проверялось сборкой
В среде, где писался код, нет .NET SDK и нет доступа к NuGet, поэтому проекты не компилировались и не запускались. Я проверил только корректность XML всех `.axaml`, соответствие `x:Name` коду, баланс скобок и отсутствие остатков WinForms API. Ожидай небольших правок при первой сборке. Особенно проверь:
1. Версии пакетов в `.csproj` (Avalonia 12.1.3, DataGrid 12.1.2), при необходимости подними до актуальных 12.x.
2. Путь темы DataGrid в `App.axaml`: `avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml`.
3. Места с API Avalonia, которые я писал по памяти: `EditableGrid.AddCombo` (колонка-шаблон с `ComboBox`), `DataGrid.CommitEdit()`, `ShowOverwritePrompt` в `FilePickerSaveOptions`.
4. Работу UDP на реальной сети: broadcast-приём в Linux, брандмауэр (`ufw allow 20000/udp` и порты устройств).

## Как подключить в репозиторий ADL
Замени папки `AdlpdsConfig`, `AdlpDBConfigurator`, `ADLDeviceEmulator` и `AdlpLib` содержимым этого архива. Старые `*.Designer.cs`, `*.resx`, `*.csproj.user` и `Properties/launchSettings.json` убраны осознанно.
