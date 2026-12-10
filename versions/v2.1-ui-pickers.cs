using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    internal const uint Continuous = 0x80000000;
    internal const uint KeepActive = Continuous | 1 | 2;

    [DllImport("kernel32.dll")]
    internal static extern uint SetThreadExecutionState(uint flags);

    // 改为接收动态的 start 和 end 时间段
    internal static bool IsActive(TimeSpan time, TimeSpan start, TimeSpan end)
    {
        if (start == end)
            return false;

        // 正常情况：例如 08:30 到 17:30（同一天内）
        if (start < end)
            return time >= start && time < end;

        // 跨午夜情况：例如 22:00 到次日 06:00
        return time >= start || time < end;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            TimeSpan s = new TimeSpan(8, 30, 0);
            TimeSpan e = new TimeSpan(17, 30, 0);
            if (IsActive(new TimeSpan(8, 29, 59), s, e) ||
                !IsActive(new TimeSpan(8, 30, 0), s, e) ||
                !IsActive(new TimeSpan(12, 0, 0), s, e) ||
                !IsActive(new TimeSpan(17, 29, 59), s, e) ||
                IsActive(new TimeSpan(17, 30, 0), s, e) ||
                IsActive(TimeSpan.Zero, s, e))
                return 1;
            try
            {
                return SetThreadExecutionState(KeepActive) == 0 ? 2 : 0;
            }
            finally
            {
                SetThreadExecutionState(Continuous);
            }
        }

        if (args.Length == 1 && args[0] == "--ui-test")
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool shown = false;
            using (AwakeForm form = new AwakeForm())
            {
                form.Shown += delegate
                {
                    shown = form.Controls.Count == 6;
                    form.BeginInvoke(new Action(form.Close));
                };
                Application.Run(form);
            }
            return shown ? 0 : 3;
        }

        bool created;
        using (Mutex instance = new Mutex(true, @"Local\SimpleKeepAwake08301730", out created))
        {
            if (!created)
            {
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
                SetThreadExecutionState(Continuous);
                instance.ReleaseMutex();
            }
        }
        return 0;
    }
}

internal sealed class AwakeForm : Form
{
    private readonly Label schedule = new Label();
    private readonly DateTimePicker startPicker = new DateTimePicker();
    private readonly DateTimePicker endPicker = new DateTimePicker();
    private readonly Button applyBtn = new Button();
    private readonly Label status = new Label();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();

    private TimeSpan startTime = new TimeSpan(8, 30, 0);
    private TimeSpan endTime = new TimeSpan(17, 30, 0);
    private bool? applied;

    internal AwakeForm()
    {
        Text = "\u9632\u4f11\u7720";
        ClientSize = new Size(360, 200);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Application;

        schedule.SetBounds(16, 12, 328, 26);
        schedule.TextAlign = ContentAlignment.MiddleCenter;
        UpdateScheduleText();

        // 开始时间选择器（仅显示时:分）
        ConfigureTimePicker(startPicker, startTime, 24, 46);
        // 结束时间选择器（仅显示时:分）
        ConfigureTimePicker(endPicker, endTime, 150, 46);

        // “确定”按钮：保存新时间并立即生效
        applyBtn.Text = "\u786e\u5b9a"; // “确定”
        applyBtn.SetBounds(276, 45, 64, 28);
        applyBtn.Click += delegate { ApplySchedule(); };

        status.SetBounds(12, 86, 336, 34);
        status.TextAlign = ContentAlignment.MiddleCenter;

        Button exit = new Button();
        exit.Text = "\u9000\u51fa";
        exit.SetBounds(135, 136, 90, 32);
        exit.Click += delegate { Close(); };

        Controls.AddRange(new Control[] { schedule, startPicker, endPicker, applyBtn, status, exit });

        menu.Items.Add("\u663e\u793a", null, delegate { RestoreWindow(); });
        menu.Items.Add("\u9000\u51fa", null, delegate { Close(); });
        tray.Icon = Icon;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { RestoreWindow(); };
        tray.Visible = true;

        Resize += delegate
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };

        // 改为 15 秒检查一次，足够及时且负担极低（如需 1 分钟可改为 60000）
        timer.Interval = 15000;
        timer.Tick += delegate { UpdateState(); };
        UpdateState();
        timer.Start();
    }

    private static void ConfigureTimePicker(DateTimePicker picker, TimeSpan initial, int x, int y)
    {
        DateTime today = DateTime.Today;
        picker.Format = DateTimePickerFormat.Custom;
        picker.CustomFormat = "HH:mm";
        picker.ShowUpDown = true; // 使用上下箭头调时间，比弹日历更顺手
        picker.Value = today.Add(initial);
        picker.SetBounds(x, y, 116, 28);
    }

    private void UpdateScheduleText()
    {
        schedule.Text = string.Format("\u6bcf\u5929 {0:hh\\:mm} - {1:hh\\:mm}", startTime, endTime);
    }

    private void ApplySchedule()
    {
        // 只取时和分，秒归零
        startTime = new TimeSpan(startPicker.Value.Hour, startPicker.Value.Minute, 0);
        endTime = new TimeSpan(endPicker.Value.Hour, endPicker.Value.Minute, 0);

        UpdateScheduleText();

        // 置空 applied，强制下一次 UpdateState 重新调用 SetThreadExecutionState
        applied = null;
        UpdateState();

        MessageBox.Show("\u65f6\u95f4\u8bbe\u7f6e\u5df2\u751f\u6548\u3002", "\u9632\u4f11\u7720");
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void UpdateState()
    {
        bool active = Program.IsActive(DateTime.Now.TimeOfDay, startTime, endTime);
        if (applied.HasValue && applied.Value == active)
            return;

        if (Program.SetThreadExecutionState(active ? Program.KeepActive : Program.Continuous) == 0)
        {
            applied = null;
            status.Text = "\u8bbe\u7f6e\u5931\u8d25\uff0c\u6b63\u5728\u91cd\u8bd5";
            status.ForeColor = Color.Firebrick;
            tray.Text = "\u9632\u4f11\u7720\uff1a\u8bbe\u7f6e\u5931\u8d25";
            return;
        }

        applied = active;
        status.Text = active
            ? "\u9632\u4f11\u7720\u4e2d"
            : "\u65f6\u6bb5\u5916\uff0c\u5141\u8bb8\u6b63\u5e38\u4f11\u7720";
        status.ForeColor = active ? Color.ForestGreen : Color.DimGray;
        tray.Text = active
            ? string.Format("\u9632\u4f11\u7720\uff1a\u5df2\u542f\u7528\uff08\u81f3 {0:hh\\:mm}\uff09", endTime)
            : string.Format("\u9632\u4f11\u7720\uff1a\u7b49\u5f85 {0:hh\\:mm}", startTime);
    }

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