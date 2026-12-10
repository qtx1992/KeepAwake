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

    internal static bool IsActive(TimeSpan time)
    {
        return time >= new TimeSpan(8, 30, 0) && time < new TimeSpan(17, 30, 0);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            if (IsActive(new TimeSpan(8, 29, 59)) ||
                !IsActive(new TimeSpan(8, 30, 0)) ||
                !IsActive(new TimeSpan(12, 0, 0)) ||
                !IsActive(new TimeSpan(17, 29, 59)) ||
                IsActive(new TimeSpan(17, 30, 0)) ||
                IsActive(TimeSpan.Zero))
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
                    shown = form.Controls.Count == 3;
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
    private readonly Label status = new Label();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private bool? applied;

    internal AwakeForm()
    {
        Text = "\u9632\u4f11\u7720";
        ClientSize = new Size(340, 155);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Application;

        Label schedule = new Label();
        schedule.Text = "\u6bcf\u5929 08:30 - 17:30";
        schedule.SetBounds(20, 16, 300, 28);
        schedule.TextAlign = ContentAlignment.MiddleCenter;
        status.SetBounds(12, 50, 316, 34);
        status.TextAlign = ContentAlignment.MiddleCenter;
        Button exit = new Button();
        exit.Text = "\u9000\u51fa";
        exit.SetBounds(125, 104, 90, 32);
        exit.Click += delegate { Close(); };
        Controls.AddRange(new Control[] { schedule, status, exit });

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
        timer.Interval = 1000;
        timer.Tick += delegate { UpdateState(); };
        UpdateState();
        timer.Start();
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void UpdateState()
    {
        bool active = Program.IsActive(DateTime.Now.TimeOfDay);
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
            ? "\u9632\u4f11\u7720\uff1a\u5df2\u542f\u7528"
            : "\u9632\u4f11\u7720\uff1a\u7b49\u5f85 08:30";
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
