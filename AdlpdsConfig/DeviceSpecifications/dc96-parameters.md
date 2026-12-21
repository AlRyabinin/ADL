# DC96: параметры конфигурации ADLPDS 7

Профиль параметров диммер-кабинета **DC96** (`adl006`, 96 каналов, 3 потока,
диммирование/свитчинг, полки на CAN) для `GET_PARAM` / `SET_PARAM` и статусов.
Источник — `devices/dc/adl_stm32f4_adlp7` (ядро 7.0.2.2).

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `DC96` |
| Capability | `BLOCKCAP_EXEC \| BLOCKCAP_DC \| BLOCKCAP_DIM` (`0x0007`) |
| Каналы | 96 локальных, `local = 1..96` |
| Потоки | 3 (`streams_count = 3`) |
| Базовый канал | `DeviceStartChannel`; `ChannelIndex = base + local - 1` (read-only) |
| Полки | до 24 модулей/полок на CAN; карта и типы — в backup `RACKS` |
| Диммирование | 8-битное управление; принимается и 16-битный `Wide`, но провайдер полок работает с 8 битами |

DC96 — исполнительное устройство: `ChannelIndex` вычисляется от базового канала,
задавать его нельзя. Меняйте `DeviceStartChannel` и `ChannelPatch`.

## 2. Идентификатор параметра

```text
object_type : u8   // 1=DEVICE, 2=CHANNEL, 3=STREAM, 7=IGMP
index       : u16  // 1-based: канал 1..96, поток 1..3, слот IGMP 1..32
param       : u16  // код параметра
```

## 3. DEVICE (объект 1), `index = 0`

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | Версия ядра ADLPDS. |
| 1 | `DeviceName` | `STR` | ✅ | ✅ | Имя устройства, до 31 байта; хранится в `device_params.name`. |
| 2 | `DeviceBlock` | `U16` | ✅ | ✅ | Номер блока; не меняет `DeviceStartChannel`. |
| 3 | `DeviceNetIP` | `U32` | ✅ | ✅ | IPv4 в сетевом порядке байт. |
| 4 | `DeviceNetMask` | `U32` | ✅ | ✅ | Маска. |
| 5 | `DeviceNetGateway` | `U32` | ✅ | ✅ | Шлюз. |
| 6 | `DeviceNetMAC` | `RAW[6]` | ✅ | ✅ | MAC. |
| 7 | `DeviceConfiguration` | `U8` | ✅ | ✅ | Запись `0` — применить/сохранить. См. §8. |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | ✅ | UUID. |
| 9 | `DeviceFirmware` | `U8` | ✅ | ✅ | Флаг запроса прошивки, не сохранение. См. §8. |
| 31 | `DeviceStartChannel` | `U16` | ✅ | ✅ | Базовый канал; глобальный канал = base + local - 1. |
| 35 | `DeviceSystemId` | `U32` | ✅ | ✅ | Номер системы. |
| 127 | `DeviceTargetTemperature` | `U8` | ✅ | ✅ | Целевая температура диммера, `0..60` °C; по умолчанию 45. |
| 80 | `DeviceArtnetNet2Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 2.x. |
| 81 | `DeviceArtnetNet10Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 10.x. |
| 82 | `DeviceArtnetNet2Address` | `U32` | ✅ | ✅ | IP Art-Net 2.x. |
| 83 | `DeviceArtnetNet2Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 2.x. |
| 84 | `DeviceArtnetNet10Address` | `U32` | ✅ | ✅ | IP Art-Net 10.x. |
| 85 | `DeviceArtnetNet10Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 10.x. |
| 128 | `DeviceStatusTransport` | `U8` | ✅ | ✅ | `0` — broadcast, `1` — multicast. |
| 129 | `DeviceStatusMulticastAddress` | `U32` | ✅ | ✅ | Своя группа статусов; `0` — нет. |
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | IGMP-подписка; объект `IGMP`, `index = 1..32`. |

Не реализованы: `DevicePriority` (30), `DevicePicture*` (32..34),
`DeviceTimeRequest` (36), `DeviceLocation` (37), экранные/пультовые 120..126,
`DeviceAcnVersion` (126). `DeviceName` и `DeviceTargetTemperature` реализованы.

## 4. CHANNEL (объект 2), `index = 1..96`

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 10 | `ChannelName` | `STR` | ✅ | ✅ | Имя, до 31 байта windows-1251. |
| 11 | `ChannelIndex` | `U16` | ✅ | ❌ | Глобальный номер; вычисляется из `base + local - 1`. Только чтение. |
| 12 | `ChannelControl` | `U8` | ✅ | ✅ | `0` — прямое/DC, `1` — DMX. |
| 13 | `ChannelStreamId` | `U32` | ✅ | ✅ | Упакованный поток: `(type << 16) \| universe`. |
| 14 | `ChannelPatch` | `U16` | ✅ | ✅ | Патч DMX, `0..512`; `0` — без патча. |
| 15 | `ChannelWide` | `U8` | ✅ | ✅ | `0` — 8 бит, `1` — 16 бит. DC96 принимает 16-бит, но полки ведут 8-битное значение. |
| 16 | `ChannelType` | `U8` | ❌ | ❌ | Тип канала пульта; DC96 не поддерживает. |
| 17 | `ChannelCurve` | `U8` | ✅ | ✅ | Кривая: `0` LINEAR, `1` S-CURVE, `2` NONDIM, `3` PARK. Значения `>3` дают нулевой выход. |
| 18 | `ChannelPreheat` | `U8` | ✅ | ✅ | Преднакал, `0..100` %. |
| 19 | `ChannelLimit` | `U8` | ✅ | ✅ | Лимит, `0..100` %. |
| 20 | `ChannelSwitchDelay` | `U32` | ✅ | ✅ | Задержка переключения, мс. |

`ChannelPatch=512` теперь принимается (как и для IKB); 16-битному каналу
нужен адрес `≤511`, потому что занимаются два байта.

## 5. STREAM (объект 3), `index = 1..3`

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 60 | `StreamId` | `U32` | ✅ | ✅ | `(type << 16) \| universe`. |
| 61 | `StreamStart` | `U16` | ✅ | ✅ | Стартовый адрес потока, `1..512`. |

У DC96 три независимых потока. Типы: `STREAM_NONE=0`, `DMX=1`, `ARTNET=2`,
`ACN=3`, `DEVICE=4`. Для канала `ChannelStreamId` указывает, из какого потока
брать управление; `STREAM_DEVICE` использует активный поток устройства.

## 6. IGMP (объект 7)

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | Multicast-подписка; `index = 1..32`. |

`DeviceStatusTransport` и `DeviceStatusMulticastAddress` — отдельные DEVICE-коды
128/129, не слоты IGMP.

## 7. Статусы, которые отправляет DC96

| Поле | Код | Содержимое |
|---|---:|---|
| Базовый статус | — | `type = "DC96"`, UUID, block, system_id, capability `EXEC\|DC\|DIM`, флаги запросов. |
| `STATUS_FIELD_EXEC` | 1 | `base_channel`, `count = 96`, состояние/приоритет каждого канала. |
| `STATUS_FIELD_DIM_STREAM_STATUS` | 12 | До 3 потоков: активный индекс, universe, start, flags, index. |
| `STATUS_FIELD_EXEC_EXTENDED` | 9 | Конфигурация и измерения каналов: control type, stream channel, preheat/limit/curve/patch/control DMX, universe/type потока, а также current, power, type, position section/channel, phase; setpoint 8/16. |
| `STATUS_FIELD_DIM_COMMON_STATUS` | 14 | `status`, температура (макс. по полкам), `target_temperature` из `DeviceTargetTemperature`, `fan_speed`. В текущей прошивке `type` не заполняется, `fan_speed` — константа 6000. |
| `STATUS_FIELD_DIM_RACKS_STATUS` | 11 | Количество/типы полок, температура, статусы каналов. |
| `STATUS_FIELD_DIAG` | 15 | multicast-адрес, transport, IGMP count, devices count. |

`STATUS_FIELD_DIM_FAN_STATUS` не отправляется; вентиляторы видны только как
`fan_speed` в общем статусе. `OWNER`/`GLOBAL_GROUPS`/`EXEC`-владельцы для DC96
не формируются.

## 8. Финализация записи

1. Записать параметры.
2. Последним полем — `DeviceConfiguration = 0` (`U8`, `DEVICE`).

`DeviceConfiguration=0` применяет и сохраняет конфигурацию; у DC96 каналы/потоки
сохраняются через `saveConfigs` примерно через 1 с. `DeviceFirmware=0` — флаг
запроса прошивки, не сохранение; MCP `finalize=true` добавляет только
`DeviceConfiguration=0`.

## 9. Backup

DC96 отдаёт 5 секций:

| № | Тип | Блоков | Размер блока | Что внутри |
|---:|---|---:|---:|---|
| 1 | `DEVICE` | 1 | 116 | IP/MAC/UUID/block/Art-Net/флаги |
| 2 | `EXEC` | 1 | 92 | базовый канал, 3 потока, external inputs/outputs |
| 3 | `RACKS` | 1 | 304 | карта 96 каналов + 24 полки (тип/число каналов) |
| 4 | `EXEC_CH` | 96 | 76 | имя, DMX/DC, stream type/universe, patch, wide, curve, preheat, limit, delay |
| 5 | `IGMP` | 1 | 140 | transport, own address, 32 подписки |

Итого 7 948 байт. `IGMP` добавлена в конец: старые четырёхсекционные `.adlb`
совместимы, но IGMP/multicast в них не восстанавливаются.

Секции `DEVICE`/`EXEC`/`RACKS`/`EXEC_CH` пишут значения в постоянную память;
для применения к работающему DC96 обычно нужна перезагрузка/переинициализация.
`IGMP` применяется сразу через `adlp_ApplyIgmpParams`.

## 10. Примеры

```text
adlp_read_device_params device="DC96:1"
adlp_read_params device="DC96:1" requests=[
  {"object":"device","code":"DeviceName"},
  {"object":"device","code":"DeviceStartChannel"},
  {"object":"device","code":"DeviceTargetTemperature"},
  {"object":"device","code":"DeviceStatusTransport"},
  {"object":"stream","index":1,"code":"StreamId"},
  {"object":"stream","index":1,"code":"StreamStart"}
]
```

Чтение/запись канала:

```text
adlp_write_params device="DC96:1" finalize=false verify=true fields=[
  {"object":"channel","index":1,"code":"ChannelName","value":"Канал 1"},
  {"object":"channel","index":1,"code":"ChannelControl","value":"1"},
  {"object":"channel","index":1,"code":"ChannelStreamId","value":"131072"},
  {"object":"channel","index":1,"code":"ChannelPatch","value":"1"},
  {"object":"channel","index":1,"code":"ChannelCurve","value":"1"},
  {"object":"device","code":"DeviceStartChannel","value":"1"},
  {"object":"device","code":"DeviceConfiguration","value":"0"}
]
```

`ChannelStreamId=131072` = `0x00020000` — Art-Net, universe 0.

Сырые идентификаторы:

```text
DEVICE  1  = STR "DC96-1"          // имя
DEVICE  31 = U16 1                 // базовый канал
DEVICE  127 = U8 45                // целевая температура, °C
CHANNEL 1 10 = STR "Канал 1"
CHANNEL 1 12 = U8 1                // DMX
CHANNEL 1 13 = U32 0x00020000      // Art-Net universe 0
CHANNEL 1 14 = U16 1               // patch
CHANNEL 1 15 = U8 0                // 8 бит
CHANNEL 1 17 = U8 1                // S-CURVE
CHANNEL 1 18 = U8 0                // preheat, %
CHANNEL 1 19 = U8 100              // limit, %
CHANNEL 1 20 = U32 0               // switch delay, мс
STREAM  1 60 = U32 0x00020000      // Art-Net universe 0
STREAM  1 61 = U16 1               // start address
DEVICE  128 = U8 1                 // multicast
DEVICE  129 = U32 0xEFFB0101       // 239.251.1.1
IGMP    1 200 = U32 0xEFFB0B01     // 239.251.11.1
```

## 11. Ограничения и известные особенности

- **`DevicePriority` не реализован** (параметр пультов). `DeviceName` и
  `DeviceTargetTemperature` (0..60 °C) поддерживаются; температура также
  приходит в `DIM_COMMON_STATUS`/`DIM_RACKS_STATUS`.
- **`ChannelIndex` — только чтение**; для смены базы используйте
  `DeviceStartChannel`. `DeviceBlock` сам базу не меняет.
- **`ChannelType` не поддерживается** (это параметр ПУ).
- **`ChannelCurve`**: реально работают только `0..3`; значение `>3` даёт
  нулевой выход, а не ошибку SET.
- **`ChannelPatch`**: `0..512`; `512` допустим только для 8-битного поля.
- **`StreamStart`**: `1..512`; вне диапазона значение молча игнорируется.
- **16-битный `ChannelWide`** принимается, но DC96/полки работают с 8-битным
  значением; 16-битный режим — совместимость, не полноценный 16-бит.
- **`DIM_COMMON_STATUS`**: `fan_speed` — константа 6000, `target_temperature`
  не заполняется.
- **Backup**: старые 4-секционные файлы не содержат IGMP; новые 5-секционные
  содержат.

## 12. Источники

- `devices/dc/adl_stm32f4_adlp7/source/adlp/dim96.cpp/.h` — DC96, полки, CAN,
  статусы, сохранение.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/dim96_curves.cpp` — 4 кривые.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/devices/dc96.cpp/.h` — 96 каналов,
  3 потока, диммер.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/modules/exec.cpp` и
  `exec_dmx.cpp` — общие параметры каналов/потоков/базового канала.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_device_settings.cpp` — общие
  DEVICE-параметры, Art-Net, backup-секции.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_config.h` — `RACKS` и размеры
  секций.
- `core/adlpds7_cs/AdlpLib/LiveConfig/LiveConfigCodec.cs` — эталонный набор
  чтения/записи исполнительного устройства.

## 13. Статус проверки

- Матрица составлена по исходникам 1.0.2.2. DC96 в этом сеансе в сети не было,
  live-перебор не выполнен; полный Keil build не запускался.
- Синтаксическая проверка затронутого `adl006_device_settings.cpp` — 0 ошибок.
- Проверить на живом DC96: `DeviceStartChannel`, 96 каналов, 3 потока,
  `ChannelPatch=512`, кривые `0..3`, статусы `DIM_RACKS`/`DIM_COMMON`, backup
  с секцией `IGMP`.
