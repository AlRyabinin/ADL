# DIM220: параметры конфигурации ADLPDS 7

Профиль параметров диммера **DIM220** (`adl006`, 1 поток, диммирование/свитчинг,
аппаратная карта каналов) для `GET_PARAM` / `SET_PARAM` и статусов. Источник —
`devices/dc/stm32_dim220/stm32f4 dim220_CPU_v3.16.0`; на стенде проверялась
прошивка 1.0.1.0.

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `DIM220` |
| Capability | `BLOCKCAP_EXEC \| BLOCKCAP_DC \| BLOCKCAP_DIM` (`0x0007`) |
| Каналы | до 24 (`BLOCK_CHANNELS`); фактическое число — `chm_get_channel_count()` (на стенде 12) |
| Потоки | 1 (`streams_count = 1`) |
| Базовый канал | `DeviceStartChannel`; `ChannelIndex = base + local - 1` (read-only) |
| Кривые | `0` LINEAR, `1` S-CURVE, `2` NONDIM, `3` PARK |
| Backup | 4 секции: `DEVICE`, `EXEC`, `EXEC_CH`, `IGMP` |

## 2. Идентификатор параметра

```text
object_type : u8   // 1=DEVICE, 2=CHANNEL, 3=STREAM, 7=IGMP
index       : u16  // 1-based: канал 1..N, поток 1, слот IGMP 1..32
param       : u16  // код параметра
```

## 3. DEVICE (объект 1), `index = 0`

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | Версия ядра ADLPDS. |
| 1 | `DeviceName` | `STR` | ✅ | ✅ | Имя устройства, до 31 байта; хранится в `device_params.device_label`. |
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
| 80 | `DeviceArtnetNet2Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 2.x. |
| 81 | `DeviceArtnetNet10Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 10.x. |
| 82 | `DeviceArtnetNet2Address` | `U32` | ✅ | ✅ | IP Art-Net 2.x. |
| 83 | `DeviceArtnetNet2Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 2.x. |
| 84 | `DeviceArtnetNet10Address` | `U32` | ✅ | ✅ | IP Art-Net 10.x. |
| 85 | `DeviceArtnetNet10Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 10.x. |
| 127 | `DeviceTargetTemperature` | `U8` | ✅ | ✅ | Целевая температура, `0..60` °C; по умолчанию 45. При миграции старой конфигурации `0` заменяется на `45`. |
| 128 | `DeviceStatusTransport` | `U8` | ✅ | ✅ | `0` — broadcast, `1` — multicast. |
| 129 | `DeviceStatusMulticastAddress` | `U32` | ✅ | ✅ | Своя группа статусов; `0` — нет. |
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | IGMP-подписка; объект `IGMP`, `index = 1..32`. |

Не реализованы: `DevicePriority` (30), `DevicePicture*` (32..34),
`DeviceTimeRequest` (36), `DeviceLocation` (37), экранные/пультовые 120..126,
`DeviceAcnVersion` (126).

## 4. CHANNEL (объект 2), `index = 1..N`

`N` — фактическое число каналов конкретного DIM220 (6/12/24 по аппаратной карте).

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 10 | `ChannelName` | `STR` | ✅ | ✅ | Имя, до 31 байта windows-1251. |
| 11 | `ChannelIndex` | `U16` | ✅ | ❌ | Глобальный номер; вычисляется из `base + local - 1`. Только чтение. |
| 12 | `ChannelControl` | `U8` | ✅ | ✅ | `0` — прямое/DC, `1` — DMX. |
| 13 | `ChannelStreamId` | `U32` | ✅ | ✅ | Упакованный поток: `(type << 16) \| universe`. |
| 14 | `ChannelPatch` | `U16` | ✅ | ✅ | Патч DMX, `0..512`; `0` — без патча. |
| 15 | `ChannelWide` | `U8` | ✅ | ✅ | `0` — 8 бит, `1` — 16 бит. |
| 16 | `ChannelType` | `U8` | ❌ | ❌ | Тип канала пульта; DIM220 не поддерживает. |
| 17 | `ChannelCurve` | `U8` | ✅ | ✅ | `0..3`; значения `>3` дают нулевой выход. |
| 18 | `ChannelPreheat` | `U8` | ✅ | ✅ | Преднакал, `0..100` %. |
| 19 | `ChannelLimit` | `U8` | ✅ | ✅ | Лимит, `0..100` %. |
| 20 | `ChannelSwitchDelay` | `U32` | ✅ | ✅ | Задержка переключения, мс. |

`ChannelPatch=512` поддерживается после синхронизации библиотеки DIM220; для
16-битного поля нужен адрес `≤511`.

## 5. STREAM (объект 3), `index = 1`

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 60 | `StreamId` | `U32` | ✅ | ✅ | `(type << 16) \| universe`. |
| 61 | `StreamStart` | `U16` | ✅ | ✅ | Стартовый адрес, `1..512`. |

У DIM220 один поток. Типы: `STREAM_NONE=0`, `DMX=1`, `ARTNET=2`, `ACN=3`,
`DEVICE=4`.

## 6. IGMP (объект 7)

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | Multicast-подписка; `index = 1..32`. |

`DeviceStatusTransport`/`DeviceStatusMulticastAddress` — DEVICE-коды 128/129.

## 7. Статусы

| Поле | Код | Содержимое |
|---|---:|---|
| Базовый статус | — | `type = "DIM220"`, UUID, block, system_id, capability `EXEC\|DC\|DIM`, флаги запросов. |
| `STATUS_FIELD_EXEC` | 1 | `base_channel`, фактическое число каналов, состояние/приоритет каждого канала. |
| `STATUS_FIELD_DIM_STREAM_STATUS` | 12 | Один поток: активный индекс, universe, start, flags, index. |
| `STATUS_FIELD_EXEC_EXTENDED` | 9 | Конфигурация/измерения: control type, stream channel, preheat/limit/curve/patch/control, universe/type, current, power, type, position section/channel, phase, setpoint 8/16. |
| `STATUS_FIELD_DIM_COMMON_STATUS` | 14 | `status`, температура, `target_temperature` из `DeviceTargetTemperature`, `fan_speed`, флаги silent/autostart. |
| `STATUS_FIELD_DIM_RACKS_STATUS` | 11 | Полки: количество/тип, температура, статусы каналов. |
| `STATUS_FIELD_DIAG` | 15 | multicast-адрес, transport, IGMP count, devices count. |

`STATUS_FIELD_DIM_FAN_STATUS` не отправляется. `target_temperature` теперь не
константа 45, а значение параметра 127.

## 8. Финализация записи

1. Записать параметры.
2. Последним полем — `DeviceConfiguration = 0` (`U8`, `DEVICE`).

`DeviceConfiguration=0` применяет и сохраняет конфигурацию; каналы/поток
сохраняются через `saveConfigs` примерно через 1 с. `DeviceFirmware=0` — флаг
запроса прошивки, не сохранение; MCP `finalize=true` добавляет только
`DeviceConfiguration=0`.

## 9. Backup

DIM220 поддерживает backup (`has_backup_support` = true), 4 секции. Порядок и
размеры (для 12-канального блока; `EXEC_CH` зависит от аппаратной карты):

| № | Тип | Код | Блоков | Размер блока | Что внутри |
|---:|---|---:|---:|---:|---|
| 1 | `DEVICE` | `0x01` | 1 | 276 | `str_config_device_params`: имя, IP/MAC, block, Art-Net, `target_temperature`, флаги. |
| 2 | `EXEC` | `0x06` | 1 | 74 | `str_config_exec_device_params`: `base_channel`, поток 1 (тип/universe/start). |
| 3 | `EXEC_CH` | `0x09` | 12 | 76 | `str_config_exec_channel_params`: имя, режим, поток, patch, wide, curve, preheat, limit, delay. |
| 4 | `IGMP` | `0x10` | 1 | 140 | `str_config_igmp_params`: transport, своя группа, 32 подписки. |

Итого для 12 каналов — 1402 байта данных (`.adlb`-файл — 1746 байт).
`EXEC_CH` отдаёт фактическое число каналов (`chm_get_channel_count()`), поэтому
для 6/24-канальных блоков число блоков будет 6/24.

Чтение идёт из живого модуля `dim220->exec` (не из flash), запись обновляет
живые каналы/поток и вызывает `mark_changed()` + `mark_configuration_changed(true)`;
дальше `saveConfigs` сохраняет каналы, а `onConfigChanged` — `EXEC`/DEVICE.
Восстановление проверено вживую: patch канала 1 менялся на 77, после restore
вернулся 0.

## 10. Примеры

```text
adlp_read_device_params device="DIM220:1"
adlp_read_params device="DIM220:1" requests=[
  {"object":"device","code":"DeviceName"},
  {"object":"device","code":"DeviceStartChannel"},
  {"object":"device","code":"DeviceTargetTemperature"},
  {"object":"stream","index":1,"code":"StreamId"},
  {"object":"stream","index":1,"code":"StreamStart"}
]
```

Запись канала и базы:

```text
adlp_write_params device="DIM220:1" finalize=false verify=true fields=[
  {"object":"device","code":"DeviceName","value":"DIM220-1"},
  {"object":"device","code":"DeviceStartChannel","value":"1"},
  {"object":"device","code":"DeviceTargetTemperature","value":"45"},
  {"object":"channel","index":1,"code":"ChannelName","value":"Канал 1"},
  {"object":"channel","index":1,"code":"ChannelControl","value":"1"},
  {"object":"channel","index":1,"code":"ChannelStreamId","value":"131072"},
  {"object":"channel","index":1,"code":"ChannelPatch","value":"1"},
  {"object":"device","code":"DeviceConfiguration","value":"0"}
]
```

`ChannelStreamId=131072` = `0x00020000` — Art-Net universe 0.

Backup/restore:

```text
adlp_backup_info device="DIM220:1"
adlp_backup_save device="DIM220:1" path="dim220.adlb"
adlp_backup_restore device="DIM220:1" path="dim220.adlb" confirm=true
```

## 11. Ограничения

- **`ChannelIndex` — только чтение**; база задаётся `DeviceStartChannel`.
- **`ChannelCurve`**: реально работают `0..3`; `>3` дают нулевой выход.
- **`ChannelPatch`**: `0..512`; `512` — только для 8-битного поля.
- **`StreamStart`**: `1..512`; вне диапазона игнорируется.
- **`DevicePriority` не поддерживается**; целевая температура — поддерживается.
- **`DeviceTargetTemperature` и миграция:** в старых конфигурациях это поле
  было `spare` и читалось как `0`. При первом запуске прошивки с поддержкой
  целевой температуры `0` (и значения `>60`) заменяются на `45`, после чего
  сохраняется признак `settings_magic`; явно заданный `0` после миграции
  сохраняется. Поле доступно в меню **Common settings** как `Target temp`.
- **Backup поддерживается** — 4 секции `DEVICE`/`EXEC`/`EXEC_CH`/`IGMP`, см. §9.
- `DeviceName` и `DeviceTargetTemperature` добавлены в прошивку; на старых
  прошивках их может не быть, проверяйте чтением.

## 12. Источники

- `devices/dc/stm32_dim220/.../source/adpl/7.0.0/dim220.cpp/.h` — DIM220, статусы,
  target temperature.
- `devices/dc/stm32_dim220/.../source/adpl/7.0.0/adl006_device_settings.cpp/.h` —
  DeviceName, общие DEVICE-параметры и backup-секции DIM220.
- `devices/dc/stm32_dim220/.../source/adpl/7.0.0/adl006_config.h` — параметры и
  `device_label`/`target_temperature`.
- `libraries/adlpds7/devices/dim220.cpp/.h` — каналы, один поток.
- `libraries/adlpds7/core/modules/exec.cpp`/`exec_dmx.cpp` — общие параметры.
- `soft/adlpds7_cs_config/AdlpLib/LiveConfig/LiveConfigCodec.cs` — эталон чтения/записи.

## 13. Статус проверки

**Живой DIM220 (2026-12-07, прошивка 1.0.2.2):** найден по адресу `.198`, UUID
`324d4944-3032-…-0001`, block 1, `capability=7` (`EXEC|DC|DIM`), 12 каналов,
`base_channel=1`. Прочитано:

- `CoreVersion=7.0.2.2`, block 1, IP `.198`, MAC `00:12:B1:7D:0C:2D`,
  `DeviceStartChannel=1`, `DeviceSystemId=0`;
- `DeviceName` — `STR` (после SET — `DIM220`), `DeviceTargetTemperature` — `U8`
  (после SET — `45`), `DeviceArtnetNet2Enabled=1`, `DeviceArtnetNet10Enabled=0`,
  Art-Net 2/10 адреса `0`;
- `DeviceStatusTransport=1` (multicast), своя группа `239.251.1.1`,
  IGMP slot1 `239.251.11.1`;
- stream 1: `StreamId=0x00010001` (DMX, universe 1), `StreamStart=1`;
- все 12 каналов: имена `NO CONFIG`, `ChannelControl=0` (DC),
  `ChannelStreamId=0x00040000` (device), patch 0, wide 0, curve 0,
  preheat 0, limit 100, delay 0; `ChannelIndex=1..12`.

**Проверено записью (2026-12-07):**

- `DeviceName` — SET/GET `DIM220` (OK);
- `DeviceTargetTemperature` — SET/GET `45` (OK). На сохранённой старой
  конфигурации поле было `0`; после сброса настроек прошивка ставит `45`;
- `ChannelPatch` — SET/GET `512`, затем возврат `0` (OK).

`DevicePriority`, `DeviceLocation`, picture/time и экранные параметры
по-прежнему `undefined` — DIM220 их не поддерживает. Статус
`DIM_COMMON_STATUS.target_temperature` теперь берётся из параметра 127, а не
жёстко 45.

- Миграция: в старых конфигурациях `target_temperature` было `spare` и читалось
  как `0`; при первом запуске прошивки с исправлением `0`/`>60` заменяются на
  `45`, затем сохраняется `settings_magic`. В меню **Common settings** добавлено
  поле `Target temp` (`0..60`).
- Исправление собрано (Keil, 0 ошибок) и **залито на DIM220 удалённо**
  (2026-12-07) новым кодом загрузчика: запись по байтовому смещению, 0 ошибок.
  После перезагрузки: `DIM220 1.0.2.2`, `DeviceName=DIM220`,
  `DeviceTargetTemperature=45`.
- Первая попытка заливки старым кодом падала на `WRITE block 1`: MCP отправлял
  номер блока, а DIM220 1.0.2.1+ ждёт байтовое смещение. Исправлено
  версионно (DIM220 >= 1.0.2.1, PU6 >= 1.0.1.1 — смещение).
- MCP перезагружен (`opencode reload`): `adlp_read_device_params` теперь
  показывает `DeviceTargetTemperature` (45), `adlp_backup_info` — тип `IGMP`;
  удалённая заливка DIM220/PU6 идёт по байтовому смещению. Ветка миграции
  `0 -> 45` на живом устройстве отдельно не воспроизводилась: перед успешной
  заливкой target был `45`; логика собрана и выполняется при
  `settings_magic != 0xA5`.
- Backup проверен вживую: 4 секции, 1402 байта данных; `adlp_backup_save` →
  изменение `ChannelPatch` 1 → 77 → `adlp_backup_restore` → patch снова 0;
  `verified=true`, несовпадений нет.
- Матрица выше — по исходникам; полная сборка DIM220 выполнена (Keil,
  2026-12-07), прошивка на стенде проверена.
