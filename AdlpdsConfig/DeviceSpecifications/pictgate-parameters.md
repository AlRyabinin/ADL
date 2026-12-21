# PICTGATE: параметры конфигурации ADLPDS 7

Профиль гейта **PICTGATE** (`stm32_pictnetgate`) для `GET_PARAM` /
`SET_PARAM`, 4 gate-конвейеров, 48 exec-каналов, картин и backup.
Live-проверка: **2026-12-09**, `PICTGATE 1.0.1.3`, block 2,
`192.168.1.115`.

До обновления устройство отдавало `DETECT = NETGATE 7.0.1.19` (старая
идентичность), в нём не было `DeviceStatusTransport`/`IgmpAddress` и
IGMP-секции backup. Обновление `7.0.1.19 → 1.0.1.3` выполнено по ADLP
с `force=true` (тип файла `PICTGATE` не совпадал со старым `NETGATE`).

## 1. Кратко

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `PICTGATE` |
| Каналы | 48 exec-каналов, `baseChannel = 560` |
| Gate-конвейеры | 4 |
| Картины | `CONFIG_COUNT_PICTURES = 24`, chunk 1024 |
| Backup | 7 секций: DEVICE/HARDWARE/ADLP/GATE_CH/EXEC_CH/PICTURES/IGMP |
| Прошивка live | `PICTGATE 1.0.1.3` |

## 2. DEVICE

- `DeviceName = "PICTGATE"` (устанавливается и читается).
- `DeviceBlock = 2`, `DeviceNetIP = 192.168.1.115`.
- `DeviceStartChannel = 560`.
- `DevicePriority` — `undefined` (у гейта нет).
- `DeviceStatusTransport = 0` (broadcast), `DeviceStatusMulticastAddress = 0`.
- IGMP-объект: `IgmpAddress` (код 200) читается/пишется, слоты 1..32.

## 3. GATE_CONVEYOR

Live-конвейеры 1–4:

| Канал | SourceA | Destination |
|---:|---|---|
| 1 | `acn:1` | `dmx:0` |
| 2 | `acn:2` | `dmx:1` |
| 3 | `acn:3` | `dmx:2` |
| 4 | `acn:4` | `dmx:3` |

`SourceSelect = A`, `SumType = MAX`, остальные поля — default.

## 4. Backup

| № | Тип | Блоков | Размер | Итого |
|---:|---|---:|---:|---:|
| 1 | `DEVICE` | 1 | 208 | 208 |
| 2 | `HARDWARE` | 1 | 32 | 32 |
| 3 | `ADLP` | 1 | 80 | 80 |
| 4 | `GATE_CH` | 4 | 40 | 160 |
| 5 | `EXEC_CH` | 48 | 48 | 2304 |
| 6 | `PICTURES` | 24 | 1024 | 24576 |
| 7 | `IGMP` | 1 | 140 | 140 |

Итого 27 500 байт данных; `.adlb` — 28 030 байт. Полный
`adlp_backup_info(download_data=true)` / `adlp_backup_save` /
`adlp_backup_inspect` / `adlp_backup_restore(confirm=true, verify=true)`
прошли: `verified=true`, `mismatches=[]`.

`IGMP` добавлен в конец `sections[]`, старые индексы 1–6 не сдвигаются.
`EXEC_CH` и `PICTURES` — родные секции PICTGATE, не путать с
`INDIGO_CH` у INDIGATE.

## 5. IGMP/multicast

Механизм полностью поддерживается 1.0.1.3: `DeviceStatusTransport`,
`DeviceStatusMulticastAddress`, `IgmpAddress`, backup-секция `IGMP`.
Настройка не фиксировалась (устройство осталось в broadcast); примеры
записи и матрица — в [gates-igmp.md](gates-igmp.md).

## 6. Образ

`firmware/PICTGATE-1.0.1.3-20261209.adlfw` (и `.hex`/`.bin`/`.alf`).

## 7. Совместимость с NETGATE

Плата PICTGATE использует тот же EEPROM **24C64 (8 КБ)** и совместимый
pinout UART/DMX, что и NETGATE. Проверено live 2026-12-09:

- на PICTGATE-плату (block 2, `192.168.1.115`) залит **NETGATE 1.0.1.3**
  (`force=true`), устройство поднялось как `NETGATE`, 5 секций backup,
  IGMP/multicast и restore проверены;
- после теста возвращены **PICTGATE 1.0.1.3** и backup.

Нюанс: при восстановлении старого PICTGATE-бэкапа после теста секция
`EXEC_CH` дала одно расхождение (нормализация/пересечение с NETGATE-IGMP);
свежий backup после восстановления — `verified=true`. Для боевого
восстановления лучше снимать свежий backup PICTGATE.
