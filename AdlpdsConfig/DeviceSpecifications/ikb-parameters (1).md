# IKB: параметры конфигурации ADLPDS 7

Профиль параметров исполнительного блока **IKB** (ИКБ, 24 канала, 1 поток) для
`GET_PARAM` / `SET_PARAM` и сопутствующих статусов. Документ описывает то, что
реально обрабатывает прошивка `devices/dc/adl_stm32f4_adlp7` (исходники 1.0.2.2;
на стенде проверялась 1.0.1.0), а не весь общий справочник ADLP.

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `IKB` |
| Capability | `BLOCKCAP_EXEC \| BLOCKCAP_DC` (`0x0003`), без `BLOCKCAP_DIM` |
| Каналы | 24 локальных, `local = 1..24` |
| Потоки | 1 (`streams_count = 1`) |
| Базовый канал | `DeviceStartChannel`, обычно `1 + (block - 1) * 24` |
| Глобальный канал | `base_channel + local - 1` |
| Backup-секции | 3: `DEVICE`, `EXEC`, `EXEC_CH` (24 блока) |

IKB наследует исполнительное устройство `c_exec_dmx_module(false, 1)`: это
**релейный/свитчерный** блок, не диммер. Поэтому общие поля диммера (`curve`,
`preheat`, `limit`) прошивка принимает и хранит, но к релейному выходу IKB они
не применяются.

## 2. Идентификатор параметра

Параметр адресуется тройкой:

```text
object_type : u8   // 1=DEVICE, 2=CHANNEL, 3=STREAM, 7=IGMP
index       : u16  // 1-based: канал 1..24, поток 1, слот IGMP 1..32
param       : u16  // код параметра
```

Для IKB используются только объекты `DEVICE`, `CHANNEL`, `STREAM` и `IGMP`.
Объекты `GROUP`, `PICTURE`, `PIXELGATE_CHANNEL`, `CONTROL_BUTTON`,
`GATE_CONVEYOR` этому блоку не принадлежат.

## 3. DEVICE (объект 1)

`index` для всех DEVICE-параметров — `0`.

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | Версия ядра ADLPDS (например `7.0.2.2`), **не** версия ПО. Версия прошивки — через `FIRMWARE DETECT`. |
| 1 | `DeviceName` | `STR` | ❌ | ❌ | В IKB не реализовано (`get_name/set_name` возвращают `false`). В статусе тип всегда `IKB`, в UI имя формируется как `ИКБ24 #N`. |
| 2 | `DeviceBlock` | `U16` | ✅ | ✅ | Номер блока. Меняет `device_params.block` и номер в ядре, но **не** пересчитывает `DeviceStartChannel`. |
| 3 | `DeviceNetIP` | `U32` | ✅ | ✅ | IPv4 в сетевом порядке байт (big-endian), например `0xC0A801C8` = `192.168.1.200`. Применяется после финализации/таймера сети. |
| 4 | `DeviceNetMask` | `U32` | ✅ | ✅ | Маска IPv4, тот же порядок байт. |
| 5 | `DeviceNetGateway` | `U32` | ✅ | ✅ | Шлюз IPv4. |
| 6 | `DeviceNetMAC` | `RAW[6]` | ✅ | ✅ | MAC-адрес. Запись принимать с осторожностью: меняется сетевая идентичность. |
| 7 | `DeviceConfiguration` | `U8` | ✅ | ✅ | Служебный: чтение — флаг запроса конфигурации; запись `0` — применить/зафиксировать конфигурацию. См. §7. |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | ✅ | UUID блока. Запись менять только осознанно. |
| 9 | `DeviceFirmware` | `U8` | ✅ | ✅ | Служебный флаг **запроса прошивки**, не команда сохранения. Запись `0` сбрасывает флаг. См. §7. |
| 31 | `DeviceStartChannel` | `U16` | ✅ | ✅ | Базовый (стартовый) канал. Обычно `1 + (block-1)*24`, но связь не автоматическая. |
| 35 | `DeviceSystemId` | `U32` | ✅ | ✅ | Номер системы ADLP. |
| 80 | `DeviceArtnetNet2Enabled` | `U8` | ❌ | ✅ | Включение Art-Net 2.x. В прошивке IKB **чтение не реализовано**, запись работает. |
| 81 | `DeviceArtnetNet10Enabled` | `U8` | ❌ | ✅ | Включение Art-Net 10.x. Чтение так же не реализовано. |
| 82 | `DeviceArtnetNet2Address` | `U32` | ✅ | ✅ | IP Art-Net 2.x. |
| 83 | `DeviceArtnetNet2Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 2.x. |
| 84 | `DeviceArtnetNet10Address` | `U32` | ⚠️ | ✅ | Запись корректна; **чтение в 1.0.x возвращает маску 85** из-за опечатки в `on_param_get`. Не использовать GET для проверки IP. |
| 85 | `DeviceArtnetNet10Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 10.x. |
| 128 | `DeviceStatusTransport` | `U8` | ✅ | ✅ | `0` — broadcast, `1` — multicast. |
| 129 | `DeviceStatusMulticastAddress` | `U32` | ✅ | ✅ | Своя группа рассылки статусов; `0` — не задана. |
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | Адрес IGMP-подписки; объект `IGMP`, `index = 1..32`. См. §6. |

Все IPv4-адреса (`3/4/5`, `82/84`, `129`, `200`) передаются как `U32` в сетевом
порядке байт; MAC и UUID — raw-байты; строки — windows-1251.

### 3.1 DEVICE-коды, которых у IKB нет

Это важно при работе через общий справочник MCP: наличие кода в
`ParamCatalog` не означает поддержку конкретным блоком.

- `30 DevicePriority` — только для пультов управления;
- `32..34` — параметры картин;
- `36 DeviceTimeRequest`, `37 DeviceLocation` — не для IKB;
- `90..98` — картины;
- `100..105` — кнопки цветного ПУ;
- `120..127` — экран/яркость/тач/температура/sACN-версия;
- `150..164` — конвейеры гейтов;
- `180` — линии Pixelgate.

## 4. CHANNEL (объект 2), `index = 1..24`

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 10 | `ChannelName` | `STR` | ✅ | ✅ | Имя канала, до 31 байта в windows-1251; в прошивке `strncpy` с завершающим NUL. |
| 11 | `ChannelIndex` | `U16` | ✅ | ❌ | Глобальный номер канала; вычисляется как `base + local - 1`. Только чтение. |
| 12 | `ChannelControl` | `U8` | ✅ | ✅ | `0` — прямое/DC, `1` — DMX. Запись может быть отклонена, пока канал удерживается локальным управлением. |
| 13 | `ChannelStreamId` | `U32` | ✅ | ✅ | Упакованный идентификатор потока: `(type << 16) \| universe`. См. §5.1. |
| 14 | `ChannelPatch` | `U16` | ✅ | ✅ | Патч DMX. Фактическая проверка в `set_patch`: `0..511`; `0` — без патча, `512` молча не принимается (хотя комментарий обещает `1..512`). |
| 15 | `ChannelWide` | `U8` | ✅ | ✅ | `0` — 8 бит, `1` — 16 бит DMX. Для реле влияет только на порог/интерпретацию значения. |
| 16 | `ChannelType` | `U8` | ❌ | ❌ | Тип канала пульта; у IKB не обрабатывается. |
| 17 | `ChannelCurve` | `U8` | ✅ | ✅ | Номер кривой, `0..255`; принимается и хранится. Для релейного IKB не влияет на выход. |
| 18 | `ChannelPreheat` | `U8` | ✅ | ✅ | Преднакал, `0..100` %; принимается и хранится. Для релейного IKB не влияет на выход. |
| 19 | `ChannelLimit` | `U8` | ✅ | ✅ | Лимит, `0..100` %; принимается и хранится. Для релейного IKB не влияет на выход. |
| 20 | `ChannelSwitchDelay` | `U32` | ✅ | ✅ | Задержка между сменами состояния, мс. |

Для IKB чтение `ChannelIndex` даёт реальный глобальный номер. Запись `ChannelIndex`
общий кодек может попытаться сделать, но прошивка этот SET не обрабатывает —
используйте `DeviceStartChannel` для смены базы.

## 5. STREAM (объект 3)

У IKB ровно один поток, `index = 1`. Коды `StreamName`/`StreamType` отдельно не
реализованы: тип и вселенная упакованы в `StreamId`.

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 60 | `StreamId` | `U32` | ✅ | ✅ | `(stream_type << 16) \| universe`. |
| 61 | `StreamStart` | `U16` | ✅ | ✅ | Стартовый адрес потока, `1..512`. Значение вне диапазона молча игнорируется, хотя SET может вернуть успех — проверяйте чтением. |

### 5.1 Значения `StreamId`

| Тип | Код | Смысл |
|---|---:|---|
| `STREAM_NONE` | 0 | Управление от потока отсутствует. |
| `STREAM_DMX` | 1 | DMX. |
| `STREAM_ARTNET` | 2 | Art-Net. |
| `STREAM_ACN` | 3 | sACN. |
| `STREAM_DEVICE` | 4 | Использовать поток, выбранный для всего устройства (у IKB — поток 1), валидно только для потоков отдельных каналов! |

Упаковка: `stream_id = (type << 16) | universe`, например Art-Net universe 0 —
`0x00020000`; устройство-поток — `0x00040000`. Байты в `U32` — обычное
little-endian значение протокола (не путать с `ip_t`, где порядок big-endian).

## 6. IGMP (объект 7)

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | Адрес multicast-группы; `index = 1..32` (слот). `0` — очистить слот. |

- Ёмкость — `MAX_IGMP_SUBSCRIPTIONS = 32`; прошивка 1.0.1.0 исправила старое
  ограничение lwIP (~7 групп).
- Запись в слот перестраивает фильтр и переподписывается; адрес не валидируется,
  поэтому передавайте именно multicast-адрес.
- `DeviceStatusTransport=128` и `DeviceStatusMulticastAddress=129` — это **не**
  IGMP-слоты, а режим и собственная группа рассылки статусов.

## 7. Финализация записи

Правильный порядок:

1. Записать изменённые параметры (DEVICE/CHANNEL/STREAM/IGMP).
2. Последним полем записать `DeviceConfiguration = 0` (`U8`, объект `DEVICE`).

Именно `DeviceConfiguration=0` запускает применение конфигурации и отложенное
сохранение. У IKB `on_configuration_changed` дополнительно запускает сохранение
каналов/потока/базового канала примерно через 1 с; ядро — через свой таймаут.

`DeviceFirmware=0` **не является командой сохранения**. В прошивке это только
флаг `firmware_request`: запись `0` сбрасывает запрос прошивки, запись `1`
устанавливает. Некоторые комментарии в AdlpLib называют его «записью во flash»,
но исходники устройства этого не подтверждают. Если в MCP используется
`finalize=true`, инструмент добавляет и `DeviceConfiguration=0`, и
`DeviceFirmware=0`; второй параметр избыточен и может снять ожидающий запрос
прошивки. Для IKB достаточно явного `DeviceConfiguration=0`.

`DeviceConfiguration` и `DeviceFirmware` при чтении возвращают не сохранённое
значение, а текущий флаг запроса (`0/1`).

## 8. Что IKB отправляет в статусах

Статусы — это телеметрия, а не SET-параметры. IKB формирует:

| Поле | Код | Содержимое |
|---|---:|---|
| Базовый статус | — | `type = "IKB"`, `uuid`, `block`, `system_id`, `capability = EXEC\|DC`, флаги `CONFIGURATION_REQUEST` / `FIRMWARE_REQUEST`. |
| `STATUS_FIELD_EXEC` | 1 | `base_channel`, `count = 24`, для каждого канала `priority` и флаги (`AVAILABLE`, `ON`, `CTRL`, `ERROR`, `PARTIAL`, `WAIT`). |
| `STATUS_FIELD_DIM_STREAM_STATUS` | 12 | Один поток: `active_index`, `stream_count`, `universe`, `start_channel`, `flags` (тип + активность), `index`. |
| `STATUS_FIELD_EXEC_EXTENDED` | 9 | Расширенные значения каналов; у IKB реально доступны: `CONTROL_TYPE` (9), `STREAM_CHANNEL` (10), `PREHEAT` (14), `LIMIT` (15), `CURVE` (16), `PATCH` (17), `CONTROL_DMX_DC` (18), `CFG_UNIVERSE` (19), `CFG_TYPE` (20); из измерений — `SETPOINT_8` (6) или `SETPOINT_16` (7) в зависимости от `Wide`. |
| `STATUS_FIELD_DIAG` | 15 | `status_multicast_address`, `status_transport`, `igmp_count`, `devices_count`. |

IKB **не** отправляет поля `OWNER`, `CONTROL`, `GLOBAL_GROUPS`, `DIM_RACKS`,
`DIM_FAN`, `DIM_COMMON`, `TIMESYNC`, `PROXY`, `CONFIG`, `LOG`; измерений
мощности/тока/напряжения у него нет. `EXPARAM_CHANNEL_TYPE`,
`POSITION_SECTION`, `POSITION_CHANNEL`, `PHASE` в списке конфигурационных
статусов есть, но `is_extended_parameter_status_available` их для IKB не
разрешает, поэтому в пакет они не попадают.

## 9. Backup

Для IKB `c_adl006_ikb_device_settings` отдаёт три секции:

| № | Тип | Блоков | Размер блока | Что внутри |
|---:|---|---:|---:|---|
| 1 | `DEVICE` | 1 | 116 | IP/mask/gateway/MAC/block/UUID/Art-Net и флаги |
| 2 | `EXEC` | 1 | 92 | базовый канал, external inputs/outputs, 3 слота потоков (у IKB используется 1) |
| 3 | `EXEC_CH` | 24 | 76 | имя, DMX/DC, stream type/universe, patch, wide, curve, preheat, limit, switch delay |

Итого 2032 байта данных. **IGMP-таблица, `DeviceStatusTransport` и
`DeviceStatusMulticastAddress` в эти секции не входят**; они хранятся отдельно
в настройках (`str_config_igmp_params`) и не попадают в `.adlb` IKB текущей
прошивки. Для полного переноса multicast-настроек их нужно сохранять/восстанавливать
отдельно.

## 10. Примеры

### 10.1 MCP

```text
adlp_read_device_params device="IKB:2"
adlp_read_channel_params device="IKB:2" count=24 first=1
adlp_read_params device="IKB:2" requests=[
  {"object":"device","code":"CoreVersion"},
  {"object":"device","code":"DeviceStartChannel"},
  {"object":"device","code":"DeviceStatusTransport"},
  {"object":"device","code":"DeviceStatusMulticastAddress"}
]
```

Запись базы и одного канала:

```text
adlp_write_params device="IKB:2" finalize=false verify=true fields=[
  {"object":"device","code":"DeviceStartChannel","value":"25"},
  {"object":"channel","index":1,"code":"ChannelName","value":"Канал 25"},
  {"object":"channel","index":1,"code":"ChannelPatch","value":"1"},
  {"object":"channel","index":1,"code":"ChannelControl","value":"1"},
  {"object":"device","code":"DeviceConfiguration","value":"0"}
]
```

Для `adlp_write_params` с `finalize=true` инструмент сам добавит
`DeviceConfiguration=0` и `DeviceFirmware=0`; помните оговорку из §7.

### 10.2 Сырые идентификаторы

```text
DEVICE  7  = U8 0                         // применить/сохранить
CHANNEL 1 10 = STR "Канал 25"             // имя
CHANNEL 1 13 = U32 0x00040000             // STREAM_DEVICE
CHANNEL 1 14 = U16 1                      // patch
CHANNEL 1 20 = U32 500                    // задержка, мс
STREAM  1 60 = U32 0x00020000             // Art-Net, universe 0
STREAM  1 61 = U16 1                      // стартовый адрес
DEVICE  128 = U8 1                        // multicast
DEVICE  129 = U32 0xEFFB0102              // 239.251.1.2
IGMP    1 200 = U32 0xEFFB0B01            // 239.251.11.1
```

## 11. Ограничения и известные особенности

- **`DeviceName` и `DevicePriority` у IKB не поддерживаются.** Не включайте их в
  универсальные наборы «прочитать всё» — получите пустые/undefined-поля.
- **Art-Net enabled (80/81)**: SET работает, GET в IKB не реализован.
- **Art-Net 10 IP (84)**: GET возвращает маску; проверяйте запись иначе
  (например, через сетевой интерфейс/повторное чтение после исправления).
- **`ChannelPatch`**: фактический диапазон `0..511`; `512` не сохраняется.
- **`StreamStart`**: `1..512`; значение вне диапазона игнорируется, SET может
  сообщить успех. Всегда проверяйте чтением.
- **`DeviceBlock` и `DeviceStartChannel` независимы.** Смена блока не меняет
  базу; для привычной нумерации записывайте оба.
- **`ChannelIndex` — только чтение.**
- **`ChannelCurve/Preheat/Limit`** у релейного IKB не влияют на выход.
- **`DeviceFirmware=0` не сохраняет конфигурацию.** Используйте
  `DeviceConfiguration=0`.
- **IGMP после смены своей multicast-группы**: на прошивке 1.0.1.0 подписку
  иногда нужно переприменить (записать слот заново); в 1.0.2.x поведение
  переподписки исправлено.
- **Backup IKB не содержит IGMP/multicast-настройки** (см. §9).
- Общий `ParamCatalog` MCP — протокольный, а не профиль IKB. Для IKB
  используйте таблицы этого документа.

## 12. Источники

- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/protocol.h` — коды объектов,
  параметров, статусов и структуры.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/core.cpp` — `on_param_get/set`,
  `DeviceConfiguration`/`DeviceFirmware`, статусы, IGMP.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/modules/exec.cpp` — каналы,
  базовый канал, задержка, имя.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/modules/exec_dmx.cpp` — DMX/DC,
  поток, patch/wide/curve/preheat/limit.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_device_settings.cpp` — IP/MAC/UUID,
  block, system_id, Art-Net, backup-секции.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/ikb24.cpp` — 24 канала, один поток,
  сохранение конфигурации IKB.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_config.h` — структуры хранения и
  размеры блоков.
- `soft/adlpds7_cs_config/AdlpLib/LiveConfig/LiveConfigCodec.cs` — эталонный набор
  чтения/записи исполнительного устройства в .NET-конфигураторе.
- `soft/adlpds7_cs_mcp/src/Adlp.Mcp/Adlp/ParamCatalog.cs` — общий каталог MCP.

## 13. Статус проверки

- Матрица составлена по исходникам прошивки 1.0.2.2; на стенде работала IKB
  1.0.1.0.
- Ранее на стенде проверены: 24 канала, `CH_SWITCH` (канал 27), backup из трёх
  секций, смена multicast-транспорта/своей группы, IGMP-слот 1.
- 2026-12-07 стенд не отвечал на ping/`GET_STATUS`, поэтому полный перебор
  GET/SET по каждому коду в этом сеансе не выполнен. При включённом стенде
  проверку стоит повторить через `adlp_read_params`/`adlp_write_params` и
  зафиксировать расхождения с этой таблицей.
