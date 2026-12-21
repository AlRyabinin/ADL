# PixelGate / INDIGATE: параметры конфигурации ADLPDS 7

Профиль гейта **INDIGATE** (`pixelgate`, 4 gate-конвейера, 20 каналов
пиксельгейта, 128 групп) для `GET_PARAM` / `SET_PARAM` и backup. Источник —
`devices/gates/pixelgate`; live-проверка начата **2026-12-08** на
`INDIGATE 1.0.0.0`, затем устройство обновлено до **1.0.1.9** (F7-драйвер
флеша, `PixelgateLineName`, IGMP-секция и исправленный backup).

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `INDIGATE` |
| Назначение | pixelgate: индикация/линии + 4 gate-конвейера |
| Gate-конвейеры | 4 (`CONFIG_COUNT_CHANNEL`), live `GateConveyorCount = 4` |
| Каналы пиксельгейта | 20 (`CONFIG_PIXELGATE_CHANNEL_COUNT`) |
| Группы | 128 (`CONFIG_PIXELGATE_GROUPS_CHANNEL`) |
| Backup | 6 секций: `DEVICE`/`HARDWARE`/`ADLP`/`GATE_CH`/`INDIGO_CH`/`IGMP` |
| Прошивка live | `INDIGATE 1.0.1.9` (обновлена с 1.0.0.0 по ADLP) |

## 2. Живой INDIGATE (2026-12-08)

- Адрес `192.168.1.122`, block 1, UUID
  `0000474e-0000-…-0001`, MAC `00:30:6C:00:00:02`.
- `CoreVersion = 7.0.2.2`, `DeviceName = ""` (`STR`, поддерживается),
  `DeviceBlock = 1`, `DeviceSystemId = 0`.
- `DevicePriority`, `DeviceStartChannel`, `DeviceTargetTemperature`,
  `DeviceLocation` — `undefined` (для гейта это ожидаемо).
- `DeviceStatusTransport = 0` (broadcast), `DeviceStatusMulticastAddress = 0`.
- `DeviceArtnetNet2Enabled/Net10Enabled` — `undefined` на 1.0.0.0;
  адреса читаются как `2.0.0.0`/`10.0.0.0` (default).
- Backup: `supported = true`, 5 секций (на 1.0.0.0), `INDIGO_CH` — 128×760.
  В 1.0.1.3 добавлена шестая секция `IGMP` (1×140).
- Gate-конвейеры: `Count = 4`; канал 1: `SourceA = acn:1`,
  `Destination = dmx:0`; канал 2: `SourceA = acn:2`, `Destination = dmx:1`;
  `SourceSelect = A`, `SumType = MAX`, `SumB = 0..255`, `SumC = 256..511`,
  `Frequency = 0`, флаги 0. Каналы 3–4 — проверить.
- Каналы пиксельгейта 1–4: `ChannelName = ""`, `ChannelIndex = 0`
  (factory default), `PixelgateLineName = undefined` на 1.0.0.0; в 1.0.1.3
  код 180 реализован (см. §5).

### 2.1. После обновления до 1.0.1.9

- `DeviceName = "INDIGATE"` (устанавливается и читается; пережил power-cycle).
- `PixelgateLineName = "PG1"` для канала 1: GET/SET работают, `check_config()`
  вызывается сразу в `on_param_set`, сохранение — отложенное (`settings_Save`
  в main loop); после SET нужно дать устройству несколько секунд до сброса.
  `PG1` пережил power-cycle.
- `DeviceArtnetNet2Enabled/Net10Enabled` читаются (`0`), адреса
  `2.0.0.0`/`10.0.0.0`.
- Backup: 6 секций, полный download/save/inspect/restore проходят:
  97 900 байт данных, `.adlb` 98 368 байт, `verified=true`,
  `mismatches=[]`.
- Удалённое обновление 1.0.1.9 по ADLP проверено: WRITE/CHECK/FINISH
  проходят, устройство перезагружается.
- Gate-конвейеры 3–4: `SourceA = acn:3`/`acn:4`, `Destination = dmx:2`/`dmx:3`,
  остальные поля — default.

## 3. DEVICE (объект 1)

| Код | Имя | Тип | Live 1.0.0.0 | Примечание |
|---:|---|---|---|---|
| 0 | `CoreVersion` | `STR` | ✅ 7.0.2.2 | |
| 1 | `DeviceName` | `STR` | ✅ пусто | общий `adlp_params.uniq.name[16]` |
| 2 | `DeviceBlock` | `U16` | ✅ 1 | |
| 3–6 | IP/Mask/GW/MAC | | ✅ | |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | |
| 30 | `DevicePriority` | `U8` | ❌ undefined | у гейта нет |
| 31 | `DeviceStartChannel` | `U16` | ❌ undefined | у гейта нет |
| 35 | `DeviceSystemId` | `U32` | ✅ 0 | |
| 80/81 | Art-Net 2/10 enabled | `U8` | ✅ 0 на 1.0.1.6 (было undefined на 1.0.0.0) | GET исправлен в 1.0.1.5 |
| 82/83 | Art-Net 2 address/mask | `U32` | ✅ | default 2.0.0.0 |
| 84/85 | Art-Net 10 address/mask | `U32` | ✅ | default 10.0.0.0 |
| 128/129 | transport/multicast | | ✅ broadcast/0 | |

`DevicePicture*` (32–34), `DeviceLocation` (37), экранные/пультовые 120–126
для PixelGate не предназначены; live — `undefined`.

## 4. GATE_CONVEYOR (объект 101)

Коды и диапазоны — как у NETGATE (150..164); PixelGate использует тот же
`c_netgate_module`. `Count` — RO в `index = 0`; live = 4. Каналы
`index = 1..4`. StreamId: `(type << 16) | universe` (`1` DMX, `2` Art-Net,
`3` sACN).

Live-пример:
- канал 1: `SourceA = 0x00030001` (sACN universe 1), `Destination = 0x00010000`
  (DMX universe 0);
- канал 2: `SourceA = 0x00030002` (sACN universe 2), `Destination = 0x00010001`
  (DMX universe 1);
- канал 3: `SourceA = 0x00030003` (sACN universe 3), `Destination = 0x00010002`
  (DMX universe 2);
- канал 4: `SourceA = 0x00030004` (sACN universe 4), `Destination = 0x00010003`
  (DMX universe 3).

`SourceSelect` 0=A, 1=сумма B/C, 2=приоритет B; `SumType` 0=MAX,
1=последний активный, 2=замена; `Frequency > 2` сбрасывается в 0.

## 5. PIXELGATE_CHANNEL (объект 6)

| Код | Имя | Тип | Live 1.0.0.0 | Примечание |
|---:|---|---|---|---|
| 10 | `ChannelName` | `STR` | ✅ пусто | `str_config_pixelgate_channel_params.name` |
| 11 | `ChannelIndex` | `U16` | ✅ 0 | глобальный номер канала |
| 180 | `PixelgateLineName` | `STR` | ❌ undefined на 1.0.0.0 | реализовано в 1.0.1.3 |

В `str_config_pixelgate_channel_params` есть `line_name[LINE_NAME_SIZE+2]`,
`c_pg_channel` умеет `get_line_name`/`set_line_name`. В 1.0.1.3 добавлены
GET/SET кода 180 в `libraries/adlpds7/devices/pixelgate.cpp` и
сохранение/загрузка `line_name` в `check_config()`/`load_channel_settings()`
(`source/adlp/pixelgate.cpp`). На 1.0.0.0 код 180 не отвечает; имя линии
хранилось только в `INDIGO_CH` backup. На 1.0.1.6 GET/SET проверены live:
канал 1, `PixelgateLineName = "PG1"`.

Сохранение в SPI выполняют `settings_Save` (финализация `DeviceConfiguration`)
и таймер `settings_onTimer`/`check_pixelgate_params`. `settings_Save` может
успеть записать **старое** значение до `check_config()`, а при занятом
main loop (например, backup) таймер не отрабатывает. Поэтому после SET
и быстрого сброса значение может потеряться — исправить в 1.0.1.7
(обновлять `pixelgate_params` прямо в `on_param_set` или вызывать
`check_config()` перед сохранением).

## 6. Backup

| № | Тип | Код | Блоков | Размер | Что внутри |
|---:|---|---:|---:|---:|---|
| 1 | `DEVICE` | `0x01` | 1 | 208 | network + customize + rdm |
| 2 | `HARDWARE` | `0x0E` | 1 | 32 | uuid, mode, type, rdm, spare |
| 3 | `ADLP` | `0x07` | 1 | 80 | name, block, uuid, sid, base_channel, pictures[4] |
| 4 | `GATE_CH` | `0x0D` | 4 | 40 | 4 gate-конвейера |
| 5 | `INDIGO_CH` | `0x0F` | 128 | 760 | 128 групп × 20 каналов (name/index/line_name) |
| 6 | `IGMP` | `0x10` | 1 | 140 | `str_config_igmp_params`: подписки + транспорт статусов |

Итого 97 900 байт данных; ожидаемый `.adlb` — около 98 244 байт.
`GATE_CH`/`INDIGO_CH` читаются по 1-based блоку; off-by-one в текущем
`pixelgate_device_settings.cpp` нет.

`IGMP`-секция добавлена в 1.0.1.3 (`sect_igmp_read/write` через
`adlp_SyncIgmpParams`/`adlp_ApplyIgmpParams`). Начиная с 1.0.1.9 полный
backup работает: 6 секций, 97 900 байт данных, `.adlb` 98 368 байт,
save/inspect/restore — `verified=true`, `mismatches=[]`.

Причина прежнего зависания: заголовок `str_adlp_cmd_backup_data` — 10 байт,
поэтому `response->data` всегда не выровнен на 4. `GATE_CH` писал 32-битные
поля через `str_gate_channel_params *` по невыровненному адресу → HardFault
на Cortex-M7. В 1.0.1.9 callback читает в отдельный выровненный
`section_data`, а в ответ копируется через `memcpy`.
Дополнительно в 1.0.1.7 `CONFIG_ADDRESS_IGMP` перенесён с `0x7000` на
`0x84000` (миграция со старого адреса), чтобы не делить 4K-сектор с блоком 4
`INDIGO_CH`.

MCP-параметр `sections` теперь фильтрует и запрос к устройству, а не только
файл: можно сохранять/читать отдельные секции.

## 7. Драйвер флеша и обновление (важно)

INDIGATE собран на **STM32F765ZIT6** (F7, 2 МБ, single bank). В 1.0.0.0
`source/drivers/flash.c` и `source/upgrade/ram_upgrade.c` были написаны под
F4:

- таблица секторов считала `0x08100000` сектором 12 (16 КБ), как у F42x;
- `flash_EraseImm()` делала `Sector = i + 4`, т.е. для `0x08100000` пыталась
  стереть несуществующий сектор 16/20;
- `flash_Init()` нигде не вызывался, PSIZE оставался `x8`, а
  `flash_WriteImm()`/`rupg_Copy()` писали 32-битными словами.

Из-за этого **удалённое обновление 1.0.0.0 невозможно**: и ADLP, и Art-Net
идут через `upg_WriteSector()`/`upg_Reprogram()`, а первый WRITE-блок
возвращает `FIRMWARE_RESPONSE_ERROR` (проверено на `192.168.1.122`).

В **1.0.1.6** драйвер исправлен и проверен live:

- таблица F7: 4×32 КБ, 1×128 КБ, 7×256 КБ (сектора 0–11);
- `flash_ClearStart()`/`rupg_ErasePage()` используют номер сектора напрямую;
- после `STRT` добавлен `__DSB()` + `delay(10)`, чтобы erase дождался старта
  (иначе первые ~10 слов WRITE терялись и блок 0 не проходил проверку);
- PSIZE = `x32` (2.7–3.6 В), запись 32-битными словами в
  `flash_WriteImm`/`rupg_Copy`;
- после записи слова — `__DSB()`; сбрасываются только реальные флаги
  (`EOP/OPERR/WRPERR/PGAERR/PGPERR/ERSERR`), а не `0xFFFFFFFF`.

Проверено: `1.0.0.0 → 1.0.1.6` программатором, затем цепочка удалённых
обновлений `1.0.1.6 → … → 1.0.1.9` по ADLP — все `completed_ok`,
устройство перезагружается.
MCP для INDIGATE передаёт **байтовое смещение** (`UsesBlockIndexWrites =
false`), блоки по 1 КБ.

В 1.0.1.7–1.0.1.9 дополнительно: `CONFIG_ADDRESS_IGMP` на `0x84000`
(миграция), `check_config()` сразу в `on_param_set`, выровненный
backup-буфер. Полный backup 6 секций, save/inspect/restore — проверены.

Настройки хранятся во внешней SPI-флеш (`s25_*`), а не в STM32, поэтому
прошивка main-области их не стирает (полный chip erase — сотрёт).

## 8. Осталось проверить

1. ✅ `DeviceName = "INDIGATE"` и `PixelgateLineName = "PG1"` пережили
   power-cycle (проверено на 1.0.1.9).
2. IGMP: запись подписки, `DeviceStatusTransport = 1`,
   `DeviceStatusMulticastAddress`, restore из backup.
3. Все 20 каналов пиксельгейта и 128 групп — чтение/запись/backup.
4. Каналы gate-конвейера 1–4 прочитаны; проверить запись/суммирование.
5. Проверить restore полного backup на устройство после сброса настроек.

## 9. Источники

- `devices/gates/pixelgate/source/adlp/pixelgate.cpp` — модуль/каналы,
  сохранение `line_name`.
- `devices/gates/pixelgate/source/adlp/pixelgate_config.h` — counts,
  `str_config_pixelgate_channel_params`, IGMP.
- `devices/gates/pixelgate/source/adlp/pixelgate_device_settings.cpp/.h` —
  DEVICE, Art-Net, backup-секции (включая `IGMP`).
- `devices/gates/pixelgate/libraries/adlpds7/devices/pixelgate.cpp/.h` —
  объект PIXELGATE_CHANNEL, коды 10/11/180.
- `devices/gates/pixelgate/libraries/adlpds7/devices/types/pg_channel.h` —
  `get/set_line_name`.
- `devices/gates/pixelgate/libraries/adlpds7/core/extensions/device_settings.cpp`
  — `read_backup_data`, буфер `MAX_BACKUP_DATA_SIZE`.
- `devices/gates/pixelgate/source/drivers/flash.c` — F7-драйвер флеша.
- `devices/gates/pixelgate/source/upgrade/ram_upgrade.c` — копирование
  temp → main 32-битными словами.
- `devices/gates/pixelgate/source/upgrade/upgrade.c` — `TempFirmware + Offset`.
- `devices/gates/pixelgate/source/drivers/sst25.c` — внешняя SPI-флеш
  (`s25_Read/Write/Clear`).
