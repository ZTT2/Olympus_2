# Sim Med rig firmware (Meadow F7v2 Feather)

Two boards, same firmware, different `app.config.yaml`:

| Board | `Rig: Kind` | `Output` | Channels on D02, D03, D04, D07 |
|---|---|---|---|
| IV rig | `Iv` | `Motor` (1 kHz PWM) | pumps A, B, C, D |
| Blood rig | `Blood` | `Servo` (50 Hz, 1–2 ms) | valves 1, 2, 3, 4 |

The board joins Wi-Fi from `wifi.config.yaml`, prints its address to the Meadow log, and listens on TCP port 5150.
In Olympus: **Sim Med › Prepare › Devices**, type the address, **Connect**.

## Safety

- The board stops every pump and closes every valve when Olympus disconnects or sends nothing for 3 seconds
  (Olympus pings every second).
- Pins only carry signals: drive pumps through a motor driver or logic-level MOSFET with its own supply, and power
  servos from their own 5–6 V supply with a common ground. Never power a motor or servo from the board.
- Test with water before simulated blood, and keep a manual shut-off on the reservoir.

## Build and deploy

```
dotnet tool install WildernessLabs.Meadow.CLI --global
meadow firmware download
meadow firmware write          # once per board
meadow app run -p Firmware/SimMedRig.Meadow
```

## Protocol (D155)

One ASCII line each way per message. Olympus → board: `HELLO 1`, `PUMP A 125.0` (mL/h), `VALVE 2 0.350` (open
fraction), `PING`, `STOP`. Board → Olympus: `RIG BLOOD 4 1 250 Blood rig` (kind, channels, protocol, mL/min of a fully
open valve, name) for `HELLO`, then `OK` or `ERR reason` for each line.
