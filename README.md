# KeepAwake（Windows 定时防休眠小工具）

一个轻量级、单文件零依赖的 Windows 桌面防休眠工具，用于在指定星期与时间段内阻止系统自动休眠和屏幕关闭。

## 功能特性

- **按星期与时间段生效**：支持周一至周日自由勾选，支持自定义起止时间（`HH:mm`），兼容跨午夜时段。
- **可控的设置持久化**：默认不写入系统配置；勾选“记住设置（写入注册表）”并点击确定后，配置保存至当前用户注册表（`HKCU\Software\SimpleKeepAwake08301730`），下次启动自动恢复；若取消勾选或写入失败则仅在当前运行内存中生效。
- **作者署名**：界面左下角显示“作者：qtx”，点击即用默认浏览器打开项目主页。
- **程序图标**：标题栏、任务栏、托盘与 exe 文件图标统一使用 `KeepAwake.ico`（内含 16/32/48 三种尺寸）。
- **可选的开机启动**：默认不随系统启动；勾选“开机启动”即登记到当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，取消勾选即移除，与“记住设置”互不影响。
- **状态来源一目了然**：界面实时显示当前状态与配置来源（如“默认时间”、“已保存设置”或“临时生效”）。
- **低开销与托盘驻留**：每 15 秒检测一次状态；支持单实例防多开、最小化隐藏至系统托盘，退出时自动恢复系统默认电源策略。
- **广泛兼容**：基于 Windows 自带 .NET Framework 编译，兼容 Windows 7 / Windows 10 / Windows 11。

## 下载

编译好的程序见 [Releases](https://github.com/qtx1992/KeepAwake/releases)。

## 版本迭代

各阶段的完整源码保存在 [`versions/`](versions/README.md)：初版固定时段 → 可视化设置 → 注册表记忆 → 跨午夜时段 → 布局调整 → 开机启动。根目录 `KeepAwake.cs` 始终是最新版本（v7）。

## 快速编译（无需安装 Visual Studio / .NET SDK）

Windows 系统内置 C# 编译器 `csc.exe`，在源码目录打开 PowerShell 执行以下命令即可生成单个 `.exe`：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /target:winexe /out:KeepAwake.exe /win32icon:KeepAwake.ico /resource:KeepAwake.ico,KeepAwake.ico /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll /optimize+ KeepAwake.cs