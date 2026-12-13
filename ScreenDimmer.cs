// Screen Dimmer for Windows 10
// ---------------------------------------------------------------------------
// A tray app that lays a click-through, always-on-top tinted overlay across
// every monitor, so bright apps and websites become easier on the eyes.
//
// Written for the C# 5 compiler that ships with Windows 10
// (%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe), so no SDK or
// Visual Studio is needed. Run build.bat to produce ScreenDimmer.exe.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Screen Dimmer")]
[assembly: System.Reflection.AssemblyProduct("Screen Dimmer")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace ScreenDimmer
{
    // -----------------------------------------------------------------------
    // Win32 interop
    // -----------------------------------------------------------------------
    static class Native
    {
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint LWA_ALPHA = 0x2;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        public const int WM_NCHITTEST = 0x0084;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_DPICHANGED = 0x02E0;
        public const int HTTRANSPARENT = -1;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;

        // Windows 10 2004+: window is invisible to screenshots / screen sharing.
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public static void EnableDpiAwareness()
        {
            // Per-monitor v2 means every coordinate is a real pixel, so the
            // overlay lines up exactly on mixed-DPI multi-monitor setups.
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch (EntryPointNotFoundException) { }
            try { SetProcessDPIAware(); } catch { }
        }
    }

    // -----------------------------------------------------------------------
    // Settings (stored in %APPDATA%\ScreenDimmer\settings.ini)
    // -----------------------------------------------------------------------
    class Settings
    {
        public const int MaxDim = 90;   // never allow a fully black screen

        public bool Enabled = true;
        public int Dim = 40;            // 0..MaxDim, percent overlay opacity
        public Color Tint = Color.FromArgb(255, 147, 41);
        public int TintAmount = 25;     // 0..100, how much of the tint color is mixed in
        public bool FileExisted;

        public static readonly Color DefaultTint = Color.FromArgb(255, 147, 41);

        static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ScreenDimmer", "settings.ini");
            }
        }

        public void Clamp()
        {
            Dim = Math.Max(0, Math.Min(MaxDim, Dim));
            TintAmount = Math.Max(0, Math.Min(100, TintAmount));
        }

        public void ResetToDefaults()
        {
            Enabled = true;
            Dim = 40;
            Tint = DefaultTint;
            TintAmount = 25;
        }

        // Overlay pixel = screen * (1 - alpha) + OverlayColor * alpha
        public Color OverlayColor()
        {
            return Color.FromArgb(
                Tint.R * TintAmount / 100,
                Tint.G * TintAmount / 100,
                Tint.B * TintAmount / 100);
        }

        public byte OverlayAlpha()
        {
            return (byte)Math.Round(Dim * 255 / 100.0);
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                s.FileExisted = true;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = raw.Substring(eq + 1).Trim();
                    int n;
                    switch (key)
                    {
                        case "enabled":
                            s.Enabled = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "dim":
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Dim = n;
                            break;
                        case "tintamount":
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.TintAmount = n;
                            break;
                        case "tint":
                            if (int.TryParse(val.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n))
                                s.Tint = Color.FromArgb((n >> 16) & 0xFF, (n >> 8) & 0xFF, n & 0xFF);
                            break;
                    }
                }
            }
            catch { /* corrupt or unreadable file: fall back to defaults */ }
            s.Clamp();
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[]
                {
                    "enabled=" + (Enabled ? "1" : "0"),
                    "dim=" + Dim.ToString(CultureInfo.InvariantCulture),
                    "tint=" + string.Format("{0:X2}{1:X2}{2:X2}", Tint.R, Tint.G, Tint.B),
                    "tintAmount=" + TintAmount.ToString(CultureInfo.InvariantCulture),
                });
                FileExisted = true;
            }
            catch { /* not fatal; settings just won't persist */ }
        }
    }

    // -----------------------------------------------------------------------
    // "Start with Windows" (per-user Run key, no admin rights needed)
    // -----------------------------------------------------------------------
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "ScreenDimmer";

        public static bool IsEnabled()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return k != null && k.GetValue(ValueName) != null;
            }
        }

        public static void Set(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) return;
                if (on) k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue(ValueName, false);
            }
        }
    }

    // -----------------------------------------------------------------------
    // The overlay: one borderless window spanning the whole virtual desktop
    // -----------------------------------------------------------------------
    class OverlayForm : Form
    {
        public OverlayForm()
        {
            Text = "Screen Dimmer Overlay";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Bounds = SystemInformation.VirtualScreen;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // Layered + transparent = see-through and click-through.
                // Toolwindow + noactivate = never in Alt+Tab, never steals focus.
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT |
                              Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE |
                              Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetLayeredWindowAttributes(Handle, 0, 0, Native.LWA_ALPHA);
            // Keep screenshots and screen shares looking normal (fails harmlessly
            // on Windows 10 builds older than 2004).
            try { Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE); } catch { }
        }

        public void SetLook(Color color, byte alpha)
        {
            if (BackColor != color) BackColor = color;
            Native.SetLayeredWindowAttributes(Handle, 0, alpha, Native.LWA_ALPHA);
        }

        public void CoverAllScreens()
        {
            Rectangle r = SystemInformation.VirtualScreen;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.X, r.Y, r.Width, r.Height,
                Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void BringToTop()
        {
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_NCHITTEST:
                    m.Result = new IntPtr(Native.HTTRANSPARENT);   // belt and braces click-through
                    return;
                case Native.WM_DPICHANGED:
                    m.Result = IntPtr.Zero;                        // keep our own pixel-exact size
                    return;
                case Native.WM_DISPLAYCHANGE:
                    base.WndProc(ref m);
                    BeginInvoke(new MethodInvoker(CoverAllScreens)); // monitor added/removed/resized
                    return;
            }
            base.WndProc(ref m);
        }
    }

    // -----------------------------------------------------------------------
    // Global hotkeys via a hidden message-only window
    // -----------------------------------------------------------------------
    class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action<int> Pressed;
        readonly List<int> registered = new List<int>();

        public HotkeyWindow()
        {
            var cp = new CreateParams();
            cp.Parent = Native.HWND_MESSAGE;
            CreateHandle(cp);
        }

        public bool Register(int id, uint modifiers, Keys key)
        {
            bool ok = Native.RegisterHotKey(Handle, id, modifiers, (uint)key);
            if (ok) registered.Add(id);
            return ok;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && Pressed != null)
                Pressed(m.WParam.ToInt32());
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            foreach (int id in registered) Native.UnregisterHotKey(Handle, id);
            registered.Clear();
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    // -----------------------------------------------------------------------
    // Tray icon artwork (a crescent moon), drawn at runtime
    // -----------------------------------------------------------------------
    static class AppIcon
    {
        public static Icon Create()
        {
            var bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var path = new GraphicsPath())
                using (var cut = new GraphicsPath())
                {
                    path.AddEllipse(3, 3, 26, 26);
                    cut.AddEllipse(12, -2, 24, 24);
                    using (var region = new Region(path))
                    {
                        region.Exclude(cut);
                        using (var brush = new SolidBrush(Color.FromArgb(255, 196, 92)))
                            g.FillRegion(brush, region);
                    }
                }
            }
            // The HICON intentionally lives for the life of the process.
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    // -----------------------------------------------------------------------
    // Settings window
    // -----------------------------------------------------------------------
    class SettingsForm : Form
    {
        readonly DimmerApp app;
        bool syncing;

        readonly CheckBox chkEnabled;
        readonly Label lblDim;
        readonly TrackBar trkDim;
        readonly Panel swatch;
        readonly Label lblTint;
        readonly TrackBar trkTint;
        readonly CheckBox chkStartup;

        public SettingsForm(DimmerApp app, Icon icon)
        {
            this.app = app;

            Text = "Screen Dimmer";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.Sizable;   // edges can be dragged
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            // Layout is measured from the real font and control sizes at the
            // current DPI, so no extra auto-scaling is applied on top of it.
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f);

            int em = Font.Height;    // height of one line of text, in real pixels
            int gap = em / 2;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                AutoScroll = true,   // safety net: scroll rather than ever clip
                Padding = new Padding(em, gap, em, gap)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            // --- on/off ---
            chkEnabled = new CheckBox { Text = "Dimmer on", AutoSize = true, Margin = new Padding(0, gap, 0, 0) };
            chkEnabled.Font = new Font(Font, FontStyle.Bold);
            chkEnabled.CheckedChanged += delegate { if (!syncing) { app.Settings.Enabled = chkEnabled.Checked; app.Apply(); } };
            AddRow(root, chkEnabled);

            // --- dimming ---
            lblDim = new Label { AutoSize = true, Margin = new Padding(0, em, 0, 0) };
            AddRow(root, lblDim);
            trkDim = new TrackBar
            {
                Minimum = 0, Maximum = Settings.MaxDim, TickFrequency = 10, SmallChange = 1, LargeChange = 5,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0)
            };
            trkDim.ValueChanged += delegate { if (!syncing) { app.Settings.Dim = trkDim.Value; app.Settings.Enabled = true; app.Apply(); } };
            AddRow(root, trkDim);

            // --- tint color ---
            AddRow(root, new Label { Text = "Tint color", AutoSize = true, Margin = new Padding(0, gap, 0, 0) });
            var colorRow = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0)
            };
            var presets = new[]
            {
                MakePreset("Warm", Color.FromArgb(255, 147, 41), em),
                MakePreset("Amber", Color.FromArgb(255, 100, 0), em),
                MakePreset("Red", Color.FromArgb(255, 30, 0), em),
                MakeButton("Custom…", em)
            };
            presets[3].Click += delegate { PickCustomColor(); };
            int btnHeight = presets[0].GetPreferredSize(Size.Empty).Height;
            swatch = new Panel
            {
                Size = new Size(em * 2, btnHeight - 2), BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 4, gap, 4)
            };
            colorRow.Controls.Add(swatch);
            colorRow.Controls.AddRange(presets);
            AddRow(root, colorRow);

            // --- tint amount ---
            lblTint = new Label { AutoSize = true, Margin = new Padding(0, em, 0, 0) };
            AddRow(root, lblTint);
            AddRow(root, new Label
            {
                Text = "0% gives plain gray dimming; higher adds more of the tint color.",
                AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 2, 0, 0)
            });
            trkTint = new TrackBar
            {
                Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 1, LargeChange = 10,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0)
            };
            trkTint.ValueChanged += delegate { if (!syncing) { app.Settings.TintAmount = trkTint.Value; app.Apply(); } };
            AddRow(root, trkTint);

            // --- startup ---
            chkStartup = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(0, gap, 0, 0) };
            chkStartup.CheckedChanged += delegate
            {
                if (syncing) return;
                try { Startup.Set(chkStartup.Checked); }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't change the startup setting:\n" + ex.Message, "Screen Dimmer"); }
            };
            AddRow(root, chkStartup);

            // --- hotkey help ---
            AddRow(root, new Label
            {
                AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, em, 0, 0),
                Text = "Hotkeys (work anywhere):\n" +
                       "    Dimmer:  Ctrl + Alt + Page Down\n" +
                       "    Brighter:  Ctrl + Alt + Page Up\n" +
                       "    On / off:  Ctrl + Alt + Home"
            });

            // --- filler row soaks up extra height when the window is enlarged ---
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(new Panel { Size = Size.Empty, Margin = new Padding(0) });

            // --- buttons ---
            var buttons = new TableLayoutPanel
            {
                ColumnCount = 2, RowCount = 1, AutoSize = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, em, 0, 0)
            };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            var btnDefaults = MakeButton("Defaults", em);
            btnDefaults.Anchor = AnchorStyles.Left;
            btnDefaults.Margin = new Padding(0);
            btnDefaults.Click += delegate { app.Settings.ResetToDefaults(); app.Apply(); };
            var btnClose = MakeButton("Close", em);
            btnClose.Anchor = AnchorStyles.Right;
            btnClose.Margin = new Padding(0);
            btnClose.Click += delegate { Hide(); };
            buttons.Controls.Add(btnDefaults, 0, 0);
            buttons.Controls.Add(btnClose, 1, 0);
            AddRow(root, buttons);
            CancelButton = btnClose;

            Controls.Add(root);

            app.Changed += OnAppChanged;
            SyncFromSettings();

            // Size the window to fit everything, and never let it shrink below that.
            // (Padding is added explicitly; a few spare pixels are better than clipping.)
            Size pref = root.GetPreferredSize(Size.Empty);
            ClientSize = new Size(
                Math.Max(pref.Width + root.Padding.Horizontal, em * 26),
                pref.Height + root.Padding.Vertical + gap);
            MinimumSize = Size;
        }

        static void AddRow(TableLayoutPanel table, Control c)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(c);
        }

        static Button MakeButton(string text, int em)
        {
            return new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly,
                MinimumSize = new Size(em * 5, 0), Padding = new Padding(em / 3, 2, em / 3, 2)
            };
        }

        Button MakePreset(string name, Color color, int em)
        {
            Button b = MakeButton(name, em);
            b.Click += delegate { SetTint(color); };
            return b;
        }

        void SetTint(Color c)
        {
            app.Settings.Tint = c;
            if (app.Settings.TintAmount == 0) app.Settings.TintAmount = 30; // make the choice visible
            app.Settings.Enabled = true;
            app.Apply();
        }

        void PickCustomColor()
        {
            using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true, Color = app.Settings.Tint })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) SetTint(dlg.Color);
            }
        }

        void OnAppChanged(object sender, EventArgs e)
        {
            if (!IsDisposed) SyncFromSettings();
        }

        void SyncFromSettings()
        {
            syncing = true;
            try
            {
                Settings s = app.Settings;
                chkEnabled.Checked = s.Enabled;
                trkDim.Value = s.Dim;
                trkTint.Value = s.TintAmount;
                lblDim.Text = "Dimming: " + s.Dim + "%";
                lblTint.Text = "Tint amount: " + s.TintAmount + "%";
                swatch.BackColor = s.Tint;
                bool startup = false;
                try { startup = Startup.IsEnabled(); } catch { }
                chkStartup.Checked = startup;
            }
            finally { syncing = false; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;   // closing the window just hides it; the tray icon keeps running
                Hide();
                return;
            }
            app.Changed -= OnAppChanged;
            base.OnFormClosing(e);
        }
    }

    // -----------------------------------------------------------------------
    // Application: owns the overlay, tray icon, hotkeys and settings
    // -----------------------------------------------------------------------
    class DimmerApp : ApplicationContext
    {
        const int HK_DIMMER = 1, HK_BRIGHTER = 2, HK_TOGGLE = 3;
        const int Step = 5;

        readonly Settings settings;
        readonly Icon icon;
        readonly OverlayForm overlay;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem toggleItem;
        readonly HotkeyWindow hotkeys;
        readonly System.Windows.Forms.Timer keepOnTop;
        SettingsForm settingsForm;

        public event EventHandler Changed;
        public Settings Settings { get { return settings; } }

        public DimmerApp()
        {
            settings = Settings.Load();
            bool firstRun = !settings.FileExisted;
            icon = AppIcon.Create();

            overlay = new OverlayForm();

            // --- tray icon & menu ---
            var menu = new ContextMenuStrip();
            menu.Items.Add("Settings…", null, delegate { ShowSettings(); });
            toggleItem = new ToolStripMenuItem("Dimmer on", null, delegate { settings.Enabled = !settings.Enabled; Apply(); });
            menu.Items.Add(toggleItem);
            var levels = new ToolStripMenuItem("Dim level");
            foreach (int pct in new[] { 20, 40, 60, 80 })
            {
                int p = pct;
                levels.DropDownItems.Add(p + "%", null, delegate { settings.Dim = p; settings.Enabled = true; Apply(); });
            }
            menu.Items.Add(levels);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitApp(); });

            tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true, Text = "Screen Dimmer" };
            tray.DoubleClick += delegate { ShowSettings(); };

            // --- hotkeys ---
            hotkeys = new HotkeyWindow();
            hotkeys.Pressed += OnHotkey;
            var failed = new List<string>();
            if (!hotkeys.Register(HK_DIMMER, Native.MOD_CONTROL | Native.MOD_ALT, Keys.PageDown)) failed.Add("Ctrl+Alt+Page Down");
            if (!hotkeys.Register(HK_BRIGHTER, Native.MOD_CONTROL | Native.MOD_ALT, Keys.PageUp)) failed.Add("Ctrl+Alt+Page Up");
            if (!hotkeys.Register(HK_TOGGLE, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, Keys.Home)) failed.Add("Ctrl+Alt+Home");

            // Other topmost windows (taskbar, some popups) can climb above us;
            // quietly put the overlay back on top every so often.
            keepOnTop = new System.Windows.Forms.Timer { Interval = 1500 };
            keepOnTop.Tick += delegate { if (overlay.Visible) overlay.BringToTop(); };
            keepOnTop.Start();

            Apply();

            if (failed.Count > 0)
            {
                tray.ShowBalloonTip(5000, "Screen Dimmer",
                    "These hotkeys are already used by another program: " + string.Join(", ", failed.ToArray()),
                    ToolTipIcon.Warning);
            }
            else if (firstRun)
            {
                tray.ShowBalloonTip(5000, "Screen Dimmer is running",
                    "Double-click the moon icon for settings. Ctrl+Alt+Home turns dimming on/off.",
                    ToolTipIcon.Info);
            }
            if (firstRun) ShowSettings();
        }

        void OnHotkey(int id)
        {
            switch (id)
            {
                case HK_DIMMER:
                    settings.Dim = settings.Enabled ? settings.Dim + Step : Math.Max(settings.Dim, Step);
                    settings.Enabled = true;
                    break;
                case HK_BRIGHTER:
                    settings.Dim -= Step;
                    settings.Enabled = true;
                    break;
                case HK_TOGGLE:
                    settings.Enabled = !settings.Enabled;
                    break;
            }
            Apply();
        }

        public void Apply()
        {
            settings.Clamp();
            byte alpha = settings.OverlayAlpha();
            bool show = settings.Enabled && alpha > 0;

            if (show)
            {
                overlay.SetLook(settings.OverlayColor(), alpha);
                if (!overlay.Visible) overlay.Show();
                overlay.CoverAllScreens();
            }
            else if (overlay.Visible)
            {
                overlay.Hide();
            }

            toggleItem.Checked = settings.Enabled;
            tray.Text = "Screen Dimmer: " + (settings.Enabled ? settings.Dim + "%" : "off");
            settings.Save();

            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        void ShowSettings()
        {
            if (settingsForm == null || settingsForm.IsDisposed)
                settingsForm = new SettingsForm(this, icon);
            settingsForm.Show();
            if (settingsForm.WindowState == FormWindowState.Minimized)
                settingsForm.WindowState = FormWindowState.Normal;
            settingsForm.Activate();
        }

        void ExitApp()
        {
            keepOnTop.Stop();
            hotkeys.Dispose();
            settings.Save();
            tray.Visible = false;
            tray.Dispose();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Dispose();
            overlay.Close();
            overlay.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Native.EnableDpiAwareness();

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\ScreenDimmer_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("Screen Dimmer is already running.\n\nLook for the moon icon in the system tray " +
                                    "(it may be hidden behind the ^ arrow).", "Screen Dimmer",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new DimmerApp());
            }
        }
    }
}
