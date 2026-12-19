# NANDO Programmer (.NET 8 + WPF)

NANDO 编程器上位机程序的 C# 重构版。原工程基于 Qt/C++（qmake + Boost.Asio + QtSerialPort），
本工程把**全部功能逻辑与界面**重新实现为 .NET 8 + WPF，不依赖 Qt、Boost 或任何第三方 NuGet 包。

- 版本：3.5.0（与原工程一致，包含 SPI NAND 扩展）
- 目标框架：`net8.0-windows`（WPF）
- 许可：GPLv3（与原工程一致）

## 功能

| 功能 | 说明 |
| --- | --- |
| 连接编程器 | 打开串口（默认 COM1，4 Mbaud，8N1），读取固件版本 |
| 选择芯片 / Detect | 从芯片库下拉选择，或自动探测（依次尝试 parallel、SPI、SPI NAND 库） |
| Read ID | 读取 5 字节芯片 ID |
| Erase | 按块范围擦除（带确认对话框） |
| Read | 读取芯片内容到临时文件并可在十六进制视图查看；读取完成后弹出「另存为」保存 `.bin`，取消后可稍后用 `Device → Save read data as`（`Ctrl+S`）再保存 |
| Write | 把 Write file 指定的 `.bin` 或 Intel HEX 写入芯片，不足一页补 `0xFF` |
| Verify | 逐块比对 Write file 指定的 `.bin` 或 Intel HEX 与芯片内容，报告首个不一致位置 |
| Read bad blocks | 扫描坏块表 |
| 芯片库编辑 | Parallel（40 参数）/ SPI（19 参数）/ SPI NAND（26 参数）表格编辑，OK 保存回 CSV |
| 固件升级 | 读取当前活动镜像，升级另一镜像（文件必须 256 KB） |
| SPI NAND | 支持 W25N01GV（HAL=2），含读 ID、页读缓存、页编程、块擦除、坏块扫描 |
| 设置 | 串口、跳过坏块、包含 spare 区、硬件 ECC、完成后提示 |

## 构建

需要 .NET 8 SDK（本项目在 `dotnet 8.0.101` 上验证，编译 0 警告 0 错误）。

```powershell
dotnet build -c Release
```

工程目录内的 `NuGet.config` 显式清空了包源（`<clear />`），因此**完全离线**构建：
本工程没有任何 `PackageReference`，串口通过 Win32 P/Invoke（kernel32 / SetupAPI）实现。
若你需要换回在线源，删除或修改该文件即可。

运行：

```powershell
dotnet run
# 或
.\bin\Release\net8.0-windows\NANDO.exe
```

## 使用流程

1. `Programmer → Connect`（`Ctrl+K`）连接编程器，日志会显示固件版本。
2. 在 `Select chip` 中选择芯片，或点击 `Detect` 自动识别；识别成功后 Read/Write/Erase/Verify 等菜单才会启用。
3. 用 `First block` / `Last block` 指定操作范围，`Block size` 只读显示当前芯片的块大小。
   `Write file` 只用于指定要写入或校验的文件（`.bin` / `.hex`）；`Read` 完成后才可另存为，中途失败不会产生部分文件。
4. `Settings → Programmer` 里可设置串口、跳过坏块、包含 spare 区（页大小按 page+spare 计算）、硬件 ECC、完成后提示。

快捷键：`Ctrl+K` 连接、`Ctrl+I` Read ID、`Ctrl+E` Erase、`Ctrl+R` Read、`Ctrl+W` Write、`Ctrl+V` Verify、`Ctrl+B` 坏块扫描。

## 目录结构

```
NandoPro.csproj        工程文件（零 NuGet 依赖）
NuGet.config           清空包源，保证离线还原
app.manifest           DPI 感知（PerMonitorV2）+ Windows 10 支持声明
App.xaml / App.xaml.cs 应用入口、全局样式、未处理异常兜底

Core/
  Native.cs            kernel32 / SetupAPI P/Invoke 声明（DCB、COMMTIMEOUTS 等）
  NandoSerial.cs       串口封装：打开、读、写、收数据包、清空缓冲、枚举端口
  Protocol.cs          协议常量与命令打包（小端、与固件 cmd.h 逐字节一致）
  Errors.cs            错误码与 NandoException
  Reader.cs            读/擦除/读 ID/坏块扫描的响应解析循环
  Writer.cs            写芯片的分包与 ACK 校验循环
  Programmer.cs        上层操作 API（串口常开、操作串行化）
  FirmwareImage.cs     两个固件镜像的地址/偏移/大小
  AppSettings.cs       设置持久化（%APPDATA%\NANDO\settings.json）

Model/
  ChipInfo.cs          ChipInfo / ParallelChipInfo / SpiChipInfo / SpiNandChipInfo / STM 时序换算 / HAL 配置结构
  ChipDb.cs            芯片库 CSV 读写、查找、按 ID 匹配

UI/
  MainWindow.xaml(.cs) 主窗口与全部交互
  DataViewer.cs        自绘十六进制视图（16 字节/行，只读可见块）
  NumberBox.cs         数字输入框（上下按钮 + 范围限制）

Dialogs/
  ChipDbDialog         芯片库表格编辑
  ProgrammerSettingsDialog, FirmwareUpdateDialog, AboutDialog

Assets/
  nando_parallel_chip_db.csv, nando_spi_chip_db.csv, nando_spi_nand_chip_db.csv   芯片库（运行时复制到输出目录）
  app_icon.ico                                        应用与窗口图标
```

## 与原 Qt 版的差异

这些差异都是**有意的**，行为与协议保持兼容：

1. **串口常开**：原版每个操作都新建 Reader/Writer 并开关串口；本版连接后保持串口打开，
   用信号量把操作串行化，每个操作结束调用 `Drain()` 清掉尾部残留状态字节，避免相互干扰。
2. **数据流式处理**：读操作通过回调把数据块直接落盘、写操作按页从文件流式读取，
   因此大容量芯片不再整块占用内存（原版把整个区域读进内存）。
3. **修正原版 bug**：`ParallelChipInfo::getHalConf()` 里 `setFeaturesCmd` 误取 `CHIP_PARAM_STATUS_CMD`，
   本版取 `CHIP_PARAM_SET_FEATURE_CMD`。
4. **配置存储**：从 QSettings 改为 `%APPDATA%\NANDO\settings.json`。
5. **芯片库查找顺序**：`Assets` 子目录 → 程序目录 → `%APPDATA%\NANDO` → 当前目录，
   找不到时给出与原版一致含义的错误提示。
6. **UI**：Qt Designer 的 `.ui` 改为 XAML，控件布局与行为对齐；十六进制视图、日志、进度条均为自绘/自实现。

## 协议摘要

命令字节：Read ID `0x00`、Erase `0x01`、Read `0x02`、Write start/data/end `0x03/0x04/0x05`、
Configure `0x06`、Read bad blocks `0x07`、Version `0x08`、Active image `0x09`、Firmware `0x0a/0x0b/0x0c`。

响应头 2 字节（code + info）：`0x00` 数据包、`0x01` 状态包；状态码 `0` OK、`1` 错误、
`2` 坏块、`3` 写 ACK、`4` 跳过坏块、`5` 进度。错误码在线上是正的幅值（`100..113`），
客户端换算为 `-code` 后查表得到文案。

## 测试情况

- `dotnet build`：0 警告 0 错误。
- 协议打包与芯片库解析用独立测试工程验证过：命令字节与 Qt 版逐字节一致、
  `GetHalConf()` 22 字节与 STM 时序换算结果一致、CSV 读入再写回与原文件逐行相同。
- 界面窗口在无硬件条件下全部可加载（主窗口 + 4 个对话框）。
- 串口通信、擦写、固件升级等路径经过静态审查与协议级测试；实机验证需使用硬件完成。
