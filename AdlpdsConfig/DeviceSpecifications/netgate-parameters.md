# NETGATE: параметры конфигурации ADLPDS 7

Профиль гейта **NETGATE** (`stm32_netgate`, прошивка 1.0.1.4) для
`GET_PARAM` / `SET_PARAM`, gate-конвейеров и backup. Документ составлен по
исходникам; **live-проверка — 2026-12-09** на идентичной плате PICTGATE.

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `NETGATE` |
| Назначение | DMX/Art-Net/sACN-гейт, 4 конвейера |
| Gate-конвейеры | `CONFIG_COUNT_CHANNEL = 4`; фактическое число — `gt_GetChannels()` (может быть 2/4) |
| Потоки | у каждого конвейера 4 StreamId: источник A/B/C и назначение |
| Backup | 5 секций: `DEVICE`/`HARDWARE`/`ADLP`/`GATE_CH`/`IGMP` |
| Прошивка | `NETGATE-1.0.1.4` |

## 2. DEVICE (объект 1), `index = 0`

По исходникам подтверждены:

| Код | Имя | Тип | GET | SET | Где хранится |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | ядро |
| 1 | `DeviceName` | `STR` | ✅ | ✅ | `adlp_params.uniq.name[16]` (до 15 символов) |
| 2 | `DeviceBlock` | `U16` | ✅ | ✅ | `adlp_params.uniq.block` |
| 3 | `DeviceNetIP` | `U32` | ✅ | ✅ | `device_params.network.ip` |
| 4 | `DeviceNetMask` | `U32` | ✅ | ✅ | `device_params.network.mask` |
| 5 | `DeviceNetGateway` | `U32` | ✅ | ✅ | `device_params.network.gateway` |
| 6 | `DeviceNetMAC` | `RAW[6]` | ✅ | ✅ | `device_params.network.mac` |
| 7 | `DeviceConfiguration` | `U8` | ✅ | ✅ | ядро; запись `0` — применить |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | ✅ | `adlp_params.uniq.uuid` |
| 9 | `DeviceFirmware` | `U8` | ✅ | ✅ | флаг запроса прошивки |
| 35 | `DeviceSystemId` | `U32` | ✅ | ✅ | `adlp_params.uniq.sid` |
| 80 | `DeviceArtnetNet2Enabled` | `U8` | ✅ | ✅ | `device_params.network.flags` |
| 81 | `DeviceArtnetNet10Enabled` | `U8` | ✅ | ✅ | `device_params.network.flags` |
| 82 | `DeviceArtnetNet2Address` | `U32` | ✅ | ✅ | `device_params.network.artnet_ip2` |
| 83 | `DeviceArtnetNet2Netmask` | `U32` | ✅ | ✅ | `device_params.network.artnet_nm2` |
| 84 | `DeviceArtnetNet10Address` | `U32` | ✅ | ✅ | `device_params.network.artnet_ip10` |
| 85 | `DeviceArtnetNet10Netmask` | `U32` | ✅ | ✅ | `device_params.network.artnet_nm10` |

**Проверить live:** `DevicePriority` (30), `DeviceStartChannel` (31),
`DeviceStatusTransport` (128), `DeviceStatusMulticastAddress` (129),
`DevicePictureSwitchTime/Stream/FrameTime` (32–34), `DeviceLocation` (37),
`DevicePageCount/Brightness/Sleep/AcnVersion` (120–126).
В исходниках NETGATE их обработчиков не найдено; часть может обслуживаться
ядром (`StatusTransport`/IGMP), часть — отсутствовать.

`DeviceName` у NETGATE короче, чем у других устройств: поле 16 байт
(`adlp_params.uniq.name[16]`), а не 32. Это стоит подтвердить live.

## 3. GATE_CONVEYOR (объект 101)

`index = 0` — свойства всего устройства; `index = 1..COUNT` — конвейеры.

| Код | Имя | Тип | Индекс | Примечание |
|---:|---|---|---:|---|
| 150 | `GateConveyorRecordable` | `U8` | 1..N | 0/1 |
| 151 | `GateConveyorSourceA` | `U32` | 1..N | StreamId |
| 152 | `GateConveyorSourceB` | `U32` | 1..N | StreamId |
| 153 | `GateConveyorSourceC` | `U32` | 1..N | StreamId |
| 154 | `GateConveyorDestination` | `U32` | 1..N | StreamId |
| 155 | `GateConveyorSourceSelect` | `U8` | 1..N | 0=A, 1=сумма B/C, 2=приоритет B над C |
| 156 | `GateConveyorSumType` | `U8` | 1..N | 0=максимум, 1=последний активный, 2=замена |
| 157 | `GateConveyorSumBFrom` | `U16` | 1..N | замена B, с канала |
| 158 | `GateConveyorSumBTo` | `U16` | 1..N | замена B, по канал |
| 159 | `GateConveyorSumCFrom` | `U16` | 1..N | замена C, с канала |
| 160 | `GateConveyorSumCTo` | `U16` | 1..N | замена C, по канал |
| 161 | `GateConveyorFrequency` | `U8` | 1..N | 0 — постоянно; `>2` приводится к 0 |
| 162 | `GateConveyorTimeouted` | `U8` | 1..N | 0/1; флаг таймаута |
| 163 | `GateConveyorRdmEnabled` | `U8` | 1..N | 0/1 |
| 164 | `GateConveyorCount` | `U8` | 0 | **RO**, фактическое число конвейеров |

StreamId: `(type << 16) | universe`, типы `0` none, `1` DMX, `2` Art-Net,
`3` sACN. `SourceSelect`/`SumType` вне диапазона игнорируются; `Frequency`
вне `0..2` сбрасывается в 0. `SumB/C` диапазоны не валидируются прошивкой.

## 4. Backup

| № | Тип | Код | Блоков | Размер | Что внутри |
|---:|---|---:|---:|---:|---|
| 1 | `DEVICE` | `0x01` | 1 | 208 | network + customize + rdm |
| 2 | `HARDWARE` | `0x0E` | 1 | 32 | uuid, mode, type, rdm, spare |
| 3 | `ADLP` | `0x07` | 1 | 80 | name, block, uuid, sid, base_channel, pictures[4] |
| 4 | `GATE_CH` | `0x0D` | 4 | 40 | source A/B/C, dest, select/sum/freq/flags, sum ranges |
| 5 | `IGMP` | `0x10` | 1 | 140 | transport, своя группа, 32 подписки |

Итого 620 байт данных; ожидаемый `.adlb` — около 964 байт (заголовок/CRC).
`GATE_CH` читается/пишется по 1-based блоку без сдвига (off-by-one нет);
после записи вызываются `mark_changed()` и `mark_configuration_changed(true)`.

**IGMP-секция добавлена** пятой (в конец, старые индексы 1–4 не сдвигаются):
`0x10`, 1 блок × 140, чтение/запись через `igmp_params` и
`adlp_SyncIgmpParams`/`adlp_ApplyIgmpParams`. Сборка NETGATE — 0 ошибок;
live-проверка секции — после подключения NETGATE.

В 1.0.1.3 общий для гейтов `read_backup_data` переведён на выровненный
буфер (см. [gates-igmp.md](gates-igmp.md)), чтобы `GATE_CH`/`EXEC_CH` не
падали на невыровненном `response->data` (+10 байт заголовка). Сборка
1.0.1.3 — 0 ошибок.

В 1.0.1.4 исправлена синхронизация конвейеров при записи через ADLP
(`sync_config_channels()` перед `applyFirmwareChannels()`). Сборка —
0 ошибок.

## 5. Что проверить вживую (2026-12-09)

1. **Идентификация**: `adlp_get_device device="NETGATE:1" includeParams=true`.
   Сверить `status.type = NETGATE`, block, UUID, capability, поля статуса.
2. **DEVICE**:
   ```text
   adlp_read_device_params device="NETGATE:1"
   adlp_read_params device="NETGATE:1" requests=[
     {"object":"device","code":"DeviceStartChannel"},
     {"object":"device","code":"DevicePriority"},
     {"object":"device","code":"DeviceStatusTransport"},
     {"object":"device","code":"DeviceStatusMulticastAddress"},
     {"object":"device","code":"DevicePictureSwitchTime"},
     {"object":"device","code":"DevicePictureStream"},
     {"object":"device","code":"DevicePictureFrameTime"}
   ]
   ```
   Отметить, что реально отвечает, а что `undefined`. Проверить длину
   `DeviceName` (16/31) и совпадение `DeviceBlock` с `status.block`.
3. **Конвейеры**:
   ```text
   adlp_read_params device="NETGATE:1" requests=[
     {"object":"gate_conveyor","index":0,"code":"GateConveyorCount"}
   ]
   ```
   Затем для `index = 1..COUNT` прочитать коды 150..164. Сверить `COUNT` с
   `gt_GetChannels()` и с числом блоков `GATE_CH` в backup.
4. **Backup**:
   ```text
   adlp_backup_info device="NETGATE:1"
   adlp_backup_save device="NETGATE:1" path="netgate.adlb"
   adlp_backup_inspect path="netgate.adlb"
   ```
   Ожидается 5 секций и 620 байт данных. Проверить, что `GATE_CH` — 4×40,
   `DEVICE/HARDWARE/ADLP/IGMP` — 208/32/80/140.
5. **Запись/restore**: изменить `GateConveyorSourceSelect` или `Frequency`
   у канала 1, сохранить backup, восстановить и проверить, что изменился
   именно блок 1 (а не 2). Отдельно проверить `DeviceName`/`DeviceStartChannel`.
6. **IGMP**: прочитать `DeviceStatusTransport`/`DeviceStatusMulticastAddress`
   и `IgmpAddress` (объект 7, index 1..); проверить, что `adlp_backup_info`
   показывает пятую секцию `IGMP` 1×140 и что restore меняет подписки.

## 5.1. Live-проверка 2026-12-09 (NETGATE 1.0.1.3 на плате PICTGATE)

Плата PICTGATE (block 2, `192.168.1.115`) перепрошита NETGATE 1.0.1.3
(`force=true`, т.к. старый тип был PICTGATE). Проверено live:

- `DETECT = NETGATE 1.0.1.3`, статус `type = NETGATE`.
- `DeviceName = "NETGATE"`, block 2, IP `.115`;
  `DeviceStartChannel`/`DevicePriority` — `undefined` (у NETGATE нет).
- Backup: **5 секций**, 620 байт данных, `.adlb` 1026 байт;
  save/inspect/restore — `verified=true`, `mismatches=[]`.
- Gate-конвейеры 1–4: `acn:1..4 → dmx:0..3`.
- IGMP: `DeviceStatusTransport=1`, своя группа `239.251.1.3`,
  `IgmpAddress` slot 1 = `239.251.1.1`; статус показал
  `status_transport=multicast`, `igmp_count=1`.
- После теста восстановлен **PICTGATE 1.0.1.3** и его backup.

Платы PICTGATE и NETGATE используют одинаковый EEPROM **24C64 (8 КБ)** и
совместимый pinout UART/DMX; NETGATE-прошивка на PICTGATE-плате работает.

## 5.2. sACN-выход и подмена платы (2026-12-11)

Плата PICTGATE (block 2, `192.168.1.115`) перепрошита **NETGATE 1.0.1.8**
(`force`, тип PICTGATE → NETGATE); перед этим сохранён её бэкап
`firmware/pictgate-115-before-netgate.adlb` (7 секций).

Проверка ACN→ACN (`GateConveyor 1: acn:1 → acn:201`, `AcnProbe --multicast
--tx 1 --rx 201`): **2 Гц — 121/121, 44 Гц — 1344/1344, 0 потерь**,
задержка ~2 мс (чистый софт-путь, без DMX).

Почему «sACN не работал»:

- Параметр **126 `DeviceAcnVersion`** объявлен в протоколе (0 = draft v2,
  1 = release v3), но в прошивке **не был реализован**: чтение отдавало
  пустое значение, запись игнорировалась. В конфиге от PICTGATE стоял v2,
  и гейт слал **sACN draft v2**, который приёмники E1.31 не понимают
  (в захвате видно `flagsAndLen = 0x724A`, длина 602 байта).
- В 1.0.1.5 get/set реализованы и применяются сразу через `acn_setVersion()`.
- В 1.0.1.6+ Source Name берётся из настроек (было жёстко `"DMX Player"`),
  пакет обнуляется перед заполнением.
- В 1.0.1.8 `DeviceName` синхронизирует ShortName/LongName и Source Name.
  Запись того же имени — no-op, поэтому для применения пишется другое имя
  и возвращается нужное.

## 5.3. DMX-петля и CCM RAM (2026-12-11)

Петля на обычном NETGATE (порт 1 = `acn:1 → dmx:0`, порт 2 = `dmx:1 →
acn:201`, патч 1→2): **2 Гц — 121/121, 44 Гц — 1018 подтверждено,
0 потерь**, задержка ~35 мс.

**Почему DMX-выход не работал вообще.** В scatter-файле объект `dmx.o`
(`+ZI`) лежал в **RW_IRAM2 по адресу 0x10000000 — это CCM RAM**, а DMA
контроллера STM32F4 в CCM не имеет доступа. Итог: каждая TX-DMA для DMX
обрывалась с `FEIF/TEIF`, `NDTR` не уменьшался, `TCIF` не выставлялся,
прерывание не приходило — автомат отправки залипал на шаге 3, а
`ser_IsBusy()` навсегда оставался `true`. Из-за этого `dmx_Main()`
(он вызывается после проверки busy) не выполнялся даже для копирования
`NewData → Buffer`, т.е. DMX не выходил ни на одном порту.

Исправление (1.0.1.19): `dmx.o` перенесён в `RW_IRAM1` (SRAM), scatter
**зафиксирован в репозитории** (`netgate.sct`), в проекте
`umfTarg=0`, `useFile=1`. Проверка: `DMX` в map по адресу `0x200007E4`.

Диагностика (объект `device`):

| Код | Что отдаёт |
|-----|------------|
| 140 / 141 / 142 | первые слоты выхода порта 1 / входа канала 1 / входа канала 0 |
| 143 | `transmit`, `sendFlag`, `newData`, `master`, `disabled`, `serBusy` |
| 144 / 145 | слоты 0..3 `NewData` / число ненулевых слотов в `Buffer` |
| 146 / 147 / 148 | шаг автомата DMX / `USART->SR` / `USART->CR1` |
| 165 / 166 / 167 | `NDTR` TX-DMA / `CR` TX-DMA / `USART->CR3` |
| 168 / 169 | `RCC->AHB1ENR` / маски инициализации UART и DMA |
| 170 | `DMA1->LISR` (флаги ошибок/TC) |

Коды **150–164 заняты** параметрами конвейера (`GATE_CONVEYOR_*`) —
использовать их для диагностики нельзя, базовый класс перехватывает.

## 6. Источники

- `devices/gates/stm32_netgate/source/adlp/netgate_device_settings.cpp/.h` —
  DEVICE, Art-Net, backup-секции.
- `devices/gates/stm32_netgate/source/adlp/netgate.cpp/.h` — модуль гейта.
- `devices/gates/stm32_netgate/source/adlp/netgate_config.h` — структуры,
  `CONFIG_COUNT_CHANNEL = 4`, IGMP.
- `devices/gates/stm32_netgate/libraries/adlpds7/devices/netgate.cpp/.h` —
  gate-конвейеры, коды 150..164.
- `devices/gates/stm32_netgate/libraries/adlpds7/devices/types/gate_channel.h` —
  `str_gate_channel_params` (40 байт), StreamId, sum/source enums.
- `devices/gates/stm32_netgate/source/settings/settings.cpp/.h` — хранение.

## 7. Статус

- Матрица и размеры — по исходникам; размеры подтверждены компилятором:
  DEVICE 208, HARDWARE 32, ADLP 80, GATE_CH 40, IGMP 140.
- IGMP-секция backup добавлена пятой; сборка NETGATE — 0 ошибок.
- Live-проверка 2026-12-09 выполнена на плате PICTGATE (NETGATE 1.0.1.3);
  затем восстановлен PICTGATE 1.0.1.3 и его backup.
- **1.0.1.4**: `onConfigChanged()` сначала вызывает
  `sync_config_channels()`, затем `applyFirmwareChannels()` — иначе
  параметры конвейера, записанные через ADLP, затирались старыми
  значениями из `channel_params`. Тот же баг был в PICTGATE, MOBIGATE и
  NETGATE8 и также исправлен.
- PICTGATE и NETGATE — **одна и та же плата** (24C64, одинаковый pinout),
  поэтому live-проверка NETGATE на PICTGATE-плате считается полноценной.
  Если платы разойдутся, пункты §5 нужно прогнать заново.
