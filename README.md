# NANDO (NANDopen) Programmer

基于原 **NANDO** 开源编程器项目的 C# 上位机重构版，并增加了 SPI NAND（W25N01GV）支持。

## 原作者与开源地址

- 原作者：NANDO authors（bbogush）
- 原项目：<https://github.com/bbogush/nand_programmer>
- 原项目 Wiki：<https://github.com/bbogush/nand_programmer/wiki>
- 原项目许可证：GPLv3（部分 STM32/CMSIS/USB 组件有单独许可，见 `source/device/libs/spl/CMSIS/License.doc` 及对应目录）

本仓库提供与原 NANDO 工程兼容的 .NET 8 + WPF 上位机，并增加 SPI NAND（W25N01GV）支持。

## 目录结构

```
source/
  host/       上位机（C# / .NET 8 + WPF，零 NuGet 依赖）
  device/     下位机 STM32 固件源码（arm-none-eabi-gcc）
firmware/     编译好的下位机 BIN / HEX
.github/      GitHub Actions 发布流程
```

## 硬件说明

- 主板无需修改：STM32 的 SPI1 3.3V 引脚为 `PA4=CS`、`PA5=SCK`、`PA6=MISO`、`PA7=MOSI`。
- **SOIC-8 适配板需要确认/改造**：原 `adapter_soic8_solder` 按 AT45DB161D 引脚连接；W25N01GV 的引脚分配不同，直接使用该适配板无法正确连接。使用 W25N01GV 时需要按 W25N01GV 引脚重新布线或另做适配板；主板本身无需改动。
- 本仓库不包含 KiCad 原理图和 PCB 文件；完整设计文件位于原作者工程：<https://github.com/bbogush/nand_programmer>。

### W25N01GV 新增支持

- 下位机新增 `source/device/programmer/spi_nand.c` / `spi_nand.h`（HAL=2）。
- 上位机新增 `SPI NAND chip database` 菜单及 `nando_spi_nand_chip_db.csv` 芯片库。
- 当前芯片库包含 `W25N01GV`（2048+64 页、128 KiB 块、128 MiB 总容量、ID `EF AA 21`）。

## 使用方法

1. 安装 **.NET 8 Desktop Runtime (x64)**（如果目标机器没有安装）。
2. 从 GitHub Releases 下载 `NANDO-3.5.0-win-x64.zip`，解压后运行 `NANDO.exe`。
3. `Programmer → Connect`（`Ctrl+K`）选择并连接编程器串口。
4. 在 `Select chip` 中选择芯片，或点击 `Detect` 自动探测。
5. 使用 `Read ID`、`Erase`、`Read`、`Write`、`Verify`、`Read bad blocks` 等菜单操作。
   - `Write file` 仅用于指定要写入或校验的 `.bin` / `.hex` 文件；
   - `Read` 读取完成后可另存为 `.bin` 文件。
6. 使用 `Settings → SPI NAND chip database` 可编辑 SPI NAND 芯片表。

### 下位机固件升级

`Settings → Firmware update` 需要 **256 KiB** 的完整镜像文件（`firmware/nando_fw.bin`）。该功能会升级当前未运行的另一镜像。

## 固件文件

- `firmware/nando_fw.hex` / `firmware/nando_fw.bin`：由源码编译生成的带 SPI NAND 支持的固件。

## 从源码构建

### 上位机（C#）

需要 .NET 8 SDK：

```powershell
dotnet build source/host/NandoPro.csproj -c Release
```

输出在 `source/host/bin/Release/net8.0-windows/`。生成上位机发布 zip 可运行（输出到 `artifacts/`，不提交到仓库）：

```powershell
powershell -ExecutionPolicy Bypass -File ./scripts/build-release.ps1
```

### 下位机（STM32）

需要 `arm-none-eabi-gcc` 和 `make`：

```powershell
cd source/device
make -f Makefile.windows all
```

产物在 `source/device/obj/nando_fw.hex` 与 `nando_fw.bin`。Linux 使用 `Makefile.linux`。

## 持续集成

`.github/workflows/release.yml` 在推送 `v*` 标签或手动触发时构建上位机，并将唯一的 `NANDO-3.5.0-win-x64.zip` 发布到 GitHub Releases；下位机固件由本地构建并提交到 `firmware/`。

## 许可证

主要源码、PCB 与原理图采用 GPLv3，部分 ST 组件有单独许可限制。详见根目录 `LICENSE.txt` 及 `source/device/libs/spl/`。
