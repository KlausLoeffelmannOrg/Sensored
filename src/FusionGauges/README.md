# FusionGauges: first iteration

A .NET 11 WinForms driving-diagnostics sample using WARP acquisition, causal pattern fusion,
measured mounting references, four DirectX gauges, and the existing raw recorder.
Configure sources, storage, and calibration **while parked**. The application is
diagnostic software, not a safety-critical driving instrument.

## Build and run

Requires Windows and the .NET 11 SDK with WinForms support. From the repository root:

```powershell
.\build.cmd -source
dotnet run --project src\FusionGauges\WinFormsFusionGauges.WinFormsApp -p:UsePackageDependency=false
```

The root `Sensored.Dev.slnx` groups source ProjectReferences under `WARP`, including
the split `WarpToolkit.WinForms.DirectX.CommonControls` assembly. Use `Sensored.slnx`
(or `.\build.cmd -packages`) only after matching WARP NuGet packages have been
published. Both solutions include Sensored and both app test suites.

## Investigating additional OBD adapters

`ObdAdapterProbe` is a Windows console harness using WARP's Bluetooth discovery
and service inspection. It does not alter the supported-adapter catalog.
Configure and run it only while parked, with other adapter apps closed:

```powershell
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- list
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- inspect "BlueDriver-E1D8"
```

`list` enumerates paired devices. `list --nearby` watches for paired and unpaired
BLE devices for 15 seconds without pairing. The `bluedriver` command also uses
this scan for exact, unambiguous name selection. Other commands use paired
names or a BLE address, which bypasses discovery.
`inspect` reads uncached service metadata and prints JSON; it sends no adapter
commands. Redirect stdout to a local file to retain the profile. Diagnostics go
to stderr. Output includes Bluetooth identifiers; review before sharing.
Discovery/inspection has a 60-second budget; Ctrl+C cancels it. Windows discovery
can stall, so use a BLE address if name discovery times out.

For **confirmed diagnostic UART endpoints only**, `probe <name-or-BLE-address>
<service-uuid> <write-uuid> <notify-uuid>` connects and sends just `ATI\r`, logging
received bytes as hex. Do not guess endpoints from writable/notifiable properties:
firmware, mode, and flow-control characteristics can have the same properties.
The probe requires an ASCII ELM327/STN/OBDLink identity terminated by `>`, with a
five-second response budget and bounded buffer. Missing/binary/rejected responses
exit nonzero. Even a successful identity probe does **not** verify vehicle
telemetry, and does not add a model to WARP's supported list. It never resets the
adapter, clears codes, requests CAN monitoring, or changes bus mode.

### Generic ELM327 BLE investigation (2026-12-05)

The newly paired adapter advertises as **OBDII** and answers `ATI` with
**`ELM327 v1.5`**. The casing label is not a manufacturer identification, and
the reported version does not prove a genuine ELM chip or complete command support.
Its verified diagnostic service is `0000fff0-0000-1000-8000-00805f9b34fb`:
write commands to `0000fff2-0000-1000-8000-00805f9b34fb`, receive notifications
from `0000fff1-0000-1000-8000-00805f9b34fb`. FFF1 also advertises writes;
that does not make it the command endpoint. These endpoints agree with the
[community BLE serial reference](https://github.com/vdvornichenko/obd-ble-serial/blob/main/README.md)
and were confirmed by the live identity exchange.

WARP now exposes **ELM327 (OBDII)** (`ObdAdapterKind.Elm327`) in both apps'
existing enum-driven adapter selectors. Automatic discovery matches only the
exact BLE name `OBDII` (case-insensitive). Endpoint and ELM identity validation
remain mandatory; neither the name nor FFF0 alone establishes compatibility.
The profile reuses the ELM session, without requiring OBDLink's `STDI` extension.

The CLI can reproduce the bounded, read-only production-library assessment:

```powershell
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- elm327 OBDII --live
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- elm327 OBDII --live --speed-only
```

These commands explicitly enable ordinary adapter setup and Mode 01 requests,
unlike the identity-only `probe`. They observe at least ten seconds of polling
and require valid vehicle speed before reporting success. Mixed mode also waits
until all ten library PIDs have a non-pending status; unsupported PIDs remain
unsupported. A failed assessment exits nonzero. They never clear DTCs, request
actuator operations, enter CAN monitoring, or send vehicle-control requests.

Live assessment through `ObdLinkConnection` confirmed CAN replies from three
ECUs (`7E8`, `7E9`, `7EB`), selecting `7E8` consistently. Speed, RPM, commanded
and actual throttle, coolant, fuel level, control-module voltage, ambient
temperature and engine load were valid. PID 5B (Battery) was not advertised and
remained unsupported; HV battery power is unavailable. The adapter accepted all
normal initialization commands and the speed-only `ATCRA7E8`, `ATAT1`, `ATST0A`
and `010D1` path. CAN monitoring, OEM diagnostics, other buses, long-term
reliability and other identically named clones have **not** been validated.
Two ten-second observations measured about **4.1 speed samples/s in mixed mode**
and **7.9 samples/s in speed-only mode**, with about **120 ms** final request
latency. These are short hardware observations, not a 20 Hz guarantee.

### XTOOL Advancer AD20 investigation (2026-12-13)

The paired BLE device **AD20-13303** (`41:3B:18:CA:39:A9`) is an XTOOL Advancer
AD20. `inspect` found the standard **Nordic UART Service** (`6e400001-…`) with the
NUS write characteristic `6e400002-…` and notify characteristic `6e400003-…`, plus
a non-standard `6e400004-…` (write + notify). No RFCOMM service is exposed.

The adapter connected reliably and accepted writes to `6e400002`, but returned
**no bytes at all** to `\r`, `ATI\r` or `ATZ\r` (acknowledged and unacknowledged
writes, MTU 23), with notifications enabled on both `6e400003` and `6e400004`
and three-second waits per command. `probe` timed out with either notify
channel. `6e400004` was never written, because its purpose is undocumented.

**Second session, 2008 Mercedes CLK550 (W209).** The adapter advertised at
−46 dBm with manufacturer ID `0x0A09` and data `413b18ca39a9 02010103` (its own
MAC plus four unknown bytes). GAP Device Name is empty. Reading the CCCD of
either `6e400003` or `6e400004` fails with *GATT Application-specific Error
0x80*, although subscribing succeeds. A 15-second passive listen produced no
notifications. `probe` again timed out. `elm327 --live` failed because WARP's
production ELM327 path requires the FFF0 UART layout, which the AD20 lacks.
A raw matrix of `\r`, `ATZ`, `ATI`, `AT@1`, `ATE0`, `ATSP0`, `0100`, `STI` and
`ATRV`, each with `\r`, `\r\n` and `\n` terminators and both write modes
(54 writes, 1.5 s wait each), was accepted and answered with **zero bytes**.

**Conclusion.** The AD20 has no battery, so advertising proves it is powered by
the OBD port. A genuine ELM327 answers `ATI` and `ATRV` whenever powered,
independent of ignition, so adapter sleep is ruled out. This AD20 does **not**
speak ELM327 over its BLE UART. The likely explanation is XTOOL's proprietary
app protocol: the manual's product-code binding and the CCCD access error
are consistent with that, though the framing is unknown. The AD20 is therefore
**not** added to WARP's adapter catalog. With the user's approval, a single
`ATI\r` was then written to `6e400004` (unacknowledged and acknowledged). Both
writes were accepted with no reply on either notify channel, and the adapter
stayed connected.

**Third session, Mercedes GLE550, engine running (2026-12-19).** After the
in-car "pair within 60 seconds" flow, Windows reports the bond as
`ProtectionLevel=None`, and MaxPduSize is now **251** (previously 23). The new
`uart` verb subscribed to both `6e400003` and `6e400004`; both CCCD writes
succeeded. A 4-second passive listen produced nothing. The probe then wrote
`\r`, `ATI`, `ATZ`, `ATRV`, `STI` and `0100` (each with `\r`) to `6e400002` and
`6e400004`, unacknowledged and acknowledged: 24 writes with a 2-second wait
each. Every write was accepted and **zero bytes** came back. With
`--encrypt`, which sets each characteristic to `EncryptionRequired`, both
subscriptions returned `Unreachable`. The current bond therefore holds no
encryption keys. The verdict is unchanged: this AD20 is not an ELM327 over its
BLE UART, and it is still not catalogued. Next steps: re-pair with encryption
while parked within the 60-second window and rerun `uart --encrypt`, or
capture the XTOOL app's traffic (Android HCI snoop log) to learn its framing.

#### `uart` — unknown BLE UART triage

```powershell
ObdAdapterProbe uart <BLE-address> [--encrypt] [--listen <seconds>] [--commands CR,ATI,0100]
```

The verb subscribes to every notify/indicate characteristic of the non-SIG
services and listens passively. It then writes each command to every writable
characteristic, in each write mode the characteristic supports. Every received
byte is logged with a timestamp, and each attempt is classified as Identity,
Ok, `?`, NO DATA, bus error, data or binary. The only commands accepted are
safe AT/ST identity and settings commands and Mode 01/09 requests. Mode 04,
writes and monitor or programming commands are rejected.

### Dual-mode "OBDII" ELM327 clone (2026-12-13)

The tested adapter advertises as `OBDII` at `00:10:CC:4F:36:03`, a common default
MAC for clones. It is dual-mode: BLE (FFF0) and classic Bluetooth SPP (COM18).
With the existing bond, its BLE side was unreachable (`Unreachable`, LE bond
`Encryption`). Opening COM18 through `SerialPort` failed with "Incorrect
function", but WinRT RFCOMM (SPP `00001101`) answered:

- `ATZ`/`ATI` returned `ELM327 v2.1`, and `AT@1` returned `OBDII to RS232 Interpreter`.
- `ATRV` read 14.9 V.
- `0100` replied after `SEARCHING...` in 518 ms, from 7E8, 7E9, 7EB, 7ED, 7EE and 7EF.
- `ATDPN` reported `A6` (ISO 15765-4 CAN, 11-bit, 500 kbaud).

The `Elm327` adapter kind now accepts the classic SPP endpoint as well as BLE.
Discovery includes classic devices, and after a failed attempt it rotates to
the other paired endpoint. The production path was verified live (about
2.2 Hz, every metric valid):

```powershell
ObdAdapterProbe elm327 00:10:CC:4F:36:03 --live --classic
ObdAdapterProbe elm327 --discover --live
```

To use BLE instead of SPP, remove "OBDII" in Windows Bluetooth settings and
re-pair it while the adapter is powered.

### Vgate "IOS-Vlink" on the Ford F53 RV (2026-12-19)

`IOS-Vlink` (`41:42:86:9B:78:3D`) is BLE-only and paired without a PIN. It reports
`ELM327 v2.3` and `OBDII to RS232 Interpreter`; `STI`/`STDI` return `?`. It exposes three
vendor services:

- `18F0`, with `2AF1` for writes and `2AF0` for notify/indicate. This is the endpoint
  the `Elm327` adapter kind now selects; FFF0 still takes priority when present.
- `E7810A71`, with one combined characteristic, `BEF8D6C9`.
- `FF12` (`FF14`/`FF15`), which is not used. Do not run `uart` against this adapter,
  because it would write to FF15.

Measurements on the F53, engine idling:

- Protocol was A6 (CAN 11/500); only `7E8` (the PCM) answered.
- Each request took about 120-165 ms; `0100` with `SEARCHING...` took 164 ms.
- Multi-PID requests work: `010C0D0F1011` returned five PIDs in 180 ms.
- The production library sustained 6.1-7.0 speed samples per second (about 9.7
  requests per second, ~96 ms latency).
- The VIN (`0902`) came back as a multi-frame response.

Mode 22 replied the same through `7DF` and `ATSH7E0`:

- `221E1C` is transmission fluid temperature: 0x02E7/16 = 46 °C.
- `221E12` is gear: `01`.
- `220334` is cylinder head temperature: 0x163D/64 = 89 °C.
- `225A12` and `220415` returned `7F 22 31`, so they are not supported.

`info --query` and `elm327 --seconds` take these measurements:

```powershell
ObdAdapterProbe info 41:42:86:9B:78:3D --query 0120,0140,0160,010C0D0F1011,0902,221E1C,221E12,220334
ObdAdapterProbe elm327 --discover --live --seconds 15
```

Discovery now rotates through every paired matching entry (least recently failed
last). As a result, an absent dual-mode `OBDII` no longer blocks a powered `IOS-Vlink`.

### BlueDriver live investigation (2026-11-27)

The paired `BlueDriver-E1D8` was reachable over BLE on this machine. Its
communication endpoints match the documented **Silicon Labs BGX Xpress Streaming
Service**, not OBDLink CX's UART:

| Purpose | UUID |
| --- | --- |
| BGX streaming service | `331a36f5-2459-45ea-9d95-6142f0c4b307` |
| Peripheral Rx: application writes | `a9da6040-0823-4995-94ec-9ce41ca28833` |
| Peripheral Tx: application receives | `a73e9a10-628f-4494-a099-12efaf72258f` |
| Bus mode: read only in this harness | `75a9f022-af03-4e41-b4bc-9de90a47d50b` |

WARP's generic classifier selected Peripheral Rx for both writes and notifications.
For BGX, Rx notifications are **flow-control messages**, not received serial data.
The harness therefore enforces the documented Rx/Tx pair and uses a BGX-specific
probe: read mode and require `01` (Streaming), subscribe to Peripheral Tx only,
and use acknowledged writes to Peripheral Rx (legacy flow control).
It neither subscribes to Rx flow control nor writes Mode. The other vendor
service, `169b52a0-b7fd-40da-998c-dd9238327e55`, was left untouched.

The live probe read mode `01`, established the BGX connection, and sent `ATI\r`.
Peripheral Tx returned **`19 0D 3E`** (control byte `0x19`, CR, `>`), which the
ELM identity parser rejected. This proves BLE reachability and a response on the
documented serial bridge, **not** ELM compatibility or usable OBD vehicle data.
The result was reproduced on a second run (2026-11-27 16:14 PST, exit code 1):

```text
> ObdAdapterProbe probe <BlueDriver BLE address> 331a36f5-2459-45ea-9d95-6142f0c4b307 a9da6040-0823-4995-94ec-9ce41ca28833 a73e9a10-628f-4494-a099-12efaf72258f
Opening BLE address directly; bypassing device discovery.
Inspecting BlueDriver-E1D8 (LowEnergy); no adapter commands sent.
TransportVerdict describes byte transport, NOT OBD protocol compatibility.
Explicit ELM identity probe: 331a36f5-... / a9da6040-... / a73e9a10-...
BGX bus mode HEX: 01
BGX connected; legacy flow control (Rx notifications disabled). TX ASCII: ATI\r
RX HEX: 190D3E
FormatException: Non-ASCII response; ELM compatibility is not established.
```

The observed flashing blue LED is consistent with BlueDriver's documented
communication indicator; it is not a telemetry-success indicator.

#### Decoded protocol (community reverse engineering, verified live)

The community analysis
[sjalkote/bluedriver-reverse-engineering](https://github.com/sjalkote/bluedriver-reverse-engineering)
(iOS HCI capture; no license, so the harness is an independent re-implementation
and copies no code) explains `0x19`: every payload byte is XORed with `0x26`
except CR (`0x0D`) and `>` (`0x3E`). `19 0D 3E` decodes to `?\r>`, the firmware
rejecting `ATI` as unknown. The protocol:

- Subscribe to CMD (Peripheral Rx), DATA (Peripheral Tx) and STATUS (Mode); the
  device sends `00 FF 07` on CMD and `01 01 00` acknowledgements per command.
- Write `00 FF 7F` to DATA to open a 255-byte receive credit window, then ACK
  every DATA fragment with `01 <len> 00`.
- Send XOR-encoded ASCII commands terminated by CR to CMD; responses end with `>`.
- Proprietary init (BGX13P overlay, not the ELM core): `LMI` (first answers `?`),
  `LMD`, `LML0`, `LMI`, `LMD`, `LMDP` (OBD protocol number), `LMI`, `LMX1`,
  `LMX0` (fast timing). Then raw mode 01 PIDs work with headers off, data bytes
  only. Standard AT commands after the init reportedly break the firmware state;
  `ATRV`/`ATDP` return `NO DATA`.

`ObdAdapterProbe bluedriver <name-or-BLE-address>` sends only `LMI`;
`--live` adds the init sequence, walks the available Mode 01 support pages,
samples the ten WARP PIDs twice, and queries advertised intake pressure,
intake temperature, MAF, barometric pressure, oil temperature and fuel rate once.
The advertised count excludes continuation bits and may undercount what the
vehicle exposes, because BlueDriver does not identify the responding ECU.
The sampled count includes only distinct PIDs that returned decodable values.
First live result on the GLE, parked
(2026-11-27 16:21 PST, exit 0, then still only `010D`/`010C`/`0105`/`0142`):

| Item | Raw | Decoded |
| --- | --- | --- |
| `LMI` | `OSAPI v2.60 OK` | firmware identity |
| `LMDP` | `6` | ISO 15765-4 CAN 11-bit 500 kbps |
| `010D` | `00` | 0 km/h |
| `010C` | `00 00` | 0 rpm |
| `0105` | `5D` | 53 °C coolant |
| `0142` | `39 CC` / `39 C5` | 14.796 / 14.789 V |

**Conclusion (investigation):** BlueDriver *can* deliver standard OBD mode 01
telemetry, but not through WARP's ELM path: `ObdLinkSession` initializes with
`ATI`/`ATE0`/`ATL0`/`ATS1`/`ATH1`/`ATCAF1`/`ATTP0`, speed-only needs
`ATCRA`/`ATAT1`/`ATST0A`, and CAN diagnostics need `ATMA`/`STM`. None of these
are valid after BlueDriver's LM init. The protocol is unofficial and may change
with firmware.

A run over all WARP PIDs also showed that the header-less support bitmaps
(`0100` → `98 18 00 01`) describe only one ECU: `0111` and `012F` answered
although not advertised.

#### WARP integration

WARP's `feature/bluedriver-obd-adapter` branch adds `ObdAdapterKind.BlueDriver`
(shown as **BlueDriver** in both options editors), a `BlueDriverBluetoothTransport`
(XOR + credit ACKs over BGX) and a mode-01-only session path: LM init, no AT/ST
commands, every PID probed once instead of trusting bitmaps, plain `010D` in
speed-only mode, and Mercedes/CAN capture refused with an `INFO` entry. Live on
the GLE while driving (2026-11-27 16:31 PST), through `ObdLinkConnection`:
speed 44 km/h, 1390 rpm, throttle and 98 °C coolant valid; speed-only polling
≈16.3 Hz (55–80 ms per request) over 45 s. Windows may deny GATT access for a
few seconds right after a previous session released the adapter; the normal
retry recovers. See WARP's `Devices/ObdLink/README.md` for details.

Sources:
[Silicon Labs BGX BLE services and legacy flow control](https://docs.silabs.com/gecko-os/1/bgx/1.1/ble-services),
[BlueDriver's supported mobile platforms](https://support.bluedriver.com/en/articles/15108459-is-my-phone-or-tablet-compatible),
[BlueDriver LED meanings](https://support.bluedriver.com/en/articles/15108475-understanding-led-colors).
The third-party [Skanyx compatibility assessment](https://skanyx.com/scanner-compatibility/bluedriver)
also reports no documented/supported third-party app integration; BlueDriver
publishes no vendor protocol specification.

#### Ford F53 RV / BlueDriver-799A

The Windows CLI discovered `BlueDriver-799A` as unpaired on 2026-12-16.
A later attempt opened the BGX service, but reading the bus mode failed with
ATT error `0x0F` (insufficient encryption): unlike the earlier, already bonded
`BlueDriver-E1D8`, this firmware rejects unencrypted reads, so it apparently needs
an encrypted (bonded) link before any OBD traffic.

Bonding it with Windows is **unverified**. About 70 `--pair` attempts over
10 minutes all returned `Failed` without a pairing prompt (they were not
synchronized with a dongle re-plug). BlueDriver's documented method for LE
units is pairing from inside the BlueDriver app during the ~60-second window
after plug-in, not through ordinary Bluetooth settings. Whether a Windows bond
can be obtained at all, or only an app/phone bond, is open. Experimental
attempt: park with ignition ON, turn off Bluetooth on phones that previously
used the dongle, unplug and reinsert it, and immediately run:

```powershell
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- list --nearby
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- bluedriver 90:1F:09:B0:79:9A --pair --live
```

`--pair` requests confirm-only Windows pairing with an encrypted link and prints
the pairing status.

On 2026-12-16 the 799A paired within the ~60-second window after re-plugging.
Afterwards `--live` read 41 advertised Mode 01 PIDs from the F53 (CAN 11-bit
500k, OBD protocol 6); fuel rate (015E) and oil temperature (015C) are not
supported, MAF (0110) is. Two further read-only probe modes exist for this
vehicle:

```powershell
# Ford Mode 22 candidates and VIN; only 01xx, 09xx and 22xxxx requests are accepted.
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- bluedriver 90:1F:09:B0:79:9A --query 0902,221E1C,225A12,221E12,220334
# Production ObdLinkConnection (as Sensored uses it) with timestamped traffic,
# connection transitions and faults, to diagnose reconnect cycles.
dotnet run --project src\FusionGauges\ObdAdapterProbe -p:UsePackageDependency=false -- bluedriver 90:1F:09:B0:79:9A --session 90
```

Ford DID candidates come from OBDb's Ford E-Series captures (same gas PCM family,
6R140 inside the PCM; `221E1C` transmission fluid temperature = signed16/16 °C,
`221E12` gear, `220334` cylinder head temperature = signed16/64 °C), an F53
6R140 report of `225A12` gear and an F53 7.3L report of `220415` oil pressure.
They are unverified on this F53 until a `--query` run answers them.

On 2026-12-29 BlueDriver-E1D8 answered multi-PID requests on the F53 (idling,
protocol 6). Single-frame replies omit the first PID echo (`010C0D` → `0B 5C 0D 00`);
multi-frame replies keep the PIDs in the first line and print consecutive frames raw
(`010D0C05` → `0D 00 0C 0B 56` / `21 05 80 00 00 00 00 00`) but take ≈370 ms instead
of ≈80 ms. Sensored therefore batches only single-frame groups such as `010D0C`.
Over 25 s, speed stayed at 11.6 Hz (single-PID: 12.3 Hz) while RPM rose from 0.5 Hz
to 5.8 Hz, with no failed replies. Reproduce with:

```powershell
dotnet build src\FusionGauges\ObdAdapterProbe --tl:on -p:UsePackageDependency=false
# Run the built exe directly: dotnet run forwards unknown switches to the probe.
ObdAdapterProbe bluedriver BlueDriver-E1D8 --live --query '010C0D,010D0C05,010D0C4C0549'
ObdAdapterProbe bluedriver BlueDriver-E1D8 --session 30 --multipid
```

Enable it in Sensored under **Options > Bluetooth > Experimental: batch BlueDriver
requests (multi-PID)**.

Also on 2026-12-29 (idling, parked) the F53 answered these read-only Ford Mode 22
identifiers through BlueDriver, which drops PCI, `62` and the identifier's high byte:

| Request | Reply | Meaning |
|---|---|---|
| `0902` | `02 01 31 46 36` / `21 …` / `22 …` | VIN `1F65F5DY5J0A19620` |
| `221E1C` | `1C 04 9E` | Transmission fluid 73.9 °C (signed16/16) |
| `220334` | `34 16 5F` | Cylinder head 89.5 °C (signed16/64) |
| `221E12` | `12 01` | Engaged gear 1, also in P and R at standstill |
| `221E13` | `13 00 00` in R, `13 0B 56` in P | Probably turbine speed (725 rpm in P) |
| `225A12`, `220415`, `221E1F`, `221E21`, `221E24`, `22F4A4`, `01A4` | `NO DATA` | Unsupported |

No selector position (P/R/N/D) identifier was found. Lamp failures are body-module
DTCs that BlueDriver's header-less, AT-free protocol cannot address. Sensored now reads
the BlueDriver VIN for automatic profile selection and shows transmission fluid
temperature, cylinder head temperature and gear under **Other OBD Data** for Ford VINs.

In Sensored, choose **Options > Bluetooth > OBD2 adapter type > BlueDriver**
and select the discovered dongle explicitly under **OBD2 device**. Automatic
selection is paired-only. The BlueDriver session reads the VIN itself (Mode 09
PID 02), so the last profile used with that VIN is selected automatically; use
**Options > Fuel > Car profiles and shared fuel folder** only when the VIN is
unavailable. Do not reuse another vehicle's fuel profile.

[ScanGauge's Ford tables](https://www.scangauge.com/support/x-gauge-commands/ford-lincoln-mercury/)
document manufacturer-specific candidates such as transmission-fluid temperature,
cylinder-head temperature, gear ratio, torque-converter slip and transmission
output-shaft speed. Some require addressed Ford Mode 22 requests, and support
varies by chassis year, powertrain and module. [BlueDriver's Ford enhanced code
coverage](https://us.bluedriver.com/products/bluedriver-pro-scan-tool) does not
establish that those live values are available through this unofficial,
headerless Mode 01 integration. For a Ford-specific inventory, use
[FORScan for Windows](https://forscan.org/download.html) with a supported
adapter such as the USB vLinker FS, in read-only monitoring mode. No exact PID
count or advantage over another dongle has been verified for this F53.

## Using the cockpit

New recordings always include `Filename.RawV2.csv`, `Filename.FuseV2.csv` and a
mandatory full-rate compact-JSON replay journal. **Tools / Options / Recording**
sets the RawV2 rate from 1 to 20 snapshots/s, default 10; changes apply to the next
recording. Fusion stays full-rate and includes distinct unblended OBD/GPS speed
columns. Original per-metric timestamps, source generations and stale/unavailable
states remain visible; unsupported vehicle PIDs are not invented.
Legacy envelope CSV/JSON imports remain supported, but new sessions do not write
the old envelope CSV. Completed ZIP mirrors include the pair, markers and terminal
`v2.manifest.json`. An incomplete pair never claims successful journal coverage.
The existing **Marker / Ctrl+M** command also writes V2 markers; its configured
label can contain a note. Enter labels only while parked or through a passenger.

The shell contains a MenuStrip, large icon-and-text ToolStrip, Fluent tab content, and
StatusStrip. Toolbar order is **Start/Stop sensors**, **Start/Stop recording**, **Marker**,
**Instruments**, **Diagnostics**, **Log**, **Retry ZIPs**, **Fusion setup**, **Options**,
**Speed source**, **Full screen/Windowed**, **Special**, **Clipboard**, and **Exit**. Separators group
those commands. **Instruments**, **Diagnostics** and **Log** replace the built-in tab
header to reclaim its height; the selected button stays checked. The recording page
button is named Log; it is the same `_recordingTabButton`.
The shared `FluentTabControl.BindNavigationButton(button, tabContent)` API binds
caller-owned buttons on any external ToolStrip. `ShowTabHeaders = false` hides only
the internal header; selection, tab-change events, options and programmatic switching remain available.
`UnbindNavigationButton` releases an individual binding; disposal also detaches handlers.
Instruments places the speedometer above acceleration on the left,
the artificial horizon above the compass on the right, and scrollable telemetry
groups in between. Diagnostics keeps raw device-frame readings visibly separate
from calibrated vehicle-frame outputs. Recording shows local output and ZIP backlog.
The upper instrument row is 20% taller than the lower row (6:5).

1. Open **Tools / Options** while parked and select sources and storage.
2. Opening the application starts GPS-only preview and a bounded background search
   for the already-paired adapter selected in **Options → Sources / GPS → Paired OBD2 adapter**
   (OBDLink CX by default, or AD20-13303). **Start sensors** additionally starts drive
   IMU acquisition, fusion and optional automatic recording.
3. Open **Fusion setup** to inspect live per-quantity support, exact gate reasons and
   next actions. This never starts or restarts sensors. The instrument banner remains
   visible even when raw acquisition is healthy but horizon/vehicle acceleration are
   unavailable. With acquisition and recording stopped, the **Measured physical mount**
   tab accepts independently measured vehicle-forward/down unit axes in device
   coordinates, identity, revision and provenance/uncertainty notes. It does not guess
   axes or turn gravity into vehicle down. Save the profile for the next live session;
   moving the device requires re-measurement and a new revision or identity.
   **Tools / Landscape motion calibration** remains a separate diagnostic aid.
4. Choose **Start recording** unless automatic recording is already enabled, add
   numbered **Marker** entries as needed, and choose **Stop recording**. Sensors
   continue until **Stop sensors** or **Exit**.

Automatic naming is enabled by default. Disabling it asks for a session-name
prefix before recording; it does not change the existing recorder's collision-safe
timestamp/session naming. Optional automatic recording starts when sensors are
explicitly started, not on application launch.

Keyboard alternatives: Ctrl+Shift+S starts sensors only when they are stopped,
Ctrl+Shift+X stops them only when they are running, Ctrl+R toggles recording only
when that button is enabled, Ctrl+M adds a marker, and Ctrl+K opens Fusion setup.
**Start recording** is disabled while automatic recording is enabled and a recording
is not already running. Unavailable toolbar actions are also unavailable through
these shortcuts.

The default has no measured mount: horizon and vehicle acceleration are deliberately
unavailable. A down-only capture cannot establish the full installation and is not an
alternative acceptance path. Even with a profile, gravity requires a supported quiet
stop, fresh original zero-speed observations and valid gyro coverage. Green acquisition
status does not establish these conditions. **Diagnostics** and the setup window show
support independently for attitude, acceleration, speed, course, body heading, position
and road geometry. Mount provenance travels in the engine configuration used by recording.
Support remains conditional, not a claim of validated road accuracy; body attitude is
not road grade/bank. See `docs\testing\Vehicle-Fusion-Road-Capture.md` for a pilot capture.

**Special / Merc sensors** replaces only the right instrument column with a compact
2-by-2 group: engine speed, coolant, fuel/battery state of charge, and
**Throttle (act/comm'd)**. Actual and commanded throttle have independent percentage
rails; the pedal-position CAN candidate is not substituted for either.
The gauges occupy one third of the column height, with **CAN Diagnostics** using
the remaining two thirds. Readouts and rails scale together as a centered group.
Speedometer tiles use 4 km/h spacing: five tiles per 20 km/h on both rings.
The speedometer also shows forward-acceleration/braking perspective LEDs **behind**
its scale, speed LEDs and readouts, using the acceleration instrument's geometry
and green/red response. FusionGauges enables automatic mode with four distinct
speed measurements. The estimate is a least-squares speed slope using measurement
timestamps (not repaint timing), converted to g; quantized/delayed speed can still
produce noise. Invalid speed, source changes, backward time or gaps over three
seconds restart the window; repeated UI presentations do not add measurements.
The reusable `D2DSpeedometer` exposes `AccelerationMode` (`Off`, `Auto`, `Manual`),
`AccelerationSampleCount` (minimum 3, default 4, maximum 10000) and
`ForwardAccelerationG` (positive acceleration, negative braking, NaN unavailable).
Set the latter to feed Manual mode; Auto ignores that manual input. Off is the
library default and hides even the unlit panels.
The horizon and compass are hidden, not disposed, and return when Mercedes mode is
turned off. The default three-column layout is otherwise unchanged. RPM is stale
after 3 seconds, as is throttle; coolant, fuel and battery after 5 seconds.
Missing telemetry stays unavailable independently on each rail.
CAN lines come from `SensorHub.CanDiagnosticReceived`.

Enabling **Merc sensors** queues at most **three investigative CAN attempts** within
a 30-second capture budget, then restores ordinary OBD polling. Investigative
capture does not restart on reconnect or repeated enable calls; toggle the option
off/on explicitly to run another batch. Turning it off cancels an active batch.
**Double-click CAN Diagnostics** to open a selectable command/signal results
snapshot: attempts, received frames, adapter responses, raw signal values, decoded
candidate values/units and timestamps. This list survives the terminal's 400-line
trim and does not initiate polling. Adapter `OK` is not vehicle data; absent frames
are not evidence of unsupported signals, and Mercedes CAN decodes remain unverified.

**Clipboard** offers **Copy Diagnostics**, **Copy Log**, **Copy CAN Diagnostics**
and **Copy all**. These copy the full current text, including hidden panels, not
only the selection. Copy all separates the three panels with headings. Clipboard
content may contain location and recording paths; review it before sharing.
See [Mercedes capture conclusions and adapter research](Mercedes-CAN-Analysis.md)
for the supplied capture findings and read-only acquisition options.

**Special / Reset display** clears the instrument snapshot and marker counter. It
does not stop acquisition or recording.

**Exit** keeps the shell enabled and shows a selectable 12-point Cascadia shutdown
log (Consolas if Cascadia is not installed). Warning and error lines are colored.
The same lines are written to `ILogger<MainForm>` when the host registered one.
Commands other than the final Exit acknowledgement are disabled. A clean shutdown
leaves the selectable log visible for about four seconds, then closes. Warnings or
errors stay on screen until Exit is chosen again. The log is not replaced by a task dialog.

### Landscape motion-axis calibration

With sensors running and recording stopped, choose **Tools / Landscape motion
calibration** while parked. Hold the whole tablet in landscape and capture these
three motions separately: **pitch** (top edge toward you first, then away),
**roll** (right edge down first, then left edge down), and **yaw** (turn right
first, then left, keeping the tablet upright). Each step has a three-second
countdown followed by six seconds of back-and-forth motion. Return to the same
starting posture between steps. Move the tablet itself, not just its stand.

The wizard consumes an independent full-rate raw IMU subscription, not UI frames.
It measures a signed direction in raw gyroscope XYZ for each motion, checks
single-axis purity, motion in both directions, sample continuity, and independent
near-perpendicular axes. Insufficient motion, unavailable gyro data, mixed axes,
and dropped samples reject the capture; repeat a step or start over. Cancel
releases only this wizard's subscription and leaves acquisition running.

**Keep diagnostic mapping** adds the measured directions and live mapped angular
rates to Diagnostics for the current sensor session. Signs mean the instructed
first stroke, not an assumed Windows pitch/roll/yaw convention. The wizard is an
axis-identification aid: it does **not** silently replace fused attitude, modify
raw recordings, establish absolute yaw, or solve the separate vehicle-forward
mounting ambiguity of gravity-only calibration. A new sensor session clears the
mapping. It does not replace the measured physical installation in **Fusion setup**.

F11 or **Full screen** toggles .NET 11 `KioskModeManager`; Escape returns to the
windowed view. Toolbar and status remain visible, while the menu hides.
Display/system stay awake while the form owns the kiosk manager. Closing releases
the request and saves restored window bounds rather than full-screen bounds.

### Options

| Page | Settings |
|---|---|
| Appearance | Small/Medium/Large icons: 24/36/48 logical pixels; fonts: 9/10/12 pt. Defaults: 36 px and 10 pt. Acceleration precision: 0–5 decimals (default 2). Each speedometer ring has a saved color, caption and logical caption padding. Icons scale with monitor DPI. |
| Sources / GPS | Windows IMU/Location, IMU-only, GPS-only, health-only, or IMU plus serial NMEA; reporting interval, COM port/automatic discovery, GNSS profile, and receiver-command authorization. |
| Recording | Local base folder, mandatory V2 pair and compact journal, optional verbose JSON, raw snapshot rate, filename prefix, automatic naming/recording, and marker label. |
| ZIP / OneDrive | Optional locally synchronized destination folder and compression level. Disabled by default. |

GPS changes apply immediately, including during recording, without restarting IMU,
the drive engine or recording. IMU-mode changes apply at the next drive Start.
Calibration stays available during recording and while stopped; Options and GPS selection remain available.
Receiver-command authorization is session-only and
is never serialized; non-passive receiver profiles still require explicit consent.
COM-port discovery does not open a receiver. An open serial transport is not proof
of a valid GPS fix: the cockpit separately checks accepted-fix freshness.
GPS preview continues after **Stop sensors**, without running drive inference or
classification. Missing serial GPS retries 15 seconds after each failed attempt
during the first recovery minute, then every 30 seconds. New COM selection cancels
probing/waiting, awaits safe release, then opens only the latest selected receiver.
Unverified release/restoration blocks further opens and is visible as a GPS fault.
Automatic recovery remains read-only; new receiver-writing changes require a fresh
stationary fix, or the explicit parked-vehicle confirmation at Start.

### Speed source: OBD2 or GPS

The **Speed source** toolbar command has **OBD2** and **GPS** entries. GPS is
the default. Its existing Windows/Serial, GPS Type, COM Port and Target Res.
menus live below **GPS**; **Use GPS** returns to the original GPS/fusion display.
GPS receiver changes and speed-source selection take effect immediately and are saved.
The canonical recording stream captures source handoffs, generations and OBD policy
changes, rather than silently restarting a recording.

At startup, discovery and connection run on a worker, using the existing WARP
`ObdLinkConnection` from `WarpToolkit.Windows.Bluetooth`, also used by Sensored.
Discovery/reconnect has a ten-minute search window, with at most 20 seconds per
discovery/connect attempt. Established connections survive the search deadline.
The adapter choice is remembered after quitting. Changes apply after restarting the app,
without interrupting the current connection or recording. An AD20 would be driven with standard
ELM commands, not the OBDLink-specific `STDI` identity command, but the tested AD20-13303 does
not answer ELM commands at all (see *XTOOL Advancer AD20 investigation*). Its firmware must expose a supported
diagnostic BLE UART and accept ELM commands; unsupported endpoints or identities are
reported as connection errors rather than silently selecting another device.
Only the selected already-paired adapter is used; there is no
automatic pairing, persistent adapter configuration or vehicle-changing command.
If unavailable, check Windows pairing, power/range, ignition/ECU availability and
other apps holding the adapter, then restart the app. Closing cancels and awaits
discovery/acquisition before releasing its transport.

With **OBD2** selected, vehicle-reported Mode 01 PID 0D speed is the sole speed
input. The speedometer shows km/h and mph simultaneously, without damping,
GPS comparisons or inertial/GPS blending. Its trip comes from full-rate OBD
measurements, not presentation ticks. Missing/error/disconnected data or a reading
older than 300 ms displays unavailable; it never becomes a zero or a GPS fallback.
Zero is accepted only when actually returned by the ECU.

The same authoritative magnitude constrains the fusion engine's horizontal
velocity and position propagation. GPS can still contribute position/course and
IMU can contribute attitude/direction; neither changes OBD speed. Saved historical
steps retain their own speed constraints for delayed GPS correction. Speed has
**100% confidence while fresh**, independently of the existing attitude/position
confidence. This is the requested source-selection policy, not a claim of
certified accuracy: standard PID 0D has 1 km/h resolution and host reception
timestamps, not a verified ECU measurement clock or guaranteed dashboard value.

The dedicated speed-only session targets **20 Hz**, filters one advertised ECU,
requests one response and never interleaves slower telemetry PIDs. The status bar
reports measured valid-reply Hz and command round-trip milliseconds, and warns
below **10 Hz** after an initial observation window. Hardware/radio/ECU delays
cannot be guaranteed away; a 250 ms command timeout ends a desynchronized session.
GPS behavior and its presentation cadence remain unchanged when GPS is selected.

### CarMode and GPS shortcuts

Both samples enable the shared `SymbolToolStrip.CarMode`. Parent navigation occurs
only on completed activation, never on mouse-down or submenu hover. This
prevents releasing a parent click from accidentally selecting a command in the new row.
Clicking a parent replaces
the toolbar row, rather than opening a popup: Back, separator, enlarged semibold/bold
title, and the original submenu commands appear horizontally. The background becomes
20% lighter in dark mode or darker in classic mode. A trailing separator and SVG
**Go to Root** button cancel navigation. Escape/Alt+Left go back; Ctrl+Home returns to root
when the toolbar has focus. Commands retain their original instances, handlers,
checked/enabled state, and dropdown layout when restored. Four effective levels
(including the root row; hidden branches excluded) are supported; enabling a deeper
tree throws with the offending item's path. Leaf commands do not automatically
navigate; these GPS setting commands deliberately return to root after saving.
FusionGauges uses the same submenu return delays as Sensored: 5 seconds after a
leaf command and 15 seconds while browsing. Submenu arrows are drawn beside the
icon. The reserved right padding remains so the symbol is not covered.

**GPS-Configuration** offers Windows / Serial, actual named GNSS profiles under
**GPS Type**, COM1–COM9 with the saved port first and not duplicated, and
**Target Res.** with the saved target first, then 1000/500/200/100 ms and Dynamic.
The saved port is included even when outside COM1–COM9. SVG icons scale with the
toolbar. Configuration applies through the shared GPS owner without silently
restarting acquisition or recording. Choosing an active serial profile
requires explicit, non-persisted receiver-command consent.
Both samples use WARP's `GpsReceiverCommandConsent` prompt. Selecting a target from
Passive chooses **Current** (rate only): the library preserves CFG-GNSS and changes
only the volatile fix interval. The Sources / GPS options interval also applies to serial receivers.

For Windows, Dynamic requests 100 ms; the provider decides the actual rate.
For serial, Passive never changes receiver settings. An authorized, supported
receiver receives the exact selected volatile interval, or Dynamic negotiates
100/200/250/500/1000 ms in order with ACK/readback verification. An exact rejected
target reports failure and restores the original configuration, rather than
silently substituting a slower target. Neither mode guarantees the rate of valid fixes.
See [COM8 frequency measurements](GPS-Frequency-Tests.md) for observed rates and
verification through both samples' full-rate processing owners.

## Processing and histories

Acquisition and service-owned raw recording do not depend on rendering. The hub
uses independent unthrottled All subscriptions: raw observation capacity 4096 and
sequential fusion capacity 8192. A UI timer presents latest immutable snapshots at
nominal 30 Hz using elapsed-time gating; this is not a real-time scheduling guarantee.
No per-sample UI dispatch is performed.

`SensorObservationCore` retains 120-second arrival-indexed IMU, GPS, and fusion
histories. Inclusive range reads allocate only returned values. Regressing arrival
indices are clamped without rewriting source timestamps. Rates use a two-second
arrival window; fewer than two samples yield 0 Hz. IMU/fusion become stale after
one second and accepted GPS after three seconds. Subscription drops and ingress
gaps are reported separately.

**Stop sensors** pauses sensor presentation immediately and shows **Stopping**
while recording finalization and source cleanup finish. The app then displays a
frozen final snapshot with zero arrival rates, historical-reading labels, and
fixed history counts; it does not keep counting retained samples down to zero.
Starting a new session clears that snapshot and resumes live presentation.
The UI timer is off while idle. Pending ZIP work is polled at 1 Hz using the
frozen sensor snapshot, so recording/mirror progress and failures remain visible
without aging sensor history. Options and retry commands also refresh the display
once without restarting live sensor polling while stopped.

This stop-display policy belongs to FusionGauges, not the shared sensor library.
`SensorObservationCore.Capture(now)` still advances rolling retention for other
callers. The change does not skip data finalization or shorten hardware teardown.

`SensorFusionSession.Processed` observes every input on its sequential owner.
Handlers must not block or write files. `ReplaceEngineAsync` resets/replaces or
disables the engine between inputs and increments `Epoch`; golden file-backed
reference sessions intentionally reject replacement. `AdvanceFusionEpoch` clears
old fusion presentation/history without discarding raw histories. There is no
engine-selection UI in this iteration.

Gauges use validity flags and `VehicleGaugeReadings`, not raw acceleration as a
fallback. Vehicle axes are forward/right/down, attitude is degrees, fusion
acceleration is m/s2, and the projection converts it once to g. Primary speed uses
valid fusion navigation; GPS receiver speed remains independent. Unknown, invalid, and stale values reset presentation
instead of becoming plausible-looking zero readings.

### Shared gauges and telemetry

Both FusionGauges and Sensored use the gauge design and channel policy in
`WarpToolkit.WinForms.Sensors.DirectX`, including Sensored's three-source compass.
Magnetic heading, fusion yaw (or explicitly labeled device yaw), and GPS
course/track have independent validity and legends.

The speedometer retains its nominal 0–160 km/h / 0–100 mph scale, central speed,
GPS comparison, trip and altitude history. Scale numerals have received a further
2 pt increase (4 pt above the trip font); the trip drum is inside the instrument panel.
`InstrumentNumeralPositioning` selects `OuterPositioning`, `InnerPositioning`, or
`Invisible`. Both apps default to bordering the innermost LED circle on its inside,
with a saved numeral margin of 5 logical pixels, scaled with DPI.
Preferred sizing reserves room for the captions and receiver comparison at the current font/DPI.
Two radial LED rings replace the needle and ticks: outer for the main reading,
inner for the secondary readout. GPS receiver comparison uses the saved blue profile;
comparison in the other unit uses the saved red profile. Default captions follow the
units/source; custom captions and all existing saved appearance profiles are preserved.
Outer tiles are 20% shorter radially (1.6:1 rather than 2:1). Secondary tiles retain
their previous radial length and common tangential height.
The packed rings have 1-logical-pixel radial gaps and a 3-logical-pixel outer
corner inset, scaled with DPI. Tile height fits the tightest inner-ring spacing
without overlap, leaving a larger inner boundary for the numerals.
Below a 240-logical-pixel instrument radius, the outer tiles taper progressively
toward the center (up to 12% narrower at the inner edge at radii of 180 or less).
Larger instruments keep rectangular outer tiles; the threshold is DPI-independent.
Every ring uses the same 33 five-unit angular positions and common numerals.
The inner ring plots the secondary numeric reading against the selected scale.
Equal readings in the same unit illuminate equal angles. Removing the third ring and
shortening the outer tiles gives the numerals a larger radius inside the remaining inner ring.
Each five-unit tile
has five lit levels plus off; completed tiles remain lit. Handoffs overlap:
4 → `[4,1]`, 5 → `[5,1]`, 9 → `[5,4,1]`, 10 → `[5,5,1]`.
LEDs floor fractional input, but readouts retain their precision.
Double-click changes the numeric scale/readout/trip units; the two rings stay tied to
the main and secondary readouts.
Each caption character is individually positioned and rotated along its ring.
Ring captions allow at most 15 characters, and default to
5 logical pixels of caption-to-first-tile padding. Colors are white/green/red/blue.

The center groups are **SPEED**, **GPS**, **ACCELERATION (Sensor)** and
**INCLINOMETER (Sensor)**. Numeric labels use the form's base point size, preferring
CaskaydiaCove Nerd Font, Cascadia Code, then a system monospace fallback.
Speed/trip layout ranges are 0–300 and 0–9999; real values are not clamped.
GPS coordinates use seven decimals, speeds one, and other readings two, in
the current culture. GPS heading is receiver course, accuracy is horizontal
accuracy in meters, and Source identifies the provider.

Calculated GPS speed uses a four-fix path-distance/time window. Full-rate
accepted GPS fixes drive trip and altitude independently of UI cadence.
Trip resets only for a new acquisition session; gaps/source changes break
continuity without bridging distance or clearing accumulated trip.
Raw acceleration is device-frame **g including gravity**, not fused acceleration;
raw pitch/roll/yaw are degrees. **Yaw Accuracy: Unavailable** is intentional:
the sensor payload supplies no yaw-accuracy field. Stale/missing readings
remain unavailable rather than borrowing values from another channel.
The acceleration instrument's perspective LED panels are a generic library feature:
`D2DAccelerationGauge.ShowLongitudinalLedPanels` defaults to true and can be disabled
independently of its readings, ball, shock visualization and damping.

## Recording compatibility and companions

All three existing raw formats are enabled by default: verbose JSONL, compact
JSON, and semicolon CSV. Raw schema version 3, timestamp encoding, CSV fields,
part rotation, classification sidecars, and `manifest.json` are unchanged. Existing
uncompressed readers and recordings remain compatible with Sensored and
WarpSensorsDemo. Fusion and markers are **not** inserted into raw rows.

`SensorRecordingCompanions` adds these session-local artifacts:

| Artifact | Meaning |
|---|---|
| `fusion-epoch-NNNN.csv` | Existing `FusionTraceWriter` format, one file per engine epoch. |
| `fusion-epoch-NNNN.jsonl` | `warp-fusion-observation`, version 1: recording ID, engine/epoch, raw input sequence, ISO source/arrival timestamps, units, and the immutable estimate including validity. One row per non-null estimate. |
| `markers.jsonl` | `warp-sensor-marker`, version 1: recording ID, ISO timestamp, label, input-sequence anchor, and epoch. |
| `companions.manifest.json` | Complete flag, raw sequence coverage, first/last companion input, input count, epoch/engine identities (including disabled epochs), rejected-entry count, finalized filenames, and failure evidence. |

Use an All-kinds raw recording, publish every fusion input in order, stop raw
recording, drain fusion through its last accepted sequence, then call
`StopAsync(inputsVerified: true)`. Full coverage requires matching boundaries,
unique ordered inputs, matching raw row count, and no raw/companion loss or fault.
Unknown coverage is incomplete, never assumed complete. Marker queue overflow
throws; fusion rejection faults companions. The app backfills the recording start
boundary from a bounded recent-input cache and verifies it at stop.

Files remain `.writing` until recording finalization, including closed earlier
epochs. Unverified outputs become `.incomplete` and stopping reports failure.
Treat companions as complete only when their successfully published manifest
explicitly says `Complete: true`; interrupted or failed finalization can retain
working artifacts for diagnosis.

## Finalized-part ZIP mirroring

`SensorRecordingZipMirror` queues closed files with `QueueArchiveAsync`, exposes
`Status`, and supports `RetryAsync` and durable restart via
`zip-mirror.journal.json` in the local session folder.

The app queues each finalized raw part with its sidecar and queues companions and
manifests at recording stop, including `recording.manifest.json` and the causal
replay inputs, controls and manifest. A single process-wide compression gate and 64 KiB I/O
buffers keep compression independent of acquisition. Incomplete ZIPs are staged
locally, closed, copied through a temporary destination, then renamed to a final
ZIP. Existing unrelated archives are never overwritten; idempotent publication
checks identity, SHA256 metadata, and decompressed payload bytes.

Mirror errors do not stop local recording. The Recording page/status strip retain
failure and backlog information. Three automatic attempts are followed by manual
**Retry ZIPs**, which also scans local recording journals from previous runs.
Exit cancels current mirror work and preserves its journal instead of waiting
indefinitely for a cloud connection.

**Published means copied to the configured sync folder, not uploaded to OneDrive.**
Authentication and remote synchronization remain the sync client's responsibility.
Keep the local recording folder separate from the synchronized destination.

`SensorRecordingReader.ReadArchivePartAsync(archivePath, entryName)` reads a safe,
explicit raw entry through the unchanged format parser, without extracting files.
ZIP is only an outer container; ordinary `ReadPartAsync`/`ReadFolderAsync` still work.
ZIP mirroring does not automatically delete local originals.

GPS-only sessions (or an IMU that has not started reporting) must also finalize
cleanly. Pending receiver/pattern support is a bounded derived cache, not a
lossless recording queue; old derived support is trimmed with explicit unavailable
history/continuity diagnostics rather than stopping the fusion consumer.
The raw journals and causal replay history still retain every accepted input.
Journal-backed CSV context evictions are counted in `CsvContextTruncations` in
the companion/V2 manifests and annotated in the next CSV row. These are not
dropped recording inputs; standalone golden traces still fail on provenance
overflow rather than silently relaxing their contract.
An existing incomplete recording cannot be certified complete by retrying its
ZIPs: retry republishes preserved artifacts, it does not reconstruct missing
processed inputs. Original local recordings are left untouched.

## Deliberate work-order deviations and deferred work

The confirmed implementation uses .NET 11, separate full-rate raw/fusion
subscriptions, all three existing raw formats, and fusion CSV/JSONL plus marker
companions. ZIP compression begins **after part finalization**, not as a concurrent
live compressing stream. These choices preserve raw format compatibility and
isolate recording, fusion, and cloud-folder failures.

Feature migrations into Sensored and applicable WarpSensorsDemo surfaces are
deferred until these shared APIs land on main. The follow-up branch must start
from freshly fetched main; no prerequisite cherry-picks are part of this iteration.
Compilation regressions in those samples are checked independently of that migration.

## Deterministic verification

```powershell
dotnet test src\FusionGauges\FusionGauges.Tests\FusionGauges.Tests.csproj -m:1
dotnet test src\Tests.UnitTests\cs\WarpToolkit.Sensors.Tests\WarpToolkit.Sensors.Tests.csproj -f net11.0 -m:1
dotnet test src\Tests.UnitTests\cs\WarpToolkit.Sensors.Fusion.Tests\WarpToolkit.Sensors.Fusion.Tests.csproj -f net11.0 -m:1
```

Tests use injected sources/streams, local file I/O, and real Designer-created
controls; they do not require physical sensors or a OneDrive account. Coverage
includes retention/rates/loss, engine epochs/end-of-input commands, all raw formats,
recording boundaries/shutdown, incomplete companions/writer failures, ZIP byte
compatibility/retries/multipart output, settings consent, fonts/icons, and full-screen
restoration. App tests are also registered in `src\Warp.slnx` for CI.
## Road recordings

The drive keeps a temporary disk-backed causal input/control journal from fusion
consumer start, independently of recording. A finalized recording also exports
`replay-inputs.compact.json`, `replay-controls.jsonl` and
`replay-inputs.manifest.json` through its exact accepted cutoff. These include
pre-recording warm-up and the speed selection/value, tablet capture/lock state,
engine identity and epoch consumed at each owner boundary. They are included in
the finalized companion ZIP. The temporary journal is removed on drive cleanup;
overflow/export faults prevent a complete recording claim.

Speed updates are applied on the fusion owner immediately before processing,
not concurrently between a recorded control snapshot and the corresponding
engine call. This does not filter or blend the selected source. These companions
support deterministic offline replay; merely opening the compact input file
without its control sidecar does not restore its speed/mount policy.

Use the [WARP road-capture protocol](https://github.com/KlausLoeffelmannOrg/WARP/blob/main/docs/testing/Vehicle-Fusion-Road-Capture.md)
for route selection, safe maneuver pairs, searchable markers/notes and evidence
limits. Configure while parked; only a passenger may operate recording controls
or add markers while the vehicle is moving.
