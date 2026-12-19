# NANDO (NANDopen) Programmer

A .NET 8 + WPF host rewrite based on the original **NANDO** open-source programmer project, with added SPI NAND (W25N01GV) support.

## Original author and repository

- Original authors: NANDO authors (bbogush)
- Original project: <https://github.com/bbogush/nand_programmer>
- Original project Wiki: <https://github.com/bbogush/nand_programmer/wiki>
- Original license: GPLv3 (some STM32/CMSIS/USB components have separate license terms; see `source/device/libs/spl/CMSIS/License.doc` and the corresponding directories)

This repository provides a .NET 8 + WPF host compatible with the original NANDO project, with added SPI NAND (W25N01GV) support.

## Repository layout

```
source/
  host/       Host application (C# / .NET 8 + WPF, no NuGet dependencies)
  device/     Device firmware source (STM32, arm-none-eabi-gcc)
firmware/     Compiled device firmware (BIN / HEX)
.github/      GitHub Actions release workflow
```

## Hardware notes

- No main-board changes are required: the STM32 SPI1 3.3V pins are `PA4=CS`, `PA5=SCK`, `PA6=MISO`, `PA7=MOSI`.
- **The SOIC-8 adapter must be verified/modified**: the original `adapter_soic8_solder` is wired for AT45DB161D; W25N01GV has a different pinout and cannot use that adapter directly. Rewire it or make a W25N01GV adapter; the main board itself does not need changes.
- KiCad schematics and PCB files are not included in this repository; the complete design files are in the original author's repository: <https://github.com/bbogush/nand_programmer>.

### W25N01GV support

- Device: `source/device/programmer/spi_nand.c` / `spi_nand.h` (HAL=2).
- Host: `SPI NAND chip database` menu and `nando_spi_nand_chip_db.csv`.
- The current chip database contains `W25N01GV` (2048+64 page, 128 KiB block, 128 MiB total, ID `EF AA 21`).

## Usage

1. Install **.NET 8 Desktop Runtime (x64)** if it is not already installed.
2. Download `NANDO-3.5.0-win-x64.zip` from GitHub Releases, extract it, and run `NANDO.exe`.
3. Use `Programmer → Connect` (`Ctrl+K`) to select and connect the programmer serial port.
4. Select a chip in `Select chip` or click `Detect` for automatic detection.
5. Use `Read ID`, `Erase`, `Read`, `Write`, `Verify`, `Read bad blocks`, etc.
   - `Write file` is only for the `.bin` / `.hex` file to write or verify.
   - After `Read` completes, you can save the read data as a `.bin` file.
6. Use `Settings → SPI NAND chip database` to edit the SPI NAND chip table.

### Device firmware update

`Settings → Firmware update` requires a **256 KiB** full image (`firmware/nando_fw.bin`). It updates the inactive image.

## Firmware files

- `firmware/nando_fw.hex` / `firmware/nando_fw.bin`: firmware built from source with SPI NAND support.

## Building from source

### Host (C#)

Requires the .NET 8 SDK:

```powershell
dotnet build source/host/NandoPro.csproj -c Release
```

Output is in `source/host/bin/Release/net8.0-windows/`. To create the host release zip (output goes to `artifacts/`, which is not committed):

```powershell
powershell -ExecutionPolicy Bypass -File ./scripts/build-release.ps1
```

### Device (STM32)

Requires `arm-none-eabi-gcc` and `make`:

```powershell
cd source/device
make -f Makefile.windows all
```

Artifacts are `source/device/obj/nando_fw.hex` and `nando_fw.bin`. Linux uses `Makefile.linux`.

## CI

`.github/workflows/release.yml` builds the host on `v*` tags or manual dispatch and publishes the single `NANDO-3.5.0-win-x64.zip` to GitHub Releases. Device firmware is built locally and committed under `firmware/`.

## License

The main source, PCB, and schematics are GPLv3; some ST components have separate license restrictions. See the root `LICENSE.txt` and `source/device/libs/spl/`.
