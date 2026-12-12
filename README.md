# CloudflareSpeedTest Windows GUI

基于 XIU2 / CloudflareSpeedTest 的 Windows 中文图形客户端。解压后打开窗口，即可设置参数、查看测速进度、排序结果、复制 IP 和导出 CSV。

本项目提供 Windows 10 / 11 x64 便携版，使用原版 CloudflareSpeedTest v2.3.5 作为测速内核。

[下载 Windows 图形版](https://github.com/bianshuicheng/CloudflareSpeedTest-Windows-GUI/releases/latest)

## 为什么制作这个版本

希望让不熟悉命令行的 Windows 用户也能方便地使用 CloudflareSpeedTest。通过中文窗口选择地址列表、勾选高级参数、查看当前阶段和测速结果，可以减少查找命令、手动拼接参数以及打开结果文件的步骤。

图形版重点完善 Windows 上的操作体验，包括可停止的测速任务、清晰的状态提示，以及适合 Excel 打开的中文 CSV。

## 开始使用

1. 从 Releases 下载 `CFST-GUI-Windows-x64.zip`。
2. 右键选择“全部解压”，打开解压后的文件夹。
3. 双击 `CFST-GUI.exe`，点击“开始测速”。

默认使用内置 IPv4 列表，先测延迟，再对候选 IP 测下载。可以切换 IPv6、选择自己的 IP 列表，或选择“仅测延迟”。自定义列表每行填写一个 IP 或 CIDR 网段。IPv6 测速需要当前网络支持 IPv6。

程序使用 Windows 自带的 .NET Framework 4.x。运行便携包无需安装开发工具。

## 高级设置

每项参数前面都有勾选框。勾选后可以填写数值，取消勾选后输入框变灰，测速程序会使用该项的原版默认值。之前输入的数值会保留，便于再次勾选时继续使用。

当前五项参数均有原版默认值，初次打开时全部勾选。“恢复默认”同时恢复默认值和勾选状态。仅测延迟时，下载数量选项会停用。

| 参数 | 原版默认值 |
| --- | --- |
| 平均延迟上限 | 9999 ms |
| 丢包率上限 | 100% |
| 并发数 | 200 |
| 测速端口 | 443 |
| 下载测速 IP 数 | 10 |

默认值来自随包内核的 v2.3.5 参数定义。[上游源码](https://github.com/XIU2/CloudflareSpeedTest/blob/v2.3.5/main.go)

![高级设置](docs/advanced-settings.png)

## 结果和设置

- 点击表头按延迟、丢包率或下载速度排序。
- 选中结果后点击“复制 IP”，或双击该行。
- “导出 CSV”保存当前排序的结果，使用带 BOM 的 UTF-8 编码。
- 每次完成的测速结果保存在 `results` 文件夹，设置保存在 `cfst-gui.settings.xml`。
- “仅测延迟”时，下载速度显示“未测试”。
- 完整测速时，原版默认对前 10 个候选 IP 测下载，同时也保留其余通过延迟筛选的结果。因此下载速度为 0.00，可能表示该 IP 未参与下载测试，也可能表示本次未能测得速度。

## 从源码构建

在 Windows x64 的 PowerShell 中执行以下命令，编译图形界面。

```powershell
.\src\build.ps1
```

构建脚本调用 Windows .NET Framework 自带的 C# 编译器。将编译出的 `CFST-GUI.exe` 与原版 Windows x64 压缩包中的 `cfst.exe`、`ip.txt`、`ipv6.txt` 放在同一目录即可运行。

构建完整便携包时，先下载原版 v2.3.5 的 `cfst_windows_amd64.zip`，然后执行以下命令。将参数改成实际下载路径。

```powershell
.\package.ps1 -EngineArchive 'C:\Downloads\cfst_windows_amd64.zip'
```

脚本会核对内核的 SHA-256，再生成 `CFST-GUI-Windows-x64.zip`。源码中的 `upstream` 目录包含与内核对应的上游源码归档及许可证。[原版 v2.3.5 下载](https://github.com/XIU2/CloudflareSpeedTest/releases/tag/v2.3.5)

## 致谢与许可

感谢 **XIU2** 开发并开源 **CloudflareSpeedTest**，提供 IP 列表、延迟测试、下载测速、筛选及结果输出能力。本项目的测速能力来自原作者的工作，Windows 图形界面由本仓库提供和维护。[原作者项目](https://github.com/XIU2/CloudflareSpeedTest)

图形界面采用 GPL-3.0 许可，CloudflareSpeedTest 内核遵循其原有 GPL-3.0 许可。随包保留原作者归属、许可证以及对应源码。程序按许可证中的条款提供，包含无担保条款。[本项目许可证](LICENSE)
