using System;                           // 基础类型与系统功能（TimeSpan、DateTime、Action 等）
using System.Drawing;                   // 图形与界面元素（Size、Font、Color、SystemIcons）
using System.Runtime.InteropServices;     // 调用 Windows 底层 API（DllImport）所需的命名空间
using System.Threading;                 // 多线程与同步原语（Mutex）
using System.Windows.Forms;             // Windows 桌面窗体控件（Form、Label、Button、Timer、NotifyIcon）

// 程序主入口类，internal 表示仅当前程序集内部可见，static 表示无需实例化即可调用成员
internal static class Program
{
    // Windows API 标志位：ES_CONTINUOUS（0x80000000），表示状态持续生效直到再次修改
    internal const uint Continuous = 0x80000000;

    // 组合标志位：持续生效 + 阻止系统休眠(1 = ES_SYSTEM_REQUIRED) + 阻止屏幕关闭(2 = ES_DISPLAY_REQUIRED)
    internal const uint KeepActive = Continuous | 1 | 2;

    // 声明调用 Windows 系统 DLL "kernel32.dll" 中的 SetThreadExecutionState 函数
    [DllImport("kernel32.dll")]
    internal static extern uint SetThreadExecutionState(uint flags);

    // 判断传入的时间是否落在 [08:30:00, 17:30:00) 时间段内（含 08:30，不含 17:30）
    internal static bool IsActive(TimeSpan time)
    {
        return time >= new TimeSpan(8, 30, 0) && time < new TimeSpan(17, 30, 0);
    }

    // [STAThread] 表示单线程单元模型，Windows Forms 与剪贴板/托盘等 COM 组件必须使用它
    [STAThread]
    private static int Main(string[] args)
    {
        // 分支 1：命令行传入 --self-test 时，执行逻辑与系统 API 自检
        if (args.Length == 1 && args[0] == "--self-test")
        {
            // 逐一验证边界时间点：08:29:59 应为 false，08:30:00~17:29:59 应为 true，17:30:00 与 00:00:00 应为 false
            if (IsActive(new TimeSpan(8, 29, 59)) ||
                !IsActive(new TimeSpan(8, 30, 0)) ||
                !IsActive(new TimeSpan(12, 0, 0)) ||
                !IsActive(new TimeSpan(17, 29, 59)) ||
                IsActive(new TimeSpan(17, 30, 0)) ||
                IsActive(TimeSpan.Zero))
                return 1; // 时间判断逻辑不符合预期，返回错误码 1

            try
            {
                // 尝试调用 SetThreadExecutionState(KeepActive)，返回 0 表示调用失败
                return SetThreadExecutionState(KeepActive) == 0 ? 2 : 0;
            }
            finally
            {
                // 无论是否成功，测试结束都恢复默认电源状态，避免残留影响
                SetThreadExecutionState(Continuous);
            }
        }

        // 分支 2：命令行传入 --ui-test 时，启动窗体做一次快速界面测试后自动关闭
        if (args.Length == 1 && args[0] == "--ui-test")
        {
            Application.EnableVisualStyles();               // 启用现代视觉样式（如圆角按钮）
            Application.SetCompatibleTextRenderingDefault(false); // 使用较新的 GDI+ 文本渲染方式
            bool shown = false;                             // 记录窗体显示时控件数量是否符合预期

            using (AwakeForm form = new AwakeForm())        // using 确保窗体离开作用域后自动释放资源
            {
                form.Shown += delegate                      // 订阅窗体首次显示完成事件
                {
                    shown = form.Controls.Count == 3;       // 检查窗体上是否有 3 个控件（schedule、status、exit）
                    form.BeginInvoke(new Action(form.Close)); // 异步投递关闭窗体消息，避免在 Shown 事件中直接关窗引发异常
                };
                Application.Run(form);                      // 启动消息循环并显示窗体，直到窗体关闭
            }
            return shown ? 0 : 3;                           // 控件数量正确返回 0，否则返回 3
        }

        // 正常启动流程：使用命名 Mutex 实现“单实例运行”（防止同时开两个防休眠程序）
        bool created; // 输出参数：true 表示当前进程成功创建了该互斥量（即首个实例）
        using (Mutex instance = new Mutex(true, @"Local\SimpleKeepAwake08301730", out created))
        {
            if (!created) // 如果已存在同名 Mutex，说明程序已经在运行
            {
                // 注意：代码里使用的是 \uXXXX Unicode 转义写法，实际显示为中文提示
                MessageBox.Show("\u9632\u4f11\u7720\u5df2\u5728\u8fd0\u884c\uff0c\u8bf7\u67e5\u770b\u4efb\u52a1\u680f\u6216\u6258\u76d8\u56fe\u6807\u3002",
                    "\u9632\u4f11\u7720");
                return 0; // 直接退出当前重复启动的进程
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Application.Run(new AwakeForm()); // 运行主窗体，进入持续监听与防休眠状态
            }
            finally
            {
                // 程序退出前务必恢复默认电源状态，释放互斥锁
                SetThreadExecutionState(Continuous);
                instance.ReleaseMutex();
            }
        }
        return 0;
    }
}

// 主窗体类：sealed 表示不能被其他类继承
internal sealed class AwakeForm : Form
{
    // readonly 表示引用字段只能在声明处或构造函数中赋值
    private readonly Label status = new Label();                  // 显示当前“防休眠中 / 时段外”状态的标签
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(); // 每秒触发一次的定时器
    private readonly NotifyIcon tray = new NotifyIcon();          // 系统托盘图标
    private readonly ContextMenuStrip menu = new ContextMenuStrip(); // 托盘右键菜单
    private bool? applied;                                      // 可空布尔值：null=尚未应用，true=已启用防休眠，false=已恢复允许休眠

    internal AwakeForm()
    {
        Text = "\u9632\u4f11\u7720";                          // 窗体标题：“防休眠”
        ClientSize = new Size(340, 155);                      // 窗体客户区宽高（不含标题栏和边框）
        AutoScaleMode = AutoScaleMode.Dpi;                    // 根据系统 DPI 自动缩放界面，适配高分屏
        Font = new Font("Microsoft YaHei UI", 10F);           // 设置默认字体为微软雅黑 UI，字号 10
        FormBorderStyle = FormBorderStyle.FixedSingle;        // 固定单线边框，不允许用户拖拽改变大小
        MaximizeBox = false;                                  // 禁用最大化按钮
        StartPosition = FormStartPosition.CenterScreen;       // 启动时居中显示在屏幕上
        Icon = SystemIcons.Application;                       // 使用系统默认应用程序图标

        // 1. 时间段说明标签
        Label schedule = new Label();
        schedule.Text = "\u6bcf\u5929 08:30 - 17:30";          // “每天 08:30 - 17:30”
        schedule.SetBounds(20, 16, 300, 28);                  // 位置 (x=20, y=16)，大小 (宽=300, 高=28)
        schedule.TextAlign = ContentAlignment.MiddleCenter;   // 文字水平与垂直居中

        // 2. 动态状态标签
        status.SetBounds(12, 50, 316, 34);
        status.TextAlign = ContentAlignment.MiddleCenter;

        // 3. 退出按钮
        Button exit = new Button();
        exit.Text = "\u9000\u51fa";                          // “退出”
        exit.SetBounds(125, 104, 90, 32);
        exit.Click += delegate { Close(); };                  // 点击按钮时关闭窗体

        // 将 3 个子控件添加到窗体中（与 --ui-test 中 form.Controls.Count == 3 对应）
        Controls.AddRange(new Control[] { schedule, status, exit });

        // 配置托盘右键菜单项：“显示”和“退出”
        menu.Items.Add("\u663e\u793a", null, delegate { RestoreWindow(); });
        menu.Items.Add("\u9000\u51fa", null, delegate { Close(); });

        // 配置系统托盘图标
        tray.Icon = Icon;                                     // 托盘图标与窗体图标保持一致
        tray.ContextMenuStrip = menu;                         // 绑定右键菜单
        tray.DoubleClick += delegate { RestoreWindow(); };    // 双击托盘图标恢复显示窗体
        tray.Visible = true;                                  // 让托盘图标在右下角显示出来

        // 监听窗体大小变化：当用户点击最小化时，隐藏窗体（只留托盘图标）
        Resize += delegate
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };

        // 配置定时器：每 1000 毫秒（1 秒）检查一次当前时间是否需要切换防休眠状态
        timer.Interval = 1000;
        timer.Tick += delegate { UpdateState(); };
        UpdateState();                                        // 构造函数结束前先立即执行一次状态更新
        timer.Start();                                        // 启动定时器
    }

    // 恢复显示被隐藏或最小化的主窗体
    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    // 核心状态更新方法：根据当前时间决定启用还是关闭防休眠
    private void UpdateState()
    {
        bool active = Program.IsActive(DateTime.Now.TimeOfDay); // 获取当前时间点是否处于生效时段

        // 如果之前已经成功应用过相同的 active 状态，就直接跳过，避免每秒重复调用系统 API
        if (applied.HasValue && applied.Value == active)
            return;

        // 调用 Windows API：生效时段传 KeepActive，非生效时段传 Continuous
        if (Program.SetThreadExecutionState(active ? Program.KeepActive : Program.Continuous) == 0)
        {
            applied = null;                                   // 调用失败则清空状态标记，下次继续重试
            status.Text = "\u8bbe\u7f6e\u5931\u8d25\uff0c\u6b63\u5728\u91cd\u8bd5"; // “设置失败，正在重试”
            status.ForeColor = Color.Firebrick;
            tray.Text = "\u9632\u4f11\u7720\uff1a\u8bbe\u7f6e\u5931\u8d25";
            return;
        }

        // API 调用成功后，记录最新状态并刷新界面与托盘提示文字
        applied = active;
        status.Text = active
            ? "\u9632\u4f11\u7720\u4e2d"                      // “防休眠中”
            : "\u65f6\u6bb5\u5916\uff0c\u5141\u8bb8\u6b63\u5e38\u4f11\u7720"; // “时段外，允许正常休眠”
        status.ForeColor = active ? Color.ForestGreen : Color.DimGray;
        tray.Text = active
            ? "\u9632\u4f11\u7720\uff1a\u5df2\u542f\u7528"      // “防休眠：已启用”
            : "\u9632\u4f11\u7720\uff1a\u7b49\u5f85 08:30";    // “防休眠：等待 08:30”
    }

    // 重写窗体关闭后的清理逻辑：停表、恢复电源状态、释放托盘与菜单资源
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