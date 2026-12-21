# PU6: параметры конфигурации ADLPDS 7

Профиль пульта **PU6** (`pu6`, 6 каналов/групп, без картин, 4–7 кнопок) для
`GET_PARAM` / `SET_PARAM` и статусов. Источник — `devices/dc/pu6`; на стенде
проверялся цветной **PU6CLR 1.0.1.2** (до обновления был 1.0.0.0).

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `PU` (модель `PU6`) |
| Capability | `BLOCKCAP_CTRL` (`0x0010`) |
| Каналы управления | 6 (максимум `MAX_CHANNELS = 8`) |
| Группы | 6, по 36 каналов (`GROUP_COUNT = 6`, `GROUP_CHANNELS = 36`) |
| Картины | **нет**; `c_pu_mini_module` создаётся с `picture_count = 0` |
| Кнопки | 4–6 (BW) / 4–7 (CLR); ADLP-параметры кнопок не реализованы |
| Backup | **не поддерживается** |
| Хранение | EEPROM 512 байт + служебный flash-блок |

## 2. Идентификатор параметра

```text
object_type : u8   // 1=DEVICE, 2=CHANNEL, 4=GROUP, 5=PICTURE, 100=CONTROL_BUTTON
index       : u16  // 1-based
param       : u16  // код параметра
```

## 3. DEVICE (объект 1), `index = 0`

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | Версия ядра. |
| 1 | `DeviceName` | `STR` | ✅ | ✅ | Имя устройства, до 31 байта; хранится в runtime flash-блоке. |
| 2 | `DeviceBlock` | `U16` | ✅ | ✅ | Номер блока; берётся из ядра. |
| 3 | `DeviceNetIP` | `U32` | ✅ | ✅ | IPv4. |
| 4 | `DeviceNetMask` | `U32` | ✅ | ✅ | Маска. |
| 5 | `DeviceNetGateway` | `U32` | ✅ | ✅ | Шлюз. |
| 6 | `DeviceNetMAC` | `RAW[6]` | ✅ | ✅ | MAC. |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | ✅ | UUID; в 1.0.1.2 отдаётся корректно (раньше был нулевой). |
| 30 | `DevicePriority` | `U8` | ✅ | ✅ | Приоритет пульта. |
| 32 | `DevicePictureSwitchTime` | `U16` | ❌ | ❌ | Принудительно запрещён в прошивке: картин у PU6 нет; GET/SET отклоняются. |
| 35 | `DeviceSystemId` | `U32` | ✅ | ✅ | Номер системы; в 1.0.1.2 поддерживается. |
| 128 | `DeviceStatusTransport` | `U8` | ✅ | ✅ | `0` — broadcast, `1` — multicast. |
| 129 | `DeviceStatusMulticastAddress` | `U32` | ✅ | ✅ | Своя группа статусов. |

Все picture-коды (`DevicePictureSwitchTime` 32, `DevicePictureStream` 33,
`DevicePictureFrameTime` 34) и объект `PICTURE` принудительно отклоняются в
прошивке. Не реализованы в 1.0.1.2: `DevicePageCount` (120),
`DeviceTouchscreenSwapX/Y` (121/122),
`DeviceBrightness` (123), `DeviceBrightnessSleep` (124), `DeviceSleepTimeout`
(125), `DeviceAcnVersion` (126), `DeviceTargetTemperature` (127),
`DeviceLocation` (37), Art-Net-параметры (80–85),
`DeviceStartChannel` (31).

## 4. CHANNEL (объект 2), `index = 1..6`

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 10 | `ChannelName` | `STR` | ✅ | ✅ | Имя канала. |
| 11 | `ChannelIndex` | `U16` | ✅ | ✅ | Глобальный номер управляемого канала ADLDC. |

Остальные коды (`ChannelControl`, `ChannelStreamId`, `ChannelPatch`, `ChannelWide`,
`ChannelCurve`, `ChannelPreheat`, `ChannelLimit`, `ChannelSwitchDelay`) для
пульта не реализованы — это управляющие каналы, а не исполнительные.

На стенде: `ChannelIndex` = `1, 2, 27, 4, 5, 6`; канал 3 привязан к блоку 2
(локальный 3 → глобальный 27). Маски владения: блок 1 — `59` (каналы 1,2,4,5,6),
блок 2 — `4` (канал 27).

## 5. GROUP (объект 4), `index = 1..6`

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 50 | `GroupIndex` | `U16` | ✅ | ✅ | Глобальный номер группы. |

Групп 6, в каждой 36 каналов. Конфигурация групп (`GROUP_COUNT × GROUP_CHANNELS`)
хранится в EEPROM по offset 80; ADLP-параметр `GroupIndex` на стенде отдаёт 0
(группы не сконфигурированы).

## 6. PICTURE (объект 5)

Картин у PU6 нет: `c_pu_mini_module` создаётся с `picture_count = 0`
(`devices/pu_mini.cpp`), объект `PICTURE` не поддерживается. В прошивке 1.0.1.2
все picture-коды принудительно отклоняются в `c_pu::on_param_get/set`:
объект `PICTURE` (5) и DEVICE-коды `DevicePictureSwitchTime` (32),
`DevicePictureStream` (33), `DevicePictureFrameTime` (34).

Проверено вживую: GET `DevicePictureSwitchTime` и `PictureName` возвращают пусто,
SET `DevicePictureSwitchTime=1234` и `PictureName="X"` — `ok=false`, значение не
меняется. `DevicePictureSwitchTime` больше не отдаётся как 5000; это наследие
`c_control_mini`, теперь закрыто на уровне PU6.

## 7. CONTROL_BUTTON (объект 100)

Коды `ControlButtonPage` (100), `ControlButtonLocal` (101), `ControlButtonPosX/Y`
(102/103), `ControlButtonIcon` (104), `ControlButtonColor` (105) в 1.0.1.2
возвращают `undefined`; кнопки обслуживаются UI/EEPROM, не ADLP-параметрами.

## 8. Статусы

| Поле | Код | Содержимое |
|---|---:|---|
| Базовый статус | — | `type = "PU"`, UUID, block, capability `CTRL`, флаги. |
| `STATUS_FIELD_OWNER` | 6 | Приоритет, стартовый канал, маски блоков. |
| `STATUS_FIELD_DIAG` | 15 | multicast-адрес, transport, IGMP count. |

`STATUS_FIELD_GLOBAL_GROUPS` PU6 не отправляет (в отличие от PU24).

## 9. Хранение настроек

- EEPROM — **512 байт** (`EeBuffer[512]`).
- `TSettings` — 68 байт; блок с `Magic`/`Checksum` — 76 байт; пишется в EEPROM
  с offset 0.
- Группы — 6 × 36 × 2 = 432 байта, offset 80..511; с настройками не пересекаются.
- **IGMP и `DeviceName`** вынесены в отдельный runtime-блок в flash **sector 10
  (0x080C0000)**: `Magic`, `Checksum`, `TRuntimeSettings`
  (`igmpTransport`, `igmpCount`, `igmpOwnAddress`, 32 адреса, `name[32]`).
- Блок заводских настроек (`settings_WriteAsDefault`) — sector 11 (`0x080E0000`).
- Раньше IGMP-поля входили в `TSettings` (204 байта) и перекрывали группы
  (offset 80); в 1.0.1.2 это исправлено. Старый layout мигрируется при загрузке:
  IGMP переносится в runtime-блок, настройки ужимаются до 68 байт.

## 10. Обновление прошивки

- 1.0.0.0 → 1.0.1.2 удалённо через MCP: 132 176 байт, `completed_ok`, ~7 с.
- Для PU6 < 1.0.1.1 MCP отправляет номер блока (старый `upg_WriteSector`),
  для ≥ 1.0.1.1 — байтовое смещение. Обе ветки проверены.
- После повторной заливки 1.0.1.2 `DeviceName = PU6`, IGMP (multicast
  `239.251.11.1`, 2 подписки) и настройки каналов сохранились — runtime-блок
  в sector 10 не затрагивается обновлением.

## 11. Ограничения

- **Backup не поддерживается** (`has_backup_support` не переопределён).
- Картин нет; все picture-параметры (объект 5 и DEVICE-коды 32/33/34)
  принудительно запрещены в прошивке.
- ADLP-параметры групп/кнопок в 1.0.1.2 в основном не реализованы.
- `DeviceName` по умолчанию пустой; задаётся через SET и сохраняется в flash.
- EEPROM очень тесная: новые поля можно добавлять только в runtime flash-блок,
  не в `TSettings`.

## 12. Источники

- `devices/dc/pu6/source/adlp/pu6.h`, `pu6color.h`, `pu6bw.h` — классы PU6.
- `devices/dc/pu6/source/adlp/adlpll.cpp` — инициализация, каналы, группы, IGMP.
- `devices/dc/pu6/source/adlp/devicesettings.cpp/.h` — DEVICE-параметры.
- `devices/dc/pu6/source/settings/settings.c/.h` — EEPROM + runtime flash-блок.
- `devices/dc/pu6/source/bsp/24c04.c` — EEPROM 512 байт.
- `devices/dc/pu6/source/adlp/pu6.cpp` — фильтр picture-параметров.
- `devices/dc/pu6/libraries/adlpds7/core/modules/control_mini.cpp` — группы.

## 13. Статус проверки

Живой PU6CLR 1.0.1.2: `192.168.1.123`, block 3, UUID
`00365550-0000-…-0003`, MAC `00:7B:0C:57:92:0C`, priority 7, transport
multicast, own `239.251.11.1`, IGMP count 2. Проверено:
`DeviceName` SET/GET `PU6` (переживает перепрошивку), `DeviceBlock = 3`,
`DeviceUUID` не нулевой, `DeviceSystemId = 0`. Picture-параметры (32/33/34 и
объект 5) принудительно отклоняются: GET пусто, SET `ok=false`.
Backup — не поддерживается. Картин нет; группы/кнопки — см. ограничения.
