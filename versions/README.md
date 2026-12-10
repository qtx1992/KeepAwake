# 版本迭代存档

按时间顺序保留每个阶段的完整源码，均可独立编译。根目录 `KeepAwake.cs` 始终是最新版本（当前为 v6）。

| 文件 | 说明 | 界面尺寸 |
|---|---|---|
| `v1-fixed-time.cs` | 初版：固定 08:30–17:30 判断，无设置项，仅单实例与托盘 | 340×155 |
| `v2-ui.cs` | 加入可视化界面与状态展示 | 340×155 |
| `v2.1-ui-pickers.cs` | 加入起止时间选择器（`HH:mm`） | 360×200 |
| `v3-registry.cs` | 加入星期勾选与「记住设置（写入注册表）」，引入 `--self-test` / `--ui-test` | 360×224 |
| `v4-cross-midnight.cs` | 支持跨午夜时段，默认周一至周日全选，状态行显示配置来源 | 400×206 |
| `v5-layout.cs` | 重排控件间距，界面加宽 | 430×232 |
| `v6-startup.cs` | 新增「开机启动」开关（写入当前用户 Run 键）与程序图标（16/32/48） | 430×232 |
| `v7-author-link.cs` | 左下角加入“作者：qtx”链接，点击打开项目主页，即当前版本 | 430×232 |

## 编译任意版本

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /target:winexe /out:KeepAwake.exe /win32icon:versions\KeepAwake.ico /resource:versions\KeepAwake.ico,KeepAwake.ico /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll /optimize+ versions\v7-author-link.cs
```
