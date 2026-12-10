using Microsoft.Win32;                   // 用于读写 Windows 注册表（Registry / RegistryKey）
using System;                              // 基础类型与系统功能（TimeSpan、DateTime、Action 等）
using System.Drawing;                      // 图形与界面元素（Size、Font、Color、SystemIcons）
using System.Runtime.InteropServices;        // 用于声明并调用 Windows 底层 API（DllImport）
using System.Threading;                    // 用于单实例防多开互斥量（Mutex）
using System.Windows.Forms;                // Windows 桌面窗体控件（Form、Label、Button、CheckBox、Timer、NotifyIcon）

// 程序主入口与核心逻辑类
internal static class Program
{
    // Windows API 标志位：ES_CONTINUOUS（0x80000000），表示状态持续有效直到再次修改
    internal const uint Continuous = 0x80000000;

    // 组合标志位：持续生效 + 阻止系统休眠(1) + 阻止屏幕关闭(2)
    internal const uint KeepActive = Continuous | 1 | 2;

    // 默认生效时间段：每天 08:30 到 17:30（读取失败或未持久化时的兜底默认值）
    internal static readonly TimeSpan DefaultStart = new TimeSpan(8, 30, 0);
    internal static readonly TimeSpan DefaultEnd = new TimeSpan(17, 30, 0);

    // 注册表存储路径：存放在当前用户（HKCU）下，无需管理员权限，也不在程序目录生成额外文件
    private const string RegistryPath = @"Software\SimpleKeepAwake08301730";

    // 声明调用 Windows 系统 DLL "kernel32.dll" 中的 SetThreadExecutionState 函数
    [DllImport("kernel32.dll")]
    internal static extern uint SetThreadExecutionState(uint flags);

    // 判断当前时间 time 是否落在 [start, end) 生效时段内
    internal static bool IsActive(TimeSpan time, TimeSpan start, TimeSpan end)
    {
        if (start == end)
            return false;

        // 同一天内的时间段（例如 08:30 到 17:30）
        if (start < end)
            return time >= start && time < end;

        // 跨午夜的时间段（例如 22:00 到次日 06:00）
        return time >= start || time < end;
    }

    // 启动时从注册表读取上次保存的时间段与“记住设置”开关状态；失败则安全回退到默认值
    internal static void LoadSchedule(out TimeSpan start, out TimeSpan end, out bool rememberEnabled)
    {
        start = DefaultStart;
        end = DefaultEnd;
        rememberEnabled = true;

        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
            {
                if (key == null)
                    return;

                // 读取“记住设置”开关状态（默认为 true）
                object rawRemember = key.GetValue("RememberEnabled");
                if (rawRemember != null)
                {
                    int flag;
                    if (int.TryParse(rawRemember.ToString(), out flag))
                        rememberEnabled = flag != 0;
                }

                // 仅当开启“记住设置”时才读取已保存的时间段，否则保持默认值
                if (!rememberEnabled)
                    return;

                string rawStart = key.GetValue("StartTime") as string;
                string rawEnd = key.GetValue("EndTime") as string;

                TimeSpan parsedStart;
                TimeSpan parsedEnd;
                if (!string.IsNullOrEmpty(rawStart) && !string.IsNullOrEmpty(rawEnd) &&
                    TryParseHm(rawStart.Trim(), out parsedStart) &&
                    TryParseHm(rawEnd.Trim(), out parsedEnd))
                {
                    start = parsedStart;
                    end = parsedEnd;
                }
            }
        }
        catch
        {
            // 注册表被拦截、权限不足或数据损坏时，静默回退到内存默认值，保证程序正常启动
            start = DefaultStart;
            end = DefaultEnd;
        }
    }

    // 尝试将时间段与“记住设置”状态写入注册表；失败返回 false（由调用方降级为仅当前内存生效）
    internal static bool TrySaveSchedule(TimeSpan start, TimeSpan end, bool rememberEnabled)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null)
                    return false;

                key.SetValue("RememberEnabled", rememberEnabled ? 1 : 0, RegistryValueKind.DWord);

                if (rememberEnabled)
                {
                    key.SetValue("StartTime", string.Format("{0:hh\\:mm}", start), RegistryValueKind.String);
                    key.SetValue("EndTime", string.Format("{0:hh\\:mm}", end), RegistryValueKind.String);
                }
                else
                {
                    // 关闭“记住设置”时，清理已保存的时间键值，下次启动回到默认值
                    key.DeleteValue("StartTime", false);
                    key.DeleteValue("EndTime", false);
                }
                return true;
            }
        }
        catch
        {
            // 被安全软件拦截或写入异常时返回 false，不影响当前运行时的内存状态
            return false;
        }
    }

    // 解析 "HH:mm" 格式的时间字符串为 TimeSpan
    private static bool TryParseHm(string text, out TimeSpan result)
    {
        result = TimeSpan.Zero;
        string[] parts = text.Split(':');
        if (parts.Length != 2)
            return false;

        int hour;
        int minute;
        if (!int.TryParse(parts[0], out hour) || !int.TryParse(parts[1], out minute))
            return false;

        if (hour < 0 || hour > 23 || minute < 0 || minute > 59)
            return false;

        result = new TimeSpan(hour, minute, 0);
        return true;
    }

    // [STAThread] 表示单线程单元模型，WinForms 控件与托盘组件必须使用它
    [STAThread]
    private static int Main(string[] args)
    {
        // 分支 1：命令行自检（--self-test）
        if (args.Length == 1 && args[0] == "--self-test")
        {
            if (IsActive(new TimeSpan(8, 29, 59), DefaultStart, DefaultEnd) ||
                !IsActive(new TimeSpan(8, 30, 0), DefaultStart, DefaultEnd) ||
                !IsActive(new TimeSpan(12, 0, 0), DefaultStart, DefaultEnd) ||
                !IsActive(new TimeSpan(17, 29, 59), DefaultStart, DefaultEnd) ||
                IsActive(new TimeSpan(17, 30, 0), DefaultStart, DefaultEnd) ||
                IsActive(TimeSpan.Zero, DefaultStart, DefaultEnd))
                return 1;
            try
            {
                return SetThreadExecutionState(KeepActive) == 0 ? 2 : 0;
            }
            finally
            {
                // 无论测试是否成功，都恢复默认电源状态
                SetThreadExecutionState(Continuous);
            }
        }

        // 分支 2：命令行界面自检（--ui-test）
        if (args.Length == 1 && args[0] == "--ui-test")
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool shown = false;
            using (AwakeForm form = new AwakeForm())
            {
                form.Shown += delegate
                {
                    // 当前窗体共有 7 个子控件：schedule、startPicker、endPicker、applyBtn、rememberCheck、status、exit
                    shown = form.Controls.Count == 7;
                    form.BeginInvoke(new Action(form.Close));
                };
                Application.Run(form);
            }
            return shown ? 0 : 3;
        }

        // 正常启动：使用具名 Mutex 保证同一时间只运行一个实例
        bool created;
        using (Mutex instance = new Mutex(true, @"Local\SimpleKeepAwake08301730", out created))
        {
            if (!created)
            {
                // “防休眠已在运行，请查看任务栏或托盘图标。” / “防休眠”
                MessageBox.Show("\u9632\u4f11\u7720\u5df2\u5728\u8fd0\u884c\uff0c\u8bf7\u67e5\u770b\u4efb\u52a1\u680f\u6216\u6258\u76d8\u56fe\u6807\u3002",
                    "\u9632\u4f11\u7720");
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new AwakeForm());
            }
            finally
            {
                // 退出前恢复系统电源状态并释放互斥锁
                SetThreadExecutionState(Continuous);
                instance.ReleaseMutex();
            }
        }
        return 0;
    }
}

// 主窗体类
internal sealed class AwakeForm : Form
{
    private readonly Label schedule = new Label();                          // 显示当前生效时间段
    private readonly DateTimePicker startPicker = new DateTimePicker();     // 开始时间选择器（HH:mm）
    private readonly DateTimePicker endPicker = new DateTimePicker();       // 结束时间选择器（HH:mm）
    private readonly Button applyBtn = new Button();                        // “确定”按钮
    private readonly CheckBox rememberCheck = new CheckBox();               // “记住设置（写入注册表）”开关
    private readonly Label status = new Label();                            // 显示当前防休眠状态
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(); // 定时检查器
    private readonly NotifyIcon tray = new NotifyIcon();                    // 系统托盘图标
    private readonly ContextMenuStrip menu = new ContextMenuStrip();        // 托盘右键菜单

    private TimeSpan startTime;   // 内存中当前生效的开始时间
    private TimeSpan endTime;     // 内存中当前生效的结束时间
    private bool? applied;        // 记录上次已成功应用到系统的状态（null 表示尚未应用或需强制刷新）

    internal AwakeForm()
    {
        bool rememberEnabled;
        // 启动时先尝试读取持久化配置；读不到或异常时自动回退到默认值
        Program.LoadSchedule(out startTime, out endTime, out rememberEnabled);

        // 窗体基础外观设置（“防休眠”）
        Text = "\u9632\u4f11\u7720";
        ClientSize = new Size(360, 224);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Application;

        // 1. 顶部时间段显示标签
        schedule.SetBounds(16, 12, 328, 26);
        schedule.TextAlign = ContentAlignment.MiddleCenter;
        UpdateScheduleText();

        // 2. 开始与结束时间选择器
        ConfigureTimePicker(startPicker, startTime, 24, 46);
        ConfigureTimePicker(endPicker, endTime, 150, 46);

        // 3. “确定”按钮：保存设置并立即生效
        applyBtn.Text = "\u786e\u5b9a";
        applyBtn.SetBounds(276, 45, 64, 28);
        applyBtn.Click += delegate { ApplySchedule(); };

        // 4. “记住设置到注册表”复选框：取消勾选则仅在当前内存生效，重启恢复默认
        rememberCheck.Text = "\u8bb0\u4f4f\u8bbe\u7f6e\uff08\u5199\u5165\u6ce8\u518c\u8868\uff0c\u5931\u8d25\u4ec5\u5f53\u524d\u751f\u6548\uff09";
        rememberCheck.Checked = rememberEnabled;
        rememberCheck.SetBounds(24, 80, 320, 26);

        // 5. 状态提示标签
        status.SetBounds(12, 110, 336, 32);
        status.TextAlign = ContentAlignment.MiddleCenter;

        // 6. “退出”按钮
        Button exit = new Button();
        exit.Text = "\u9000\u51fa";
        exit.SetBounds(135, 154, 90, 32);
        exit.Click += delegate { Close(); };

        // 将全部 7 个子控件加入窗体
        Controls.AddRange(new Control[] { schedule, startPicker, endPicker, applyBtn, rememberCheck, status, exit });

        // 配置托盘右键菜单：“显示”与“退出”
        menu.Items.Add("\u663e\u793a", null, delegate { RestoreWindow(); });
        menu.Items.Add("\u9000\u51fa", null, delegate { Close(); });

        // 配置系统托盘图标
        tray.Icon = Icon;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { RestoreWindow(); };
        tray.Visible = true;

        // 最小化窗体时自动隐藏到托盘
        Resize += delegate
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };

        // 设置定时器间隔为 15000 毫秒（15 秒），兼顾响应速度与极低 CPU 占用（如需 1 分钟可改为 60000）
        timer.Interval = 15000;
        timer.Tick += delegate { UpdateState(); };
        UpdateState();
        timer.Start();
    }

    // 配置时间选择器：自定义 HH:mm 格式并使用上下箭头调节
    private static void ConfigureTimePicker(DateTimePicker picker, TimeSpan initial, int x, int y)
    {
        DateTime today = DateTime.Today;
        picker.Format = DateTimePickerFormat.Custom;
        picker.CustomFormat = "HH:mm";
        picker.ShowUpDown = true;
        picker.Value = today.Add(initial);
        picker.SetBounds(x, y, 116, 28);
    }

    // 刷新顶部时间段文本（“每天 HH:mm - HH:mm”）
    private void UpdateScheduleText()
    {
        schedule.Text = string.Format("\u6bcf\u5929 {0:hh\\:mm} - {1:hh\\:mm}", startTime, endTime);
    }

    // 点击“确定”后的处理逻辑：先更新内存并生效，再按开关尝试持久化到注册表
    private void ApplySchedule()
    {
        // 1. 无论是否写入注册表，先更新内存中的时间段，保证本次运行立即生效
        startTime = new TimeSpan(startPicker.Value.Hour, startPicker.Value.Minute, 0);
        endTime = new TimeSpan(endPicker.Value.Hour, endPicker.Value.Minute, 0);
        bool remember = rememberCheck.Checked;

        UpdateScheduleText();

        // 重置 applied 状态，强制按新时间段重新向系统应用一次电源策略
        applied = null;
        UpdateState();

        // 2. 根据开关决定是否写入注册表；若开启但写入失败，自动降级为“仅当前运行内存生效”
        if (!remember)
        {
            // “时间已生效（仅本次运行有效，重启后恢复默认）。”
            MessageBox.Show("\u65f6\u95f4\u5df2\u751f\u6548\uff08\u4ec5\u672c\u6b21\u8fd0\u884c\u6709\u6548\uff0c\u91cd\u542f\u540e\u6062\u590d\u9ed8\u8ba4\uff09\u3002",
                "\u9632\u4f11\u7720");
            return;
        }

        bool saved = Program.TrySaveSchedule(startTime, endTime, true);
        MessageBox.Show(
            saved
                // “时间设置已保存并生效。”
                ? "\u65f6\u95f4\u8bbe\u7f6e\u5df2\u4fdd\u5b58\u5e76\u751f\u6548\u3002"
                // “时间已在当前运行生效（注册表写入失败，重启后恢复默认）。”
                : "\u65f6\u95f4\u5df2\u5728\u5f53\u524d\u8fd0\u884c\u751f\u6548\uff08\u6ce8\u518c\u8868\u5199\u5165\u5931\u8d25\uff0c\u91cd\u542f\u540e\u6062\u590d\u9ed8\u8ba4\uff09\u3002",
            "\u9632\u4f11\u7720");
    }

    // 恢复显示被隐藏或最小化的主窗体
    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    // 根据当前时间与配置时段，更新系统防休眠状态、界面文字与托盘提示
    private void UpdateState()
    {
        bool active = Program.IsActive(DateTime.Now.TimeOfDay, startTime, endTime);

        // 若已成功应用过相同状态，直接跳过重复调用
        if (applied.HasValue && applied.Value == active)
            return;

        if (Program.SetThreadExecutionState(active ? Program.KeepActive : Program.Continuous) == 0)
        {
            applied = null;
            // “设置失败，正在重试” / “防休眠：设置失败”
            status.Text = "\u8bbe\u7f6e\u5931\u8d25\uff0c\u6b63\u5728\u91cd\u8bd5";
            status.ForeColor = Color.Firebrick;
            tray.Text = "\u9632\u4f11\u7720\uff1a\u8bbe\u7f6e\u5931\u8d25";
            return;
        }

        applied = active;
        status.Text = active
            // “防休眠中” / “时段外，允许正常休眠”
            ? "\u9632\u4f11\u7720\u4e2d"
            : "\u65f6\u6bb5\u5916\uff0c\u5141\u8bb8\u6b63\u5e38\u4f11\u7720";
        status.ForeColor = active ? Color.ForestGreen : Color.DimGray;
        tray.Text = active
            // “防休眠：已启用（至 HH:mm）”
            ? string.Format("\u9632\u4f11\u7720\uff1a\u5df2\u542f\u7528\uff08\u81f3 {0:hh\\:mm}\uff09", endTime)
            // “防休眠：等待 HH:mm”
            : string.Format("\u9632\u4f11\u7720\uff1a\u7b49\u5f85 {0:hh\\:mm}", startTime);
    }

    // 窗体关闭时清理定时器、恢复电源状态并释放托盘与菜单资源
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        Program.SetThreadExecutionState(Program.Continuous);
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        timer.Dispose();
        base.OnFormClosed(e);
    }
}