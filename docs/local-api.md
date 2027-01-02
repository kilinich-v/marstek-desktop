# Marstek Local API: методи й відповіді

Джерела: відповіді справжньої Venus E 3.0 на прошивці 148 (1 січня 2027, MAC та назву мережі замінено) і офіційний документ [Marstek Device Local API, ред. 4.0](https://static-eu.marstekenergy.com/ems/resource/agreement/MarstekDeviceOpenApi.pdf).

Це не HTTP: адрес-роутів немає. Запит – один JSON у UDP-пакеті на порт 30000, метод вказано в полі `method`. Пароля немає.

```json
{"id": 1, "method": "ES.GetStatus", "params": {"id": 0}}
```

Успіх: `{"id": 1, "src": "<пристрій>", "result": {...}}`. Помилка: `{"id": 1, "src": "...", "error": {"code": -32601, "message": "Method not found", "data": 425}}`.

Прошивка 151 (перевірено 2 січня 2027) відповідає на методи читання так само, з тими самими полями й помилками. Відмінність одна: `src` починається з `VNSE3-0-`, а не з `VenusE 3.0-`. `Bat.GetStatus` і запис не перевірялися.

## Читання: працює на прошивці 148

Наведено вміст `result`.

### Marstek.GetDevice
`params: {"ble_mac": "0"}`. Можна надсилати широкомовно, щоб знайти станцію.
```json
{"device": "VenusE 3.0", "ver": 148, "ble_mac": "aabbccddeeff", "wifi_mac": "112233445566", "wifi_name": "MY_HOME", "ip": "192.168.1.11"}
```

### ES.GetStatus
```json
{"id": 0, "bat_soc": 100, "bat_cap": 5120, "pv_power": 0, "ongrid_power": 0, "offgrid_power": 152, "total_pv_energy": 0, "total_grid_output_energy": 0, "total_grid_input_energy": 7801, "total_load_energy": 0}
```
| Поле | Значення |
|---|---|
| `bat_soc`, `bat_cap` | заряд, %; ємність, Вт·год |
| `pv_power` | сонце, Вт |
| `ongrid_power` | мережа, Вт: мінус – бере з мережі, плюс – віддає |
| `offgrid_power` | резервний вихід, Вт |
| `bat_power` | батарея, Вт. Є в документі, прошивка 148 не повертає |
| `total_pv_energy` | сонце всього, 0,01 кВт·год |
| `total_grid_output_energy`, `total_grid_input_energy`, `total_load_energy` | віддано в мережу, взято з мережі, спожито навантаженням, Вт·год |

### ES.GetMode
```json
{"id": 0, "mode": "Manual", "ongrid_power": 0, "offgrid_power": 149, "bat_soc": 100}
```
`mode`: `Auto`, `AI`, `Manual`, `Passive`, `UPS`. За документом додатково: в Auto та AI – поля лічильника як в `EM.GetStatus`; у Manual – `manual_cfg` із розкладом (прошивка 148 не повертає); у Passive – `power`, `cd_time`, `remain_time`.

### EM.GetStatus
```json
{"id": 0, "ct_state": 0, "a_power": 0, "b_power": 0, "c_power": 0, "total_power": 0, "input_energy": 0, "output_energy": 0}
```
`ct_state`: 1 – лічильник підключено. Потужності фаз у Вт, енергія в 0,1 Вт·год.

### Wifi.GetStatus
```json
{"id": 0, "wifi_mac": "112233445566", "ssid": "MY_HOME", "rssi": -50, "sta_ip": "192.168.1.11", "sta_gate": "192.168.1.1", "sta_mask": "255.255.255.0", "sta_dns": "192.168.1.1"}
```

### BLE.GetStatus
```json
{"id": 0, "state": "connect", "ble_mac": "aabbccddeeff"}
```

## Читання: є в документі, не перевірено або недоступне

| Метод | Прошивка 148 | `result` за документом |
|---|---|---|
| `Bat.GetStatus` | **не надсилали**: є повідомлення, що перезавантажує деякі батареї | `{"id": 0, "soc": 29, "charg_flag": true, "dischrg_flag": true, "bat_temp": 25.0, "bat_capacity": 1489.0, "rated_capacity": 5120.0, "bat_soh": 99.0, "bat_total_input_energy": 1220, "bat_total_output_energy": 975, "backup_input_energy": 0, "backup_output_energy": 0}` |
| `PV.GetStatus` | помилка 424, «не підтримується» | `{"id": 0, "pv1_power": 0, "pv1_voltage": 0, "pv1_current": 0, "pv1_state": 0, …, "pv4_state": 1}` |
| `Energy.GetData` | помилка 425, «невідомий метод» | `{"id": 0, "day_charge": 12, "day_discharge": 45, "mon_charge": 380, "mon_discharge": 1120, "total_charge": 5600, "total_discharge": 18400}`, 0,01 кВт·год |
| `Sys.GetInfo` | помилка 425 | `{"id": 0, "dod": 60, "ble_state": 0, "ble_adv_en": 0, "led_state": 1, "ems_app_ver": 1516, "boot_ver": 18, "set_ver": 2, "bms_ver": 115, "inv_ver": 2111, "max_charge_power": 800}` |
| `Time.Get` | помилка 425 | `{"id": 0, "year": 2026, "month": 11, "day": 13, "hour": 17, "minute": 10, "second": 17}` |
| `Err.Get` | помилка 425 | `{"id": 0, "EMS_ERR": "0x800", "BMS_ERR": "0x0", "INV_ERR": "0x0", "MPPT_ERR": "0x0"}` |
| `Marstek.GetStatus` | помилка 425 | у документі позначено «pending», відповіді не описано |

## Запис: за документом, на справжній станції не перевірялося

Відповідь однакова: `{"id": 0, "set_result": true}`.

| Метод | `params` | Дія |
|---|---|---|
| `ES.SetMode` | `{"id": 0, "config": {...}}`, див. нижче | режим роботи |
| `DOD.SET` | `{"value": 30…88}` | глибина розряду, % |
| `Set.MaxChargePower` | `{"power": 2500}` | найбільша потужність заряджання, Вт |
| `Set.Ver` | `{"version": 0…5}` | версія потужності: 0 – 2500 Вт, 1 – 800, 2 – 600, 3 – 2200, 4 – 1200, 5 – 1500. У прикладі документа стоїть `2500`, що суперечить його ж таблиці |
| `Led.Ctrl` | `{"state": 0/1}` | підсвітка |
| `Ble.Adv` | `{"enable": 0/1}` | видимість Bluetooth |
| `Time.Set` | `{"year", "month", "day", "hour", "minute", "second"}` | годинник |
| `Wifi.SetConfig` | параметри не описано; коди помилок згадують `ssid` і `pass` | Wi-Fi |
| `Sys.Reboot` | `{"type": 1/2/3}`: EMS, INV, BMS | перезавантаження |
| `Reset.Factory` | `{"type": 1/2}`: зі стиранням статистики або без | **заводське скидання** |

`config` для `ES.SetMode`:
```json
{"mode": "Auto",    "auto_cfg": {"enable": 1}}
{"mode": "AI",      "ai_cfg":   {"enable": 1}}
{"mode": "UPS",     "ups_cfg":  {"enable": 1}}
{"mode": "Passive", "passive_cfg": {"power": 100, "cd_time": 300}}
{"mode": "Manual",  "manual_cfg": {"time_num": 1, "start_time": "08:30", "end_time": "20:30", "week_set": 127, "power": 100, "enable": 1}}
```
`power` у Вт: мінус – заряджати, плюс – розряджати. `cd_time` у секундах. `time_num` від 0 до 9. `week_set` – біти днів: 1 – понеділок, 127 – щодня.

## Коди помилок

`code`: -32700 некоректний JSON, -32600 некоректний запит, -32601 методу немає, -32602 хибні параметри, -32603 внутрішня помилка.

`data`: 401 порожньо; 402 немає `{`; 403 пошкоджений JSON або втрата пакета; 404–407 поле `id`; 408–409 поле `method`; 410 немає `params`; 411 немає `ble_mac`; 412–415 `id` у `params`; 416 немає `config`; 417–421 дані Wi-Fi; 422–423 `mode`; 424 функція не підтримується; 425 невідомий метод; 426 недопустиме значення.
