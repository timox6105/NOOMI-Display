using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopPet
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            try { SetProcessDPIAware(); }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new PetForm());
        }
    }

    public enum PetState
    {
        Idle,
        Walking,
        Running,
        Sleeping,
        Falling,
        Dragging,
        Glitching,
        Eating,
        Dancing,
        Following
    }

    public enum PetMood
    {
        Happy,
        Content,
        Hungry,
        Sleepy,
        Sad
    }

    internal static class Ini
    {
        public static string Get(Dictionary<string, string> data, string key, string fallback)
        {
            string value;
            if (data != null && data.TryGetValue(key, out value) && value != null) return value;
            return fallback;
        }

        public static Dictionary<string, string> Read(string path)
        {
            Dictionary<string, string> result = new Dictionary<string, string>();
            try
            {
                if (!File.Exists(path)) return result;
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    if (line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("//")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    result[key] = val;
                }
            }
            catch { }
            return result;
        }

        public static void Write(string path, Dictionary<string, string> data)
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> pair in data)
                    lines.Add(pair.Key + "=" + pair.Value);
                File.WriteAllLines(path, lines.ToArray());
            }
            catch { }
        }
    }

    internal sealed class PetSettings
    {
        public bool AlwaysOnTop = true;
        public bool FollowCursor = false;
        public bool Sound = true;
        public bool ShowStatus = true;
        public int Opacity = 100;

        public static PetSettings Load(string path)
        {
            PetSettings s = new PetSettings();
            Dictionary<string, string> d = Ini.Read(path);
            bool b;
            int i;
            if (bool.TryParse(Ini.Get(d, "AlwaysOnTop", "true"), out b)) s.AlwaysOnTop = b;
            if (bool.TryParse(Ini.Get(d, "FollowCursor", "false"), out b)) s.FollowCursor = b;
            if (bool.TryParse(Ini.Get(d, "Sound", "true"), out b)) s.Sound = b;
            if (bool.TryParse(Ini.Get(d, "ShowStatus", "true"), out b)) s.ShowStatus = b;
            if (int.TryParse(Ini.Get(d, "Opacity", "100"), out i)) s.Opacity = ClampInt(i, 20, 100);
            return s;
        }

        public void Save(string path)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["AlwaysOnTop"] = AlwaysOnTop.ToString();
            d["FollowCursor"] = FollowCursor.ToString();
            d["Sound"] = Sound.ToString();
            d["ShowStatus"] = ShowStatus.ToString();
            d["Opacity"] = Opacity.ToString(CultureInfo.InvariantCulture);
            Ini.Write(path, d);
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    internal sealed class PetStats
    {
        public float Hunger = 80f;
        public float Happiness = 80f;
        public float Energy = 90f;
        public int Treats = 0;
        public int BornDay = 0;

        public static PetStats Load(string path)
        {
            PetStats s = new PetStats();
            Dictionary<string, string> d = Ini.Read(path);
            s.Hunger = ReadFloat(d, "Hunger", s.Hunger);
            s.Happiness = ReadFloat(d, "Happiness", s.Happiness);
            s.Energy = ReadFloat(d, "Energy", s.Energy);
            int i;
            if (int.TryParse(Ini.Get(d, "Treats", "0"), out i)) s.Treats = Math.Max(0, i);
            if (int.TryParse(Ini.Get(d, "BornDay", "0"), out i)) s.BornDay = i;
            if (s.BornDay == 0) s.BornDay = DateTime.Now.DayOfYear;
            return s;
        }

        public void Save(string path)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["Hunger"] = Hunger.ToString("0.##", CultureInfo.InvariantCulture);
            d["Happiness"] = Happiness.ToString("0.##", CultureInfo.InvariantCulture);
            d["Energy"] = Energy.ToString("0.##", CultureInfo.InvariantCulture);
            d["Treats"] = Treats.ToString(CultureInfo.InvariantCulture);
            d["BornDay"] = BornDay.ToString(CultureInfo.InvariantCulture);
            Ini.Write(path, d);
        }

        private static float ReadFloat(Dictionary<string, string> d, string key, float fallback)
        {
            float value;
            if (float.TryParse(Ini.Get(d, key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return ClampF(value, 0f, 100f);
            return fallback;
        }

        private static float ClampF(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    internal sealed class Particle
    {
        public float X;
        public float Y;
        public float VX;
        public float VY;
        public float Life;
        public float MaxLife;
        public float Size;
        public int Kind; // 0=dust, 1=heart, 2=star, 3=Z
        public Color Color;

        public Particle(float x, float y, float vx, float vy, float life, float size, int kind, Color color)
        {
            X = x; Y = y; VX = vx; VY = vy;
            Life = life; MaxLife = life; Size = size;
            Kind = kind; Color = color;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WINPOINT
    {
        public int X;
        public int Y;
        public WINPOINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WINSIZE
    {
        public int CX;
        public int CY;
        public WINSIZE(int cx, int cy) { CX = cx; CY = cy; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    public class PetForm : Form
    {
        private const int ViewW = 240;
        private const int ViewH = 230;
        private const int FeetY = ViewH - 30;
        private const float Gravity = 0.55f;
        private const float MaxFall = 18f;
        private const double StepMs = 1000.0 / 60.0;

        private const int WS_EX_LAYERED = 0x00080000;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint ULW_ALPHA = 0x00000002;

        private const int WM_HOTKEY = 0x0312;
        private const int WM_MOUSEWHEEL = 0x020A;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const int HOT_TOGGLE = 1;
        private const int HOT_FEED = 2;
        private const int HOT_DANCE = 3;
        private const int HOT_SLEEP = 4;
        private const int HOT_HIDE = 5;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref WINPOINT pptDst,
            ref WINSIZE psize, IntPtr hdcSrc, ref WINPOINT pptSrc, uint crKey,
            ref BLENDFUNCTION blend, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage,
            out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly string appDir;
        private readonly string settingsPath;
        private readonly string statePath;

        private readonly Timer gameTimer;
        private readonly Stopwatch clock;
        private long lastTick;
        private double accumulator;

        private Bitmap frame;
        private Graphics frameGraphics;
        private IntPtr screenDC = IntPtr.Zero;
        private IntPtr memDC = IntPtr.Zero;
        private IntPtr dibHandle = IntPtr.Zero;
        private IntPtr dibBits = IntPtr.Zero;
        private IntPtr oldDib = IntPtr.Zero;
        private bool layeredReady;

        private float posX;
        private float posY;
        private float velX;
        private float velY;

        private PetState state = PetState.Idle;
        private PetMood mood = PetMood.Happy;
        private int stateTimer;
        private int animFrame;
        private int blinkTimer;
        private float lookX;
        private float lookY;
        private float squashX;
        private float squashY;
        private float squashTargetX;
        private float squashTargetY;
        private readonly Random rnd = new Random();

        private bool isDragging;
        private bool suppressClick;
        private Point lastMouseScreen;
        private float dragVX;
        private float dragVY;
        private bool hovering;

        private string speech = "";
        private int speechTimer;
        private float speechAlpha;

        private readonly List<Particle> particles = new List<Particle>();

        private PetSettings settings;
        private PetStats stats;
        private float statSecondAcc;
        private int saveCounter;

        private Screen activeScreen;
        private float groundY;

        private NotifyIcon trayIcon;
        private Icon trayIconObject;
        private IntPtr trayIconHandle = IntPtr.Zero;
        private bool hotkeysRegistered;

        private readonly Font speechFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Font tinyFont = new Font("Segoe UI", 7f, FontStyle.Regular);
        private readonly Font zFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        private readonly StringFormat centerFormat;

        private readonly string[] idlePhrases =
        {
            "Скучно...", "Что делать?", "Я тут.", "Погладь меня!", "Хочу кушать.",
            "Где мой хозяин?", "Пиу!", "Солнышко?", "Топ-топ..."
        };
        private readonly string[] walkPhrases = { "Гуляю!", "Туда-сюда.", "Свежий воздух!" };
        private readonly string[] runPhrases = { "Бегу!", "Ура!", "Я быстрый!", "Догоняй!", "Топ-топ!" };
        private readonly string[] dragPhrases = { "Эй!", "Отпусти!", "Я не игрушка!", "Куда несем?", "Осторожно!" };
        private readonly string[] dropPhrases = { "Ой!", "Ай!", "Мягкая посадка!", "Приземлился." };
        private readonly string[] clickPhrases = { "Хи-хи!", "Привет!", "Чего тебе?", "Я тебя люблю!", "Ой, щекотно!" };
        private readonly string[] sleepPhrases = { "Zzz...", "Сплю...", "Не буди...", "Так тепло..." };
        private readonly string[] hungryPhrases = { "Живот урчит...", "Дай яблоко!", "Покорми меня!" };
        private readonly string[] happyPhrases = { "Я счастлив!", "Спасибо!", "Ура-ура!" };

        public PetForm()
        {
            appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LittleNoomi", "DesktopPet");
            try { Directory.CreateDirectory(appDir); }
            catch { }
            settingsPath = Path.Combine(appDir, "settings.ini");
            statePath = Path.Combine(appDir, "state.ini");
            settings = PetSettings.Load(settingsPath);
            stats = PetStats.Load(statePath);

            centerFormat = new StringFormat();
            centerFormat.Alignment = StringAlignment.Center;
            centerFormat.LineAlignment = StringAlignment.Center;

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = settings.AlwaysOnTop;
            this.StartPosition = FormStartPosition.Manual;
            this.ClientSize = new Size(ViewW, ViewH);
            this.BackColor = Color.Magenta;
            this.Text = "Little Noomi - Desktop Pet";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            frame = new Bitmap(ViewW, ViewH, PixelFormat.Format32bppArgb);
            frameGraphics = Graphics.FromImage(frame);
            frameGraphics.SmoothingMode = SmoothingMode.HighQuality;
            frameGraphics.CompositingMode = CompositingMode.SourceOver;
            frameGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            activeScreen = Screen.PrimaryScreen;
            groundY = FeetY;
            UpdateScreenBounds();
            posX = activeScreen.WorkingArea.Left + (activeScreen.WorkingArea.Width - ViewW) / 2f;
            posY = groundY;
            this.Location = new Point((int)posX, (int)posY);

            gameTimer = new Timer();
            gameTimer.Interval = 15;
            gameTimer.Tick += GameTimerTick;

            clock = Stopwatch.StartNew();
            lastTick = clock.ElapsedMilliseconds;

            this.MouseDown += PetForm_MouseDown;
            this.MouseMove += PetForm_MouseMove;
            this.MouseUp += PetForm_MouseUp;
            this.Click += PetForm_Click;
            this.DoubleClick += PetForm_DoubleClick;
            this.MouseEnter += delegate { hovering = true; };
            this.MouseLeave += delegate { hovering = false; };

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Application.ApplicationExit += OnApplicationExit;

            SetupTray();
            SetState(PetState.Idle, 30 + rnd.Next(60));
            Say("Привет! Я Номи ^_^");
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                screenDC = GetDC(IntPtr.Zero);
                memDC = CreateCompatibleDC(screenDC);
                CreateDibSection();
            }
            catch
            {
                layeredReady = false;
            }
            RegisterGlobalHotkeys();
            RenderFrame();
            Present();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterGlobalHotkeys();
            if (dibHandle != IntPtr.Zero)
            {
                if (oldDib != IntPtr.Zero && memDC != IntPtr.Zero) SelectObject(memDC, oldDib);
                DeleteObject(dibHandle);
                dibHandle = IntPtr.Zero;
                dibBits = IntPtr.Zero;
                oldDib = IntPtr.Zero;
            }
            if (memDC != IntPtr.Zero) { DeleteDC(memDC); memDC = IntPtr.Zero; }
            if (screenDC != IntPtr.Zero) { ReleaseDC(IntPtr.Zero, screenDC); screenDC = IntPtr.Zero; }
            layeredReady = false;
            base.OnHandleDestroyed(e);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            gameTimer.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RenderFrame();
            Present();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveState();
            base.OnFormClosing(e);
        }

        private void SetupTray()
        {
            Bitmap iconBmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (Graphics ig = Graphics.FromImage(iconBmp))
            {
                ig.SmoothingMode = SmoothingMode.HighQuality;
                ig.FillEllipse(Brushes.OrangeRed, 5, 13, 22, 14);
                ig.FillEllipse(Brushes.CornflowerBlue, 7, 4, 18, 18);
                ig.FillEllipse(Brushes.White, 12, 11, 3, 4);
                ig.FillEllipse(Brushes.White, 18, 11, 3, 4);
                ig.FillEllipse(Brushes.Black, 13, 12, 2, 2);
                ig.FillEllipse(Brushes.Black, 19, 12, 2, 2);
            }
            trayIconHandle = iconBmp.GetHicon();
            trayIconObject = Icon.FromHandle(trayIconHandle);

            trayIcon = new NotifyIcon();
            trayIcon.Icon = trayIconObject;
            trayIcon.Text = "Little Noomi - Desktop Pet";
            trayIcon.Visible = true;
            trayIcon.ContextMenuStrip = BuildMenu();
            trayIcon.DoubleClick += delegate { ToggleVisible(); };
            this.ContextMenuStrip = BuildMenu();
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Покормить яблоком", null, delegate { Feed(); });
            menu.Items.Add("Поиграть с Номи", null, delegate { Play(); });
            menu.Items.Add("Погладить", null, delegate { Petting(); });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem follow = new ToolStripMenuItem("Следовать за курсором");
            follow.Checked = settings.FollowCursor;
            follow.Click += delegate
            {
                settings.FollowCursor = !settings.FollowCursor;
                follow.Checked = settings.FollowCursor;
                SaveSettings();
                if (settings.FollowCursor) SetState(PetState.Following, 240);
            };
            menu.Items.Add(follow);

            ToolStripMenuItem top = new ToolStripMenuItem("Всегда поверх окон");
            top.Checked = settings.AlwaysOnTop;
            top.Click += delegate
            {
                settings.AlwaysOnTop = !settings.AlwaysOnTop;
                top.Checked = settings.AlwaysOnTop;
                this.TopMost = settings.AlwaysOnTop;
                SaveSettings();
            };
            menu.Items.Add(top);

            ToolStripMenuItem sound = new ToolStripMenuItem("Звуки");
            sound.Checked = settings.Sound;
            sound.Click += delegate
            {
                settings.Sound = !settings.Sound;
                sound.Checked = settings.Sound;
                SaveSettings();
            };
            menu.Items.Add(sound);

            ToolStripMenuItem showStatus = new ToolStripMenuItem("Показывать статус при наведении");
            showStatus.Checked = settings.ShowStatus;
            showStatus.Click += delegate
            {
                settings.ShowStatus = !settings.ShowStatus;
                showStatus.Checked = settings.ShowStatus;
                SaveSettings();
            };
            menu.Items.Add(showStatus);

            ToolStripMenuItem opacity = new ToolStripMenuItem("Прозрачность");
            int[] levels = { 25, 50, 75, 100 };
            for (int i = 0; i < levels.Length; i++)
            {
                int value = levels[i];
                ToolStripMenuItem item = new ToolStripMenuItem(value + "%");
                item.Checked = settings.Opacity == value;
                item.Click += delegate(object sender, EventArgs ea)
                {
                    settings.Opacity = value;
                    SaveSettings();
                    foreach (ToolStripItem other in opacity.DropDownItems)
                    {
                        ToolStripMenuItem itemOther = other as ToolStripMenuItem;
                        if (itemOther != null) itemOther.Checked = (itemOther == sender);
                    }
                };
                opacity.DropDownItems.Add(item);
            }
            menu.Items.Add(opacity);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add("Уложить спать", null, delegate { SleepNow(); });
            menu.Items.Add("Сбросить статистику", null, delegate { ResetStats(); });
            menu.Items.Add("О программе", null, delegate
            {
                MessageBox.Show("Little Noomi - Desktop Pet\n\nЛКМ — погладить / перетащить\nДвойной клик — поиграть\nКолесо мыши — прозрачность\nПКМ — меню\n\nCtrl+Alt+P — спать\nCtrl+Alt+F — кормить\nCtrl+Alt+D — танцевать\nCtrl+Alt+H — спрятать/показать\n\nУгощений съедено: " + stats.Treats.ToString(CultureInfo.InvariantCulture),
                    "О Номи", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, delegate { ExitApp(); });
            return menu;
        }

        private void RegisterGlobalHotkeys()
        {
            if (hotkeysRegistered || this.Handle == IntPtr.Zero) return;
            try
            {
                bool ok = true;
                ok &= RegisterHotKey(this.Handle, HOT_TOGGLE, MOD_CONTROL | MOD_ALT, 0x50); // P
                ok &= RegisterHotKey(this.Handle, HOT_FEED, MOD_CONTROL | MOD_ALT, 0x46);   // F
                ok &= RegisterHotKey(this.Handle, HOT_DANCE, MOD_CONTROL | MOD_ALT, 0x44);  // D
                ok &= RegisterHotKey(this.Handle, HOT_SLEEP, MOD_CONTROL | MOD_ALT, 0x53);  // S
                ok &= RegisterHotKey(this.Handle, HOT_HIDE, MOD_CONTROL | MOD_ALT, 0x48);   // H
                hotkeysRegistered = ok;
            }
            catch { }
        }

        private void UnregisterGlobalHotkeys()
        {
            if (!hotkeysRegistered || this.Handle == IntPtr.Zero) return;
            try
            {
                UnregisterHotKey(this.Handle, HOT_TOGGLE);
                UnregisterHotKey(this.Handle, HOT_FEED);
                UnregisterHotKey(this.Handle, HOT_DANCE);
                UnregisterHotKey(this.Handle, HOT_SLEEP);
                UnregisterHotKey(this.Handle, HOT_HIDE);
            }
            catch { }
            hotkeysRegistered = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOT_TOGGLE) { if (state == PetState.Sleeping) WakeUp(); else SleepNow(); }
                else if (id == HOT_FEED) Feed();
                else if (id == HOT_DANCE) Play();
                else if (id == HOT_SLEEP) SleepNow();
                else if (id == HOT_HIDE) ToggleVisible();
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_MOUSEWHEEL)
            {
                long raw = m.WParam.ToInt64();
                int delta = (short)((raw >> 16) & 0xFFFF);
                if (delta != 0)
                {
                    settings.Opacity = ClampInt(settings.Opacity + (delta > 0 ? 10 : -10), 20, 100);
                    SaveSettings();
                    Beep(500 + settings.Opacity * 4, 25);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            UpdateScreenBounds();
            ClampPosition();
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            SaveState();
            SaveSettings();
        }

        private void ExitApp()
        {
            SaveState();
            SaveSettings();
            gameTimer.Stop();
            if (frameGraphics != null) { frameGraphics.Dispose(); frameGraphics = null; }
            if (frame != null) { frame.Dispose(); }
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
                trayIcon = null;
            }
            if (trayIconObject != null) trayIconObject.Dispose();
            if (trayIconHandle != IntPtr.Zero) { DestroyIcon(trayIconHandle); trayIconHandle = IntPtr.Zero; }
            Application.Exit();
        }

        private void ToggleVisible()
        {
            this.Visible = !this.Visible;
            if (this.Visible) { UpdateScreenBounds(); ClampPosition(); RenderFrame(); Present(); }
        }

        private void SaveSettings()
        {
            try { settings.Save(settingsPath); }
            catch { }
        }

        private void SaveState()
        {
            try { stats.Save(statePath); }
            catch { }
        }

        private void ResetStats()
        {
            stats.Hunger = 80f;
            stats.Happiness = 80f;
            stats.Energy = 90f;
            stats.Treats = 0;
            stats.BornDay = DateTime.Now.DayOfYear;
            SaveState();
            Say("Свежий старт!");
            SetState(PetState.Dancing, 60);
        }

        private void Feed()
        {
            stats.Hunger = ClampF(stats.Hunger + 25f, 0f, 100f);
            stats.Happiness = ClampF(stats.Happiness + 4f, 0f, 100f);
            stats.Treats++;
            SetState(PetState.Eating, 60);
            Say("Ням-ням! Спасибо!");
            SpawnHearts(8);
            Beep(660, 45);
            SaveState();
        }

        private void Play()
        {
            stats.Happiness = ClampF(stats.Happiness + 18f, 0f, 100f);
            stats.Energy = ClampF(stats.Energy - 6f, 0f, 100f);
            stats.Hunger = ClampF(stats.Hunger - 3f, 0f, 100f);
            SetState(PetState.Dancing, 120);
            Say("Ура! Веселимся!");
            SpawnStars(10);
            Beep(880, 60);
            SaveState();
        }

        private void Petting()
        {
            stats.Happiness = ClampF(stats.Happiness + 6f, 0f, 100f);
            velY = -7f;
            SetState(PetState.Falling, 0);
            Say(GetPhrase(clickPhrases));
            SpawnHearts(4);
            Beep(740, 35);
        }

        private void SleepNow()
        {
            velX = 0f;
            velY = 0f;
            SetState(PetState.Sleeping, 300 + rnd.Next(240));
            Say(GetPhrase(sleepPhrases));
        }

        private void WakeUp()
        {
            SetState(PetState.Idle, 60 + rnd.Next(60));
            Say("Доброе утро!");
            velY = -5f;
            SetState(PetState.Falling, 0);
        }

        private void Beep(int frequency, int duration)
        {
            if (!settings.Sound) return;
            try { Console.Beep(frequency, duration); }
            catch { }
        }

        private void GameTimerTick(object sender, EventArgs e)
        {
            long now = clock.ElapsedMilliseconds;
            long elapsed = now - lastTick;
            lastTick = now;
            if (elapsed < 0) elapsed = 0;
            if (elapsed > 200) elapsed = 200;

            accumulator += elapsed;
            int steps = 0;
            while (accumulator >= StepMs && steps < 6)
            {
                UpdateStep();
                accumulator -= StepMs;
                steps++;
            }

            if (steps > 0)
            {
                RenderFrame();
                Present();
            }
        }

        private void UpdateStep()
        {
            animFrame++;
            UpdateStats();
            UpdateSpeech();
            UpdateParticles();
            UpdateLook();
            if (!isDragging)
            {
                UpdateBrain();
                UpdateMovement();
                UpdatePhysics();
            }
            UpdateScreenBounds();
            ClampPosition();
            UpdateSquash();
            mood = GetMood();
        }

        private void UpdateStats()
        {
            if (state == PetState.Eating) stats.Hunger = ClampF(stats.Hunger + 0.45f, 0f, 100f);
            if (state == PetState.Dancing)
            {
                stats.Happiness = ClampF(stats.Happiness + 0.22f, 0f, 100f);
                stats.Energy = ClampF(stats.Energy - 0.1f, 0f, 100f);
            }
            if (state == PetState.Sleeping) stats.Energy = ClampF(stats.Energy + 0.07f, 0f, 100f);

            statSecondAcc += (float)StepMs;
            if (statSecondAcc >= 1000f)
            {
                statSecondAcc -= 1000f;
                stats.Hunger = ClampF(stats.Hunger - 0.32f, 0f, 100f);
                stats.Happiness = ClampF(stats.Happiness - 0.22f, 0f, 100f);
                if (state != PetState.Sleeping) stats.Energy = ClampF(stats.Energy - 0.14f, 0f, 100f);
            }

            saveCounter++;
            if (saveCounter >= 1800)
            {
                saveCounter = 0;
                SaveState();
            }
        }

        private PetMood GetMood()
        {
            if (stats.Energy < 25f) return PetMood.Sleepy;
            if (stats.Hunger < 25f) return PetMood.Hungry;
            if (stats.Happiness < 30f) return PetMood.Sad;
            if (stats.Happiness > 70f && stats.Hunger > 50f) return PetMood.Happy;
            return PetMood.Content;
        }

        private void UpdateBrain()
        {
            if (state == PetState.Falling || state == PetState.Dragging) return;

            if (stateTimer > 0)
            {
                stateTimer--;
                if (stateTimer > 0) return;
            }

            if (state == PetState.Eating || state == PetState.Dancing ||
                state == PetState.Sleeping || state == PetState.Glitching)
            {
                SetState(PetState.Idle, 30 + rnd.Next(60));
                return;
            }

            DecideNextAction();
        }

        private void DecideNextAction()
        {
            if (stats.Energy < 20f)
            {
                SleepNow();
                return;
            }
            if (stats.Hunger < 20f && rnd.Next(3) != 0)
            {
                velX = (rnd.Next(2) == 0 ? -1f : 1f) * (1f + (float)rnd.NextDouble());
                velY = 0f;
                SetState(PetState.Walking, 60 + rnd.Next(80));
                Say(GetPhrase(hungryPhrases));
                return;
            }
            if (stats.Happiness < 25f && rnd.Next(3) == 0)
            {
                velX = 0f;
                SetState(PetState.Glitching, 30 + rnd.Next(40));
                Say("Нужно поиграть...");
                return;
            }

            if (settings.FollowCursor && rnd.Next(100) < 65)
            {
                SetState(PetState.Following, 120 + rnd.Next(180));
                if (rnd.Next(4) == 0) Say("Иду за тобой!");
                return;
            }

            int roll = rnd.Next(100);
            if (roll < 26)
            {
                velX = (rnd.Next(2) == 0 ? -1f : 1f) * (0.8f + (float)rnd.NextDouble() * 1.2f);
                velY = 0f;
                SetState(PetState.Walking, 80 + rnd.Next(130));
                if (rnd.Next(4) == 0) Say(GetPhrase(walkPhrases));
            }
            else if (roll < 50)
            {
                velX = (rnd.Next(2) == 0 ? -1f : 1f) * (3f + (float)rnd.NextDouble() * 2.5f);
                velY = 0f;
                SetState(PetState.Running, 50 + rnd.Next(110));
                if (rnd.Next(3) == 0) Say(GetPhrase(runPhrases));
            }
            else if (roll < 66)
            {
                velX = (rnd.Next(2) == 0 ? -1f : 1f) * (1f + (float)rnd.NextDouble() * 2f);
                velY = -11f - (float)rnd.NextDouble() * 5f;
                squashTargetX = -0.15f;
                squashTargetY = 0.22f;
                SetState(PetState.Falling, 0);
                Say("Прыг!");
            }
            else if (roll < 80)
            {
                velX *= 0.5f;
                SetState(PetState.Idle, 60 + rnd.Next(140));
                if (rnd.Next(4) == 0) Say(GetPhrase(idlePhrases));
            }
            else if (roll < 91)
            {
                velX = 0f;
                SetState(PetState.Sleeping, 180 + rnd.Next(260));
                if (rnd.Next(2) == 0) Say(GetPhrase(sleepPhrases));
            }
            else
            {
                velX = 0f;
                if (rnd.Next(2) == 0)
                {
                    SetState(PetState.Dancing, 60 + rnd.Next(80));
                    Say("Та-да!");
                    SpawnStars(5);
                }
                else
                {
                    SetState(PetState.Glitching, 30 + rnd.Next(40));
                    Say("ERROR 404");
                }
            }
        }

        private void SetState(PetState next, int ticks)
        {
            state = next;
            stateTimer = ticks;
        }

        private void UpdateMovement()
        {
            if (state == PetState.Walking || state == PetState.Running)
            {
                posX += velX;
                if (state == PetState.Running && OnGround() && rnd.Next(70) == 0)
                {
                    velY = -8f - (float)rnd.NextDouble() * 3f;
                }
            }
            else if (state == PetState.Following)
            {
                float target = Cursor.Position.X - ViewW / 2f;
                float diff = target - posX;
                velX += diff * 0.008f;
                velX = ClampF(velX, -6.5f, 6.5f);
                velX *= 0.92f;
                posX += velX;
                if (OnGround() && Math.Abs(diff) > 90f && rnd.Next(26) == 0)
                    velY = -8.5f;
            }
            else if (state == PetState.Glitching)
            {
                posX += RandomRange(-4f, 4f);
                posY += RandomRange(-3f, 3f);
            }
            else if (state == PetState.Dancing)
            {
                posX += (float)Math.Sin(animFrame * 0.6f) * 0.7f;
                if (OnGround() && rnd.Next(24) == 0) velY = -6f;
            }
            else
            {
                if (OnGround())
                {
                    velX *= 0.86f;
                    if (Math.Abs(velX) < 0.04f) velX = 0f;
                }
            }
        }

        private bool OnGround()
        {
            return posY >= groundY - 0.5f;
        }

        private void UpdatePhysics()
        {
            UpdateScreenBounds();
            if (state == PetState.Dragging) return;

            if (posY < groundY - 0.2f || velY < 0f)
            {
                velY += Gravity;
                if (velY > MaxFall) velY = MaxFall;
                posY += velY;
                if (state != PetState.Falling) SetState(PetState.Falling, 0);

                if (posY >= groundY)
                {
                    float impact = velY;
                    posY = groundY;
                    velY = 0f;
                    squashTargetX = ClampF(impact * 0.02f, 0.05f, 0.32f);
                    squashTargetY = -ClampF(impact * 0.022f, 0.06f, 0.34f);
                    SpawnDust(4 + (int)(impact / 3f));
                    SetState(PetState.Idle, 30 + rnd.Next(90));
                    if (impact > 9f) Say(GetPhrase(dropPhrases));
                }
            }
            else
            {
                posY = groundY;
                if (velY > 0f) velY = 0f;
                if (state == PetState.Falling) SetState(PetState.Idle, 30);
            }
        }

        private void UpdateScreenBounds()
        {
            Rectangle probe = new Rectangle((int)(posX + ViewW / 2f), (int)(posY + ViewH / 2f), 1, 1);
            Screen screen = Screen.FromRectangle(probe);
            if (screen == null) screen = Screen.PrimaryScreen;
            if (screen == null) return;
            activeScreen = screen;
            groundY = (float)(screen.WorkingArea.Bottom - ViewH);
        }

        private void ClampPosition()
        {
            if (activeScreen == null) return;
            Rectangle work = activeScreen.WorkingArea;
            float left = (float)work.Left;
            float right = (float)work.Right - ViewW;
            float top = (float)work.Top;
            float bottom = (float)work.Bottom - ViewH;
            if (right < left) right = left;
            if (bottom < top) bottom = top;

            if (posX < left) { posX = left; velX = Math.Abs(velX) * 0.6f; }
            if (posX > right) { posX = right; velX = -Math.Abs(velX) * 0.6f; }
            if (posY < top) { posY = top; velY = Math.Abs(velY) * 0.4f; }
            if (posY > bottom) { posY = bottom; velY = 0f; }
            if (state == PetState.Falling && OnGround()) SetState(PetState.Idle, 30);
        }

        private void UpdateSquash()
        {
            squashX += (squashTargetX - squashX) * 0.22f;
            squashY += (squashTargetY - squashY) * 0.22f;
            squashTargetX *= 0.86f;
            squashTargetY *= 0.86f;
            if (Math.Abs(squashX) < 0.001f) squashX = 0f;
            if (Math.Abs(squashY) < 0.001f) squashY = 0f;
        }

        private void UpdateLook()
        {
            Point mouse = PointToClient(Cursor.Position);
            float tx = ClampF((mouse.X - ViewW / 2f) / 45f, -1f, 1f) * 3f;
            float ty = ClampF((mouse.Y - (FeetY - 70)) / 45f, -1f, 1f) * 2f;
            lookX += (tx - lookX) * 0.18f;
            lookY += (ty - lookY) * 0.18f;

            if (blinkTimer > 0) blinkTimer--;
            else if (rnd.Next(260) == 0) blinkTimer = 5;
        }

        private void UpdateSpeech()
        {
            if (speechTimer > 0)
            {
                speechTimer--;
                if (speechTimer == 0) speech = "";
            }
            float target = speech.Length > 0 ? 1f : 0f;
            speechAlpha += (target - speechAlpha) * 0.18f;
        }

        private void Say(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            speech = text;
            speechTimer = 120;
        }

        private string GetPhrase(string[] phrases)
        {
            if (phrases == null || phrases.Length == 0) return "";
            return phrases[rnd.Next(phrases.Length)];
        }

        private void SpawnDust(int count)
        {
            for (int i = 0; i < count; i++)
            {
                particles.Add(new Particle(
                    ViewW / 2f + RandomRange(-18f, 18f),
                    FeetY - 1f,
                    RandomRange(-1.6f, 1.6f),
                    RandomRange(-2.2f, -0.4f),
                    20f + rnd.Next(14),
                    3f + (float)rnd.NextDouble() * 3f,
                    0,
                    Color.FromArgb(170, 190, 190, 190)));
            }
        }

        private void SpawnHearts(int count)
        {
            for (int i = 0; i < count; i++)
            {
                particles.Add(new Particle(
                    ViewW / 2f + RandomRange(-20f, 20f),
                    FeetY - 70f + RandomRange(-8f, 8f),
                    RandomRange(-0.8f, 0.8f),
                    RandomRange(-2.2f, -1.1f),
                    45f + rnd.Next(25),
                    6f + (float)rnd.NextDouble() * 4f,
                    1,
                    Color.FromArgb(255, 255, 90, 130)));
            }
        }

        private void SpawnStars(int count)
        {
            for (int i = 0; i < count; i++)
            {
                particles.Add(new Particle(
                    ViewW / 2f + RandomRange(-28f, 28f),
                    FeetY - 55f + RandomRange(-12f, 12f),
                    RandomRange(-1.4f, 1.4f),
                    RandomRange(-2.4f, -0.8f),
                    40f + rnd.Next(30),
                    4f + (float)rnd.NextDouble() * 4f,
                    2,
                    Color.FromArgb(255, 255, 210, 60)));
            }
        }

        private void SpawnZ()
        {
            particles.Add(new Particle(
                ViewW / 2f + 20f + RandomRange(-4f, 4f),
                FeetY - 100f,
                RandomRange(0.15f, 0.6f),
                RandomRange(-1.1f, -0.6f),
                55f + rnd.Next(20),
                10f + (float)rnd.NextDouble() * 5f,
                3,
                Color.FromArgb(210, 210, 225, 255)));
        }

        private void UpdateParticles()
        {
            if (state == PetState.Sleeping && rnd.Next(20) == 0) SpawnZ();
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Life--;
                if (p.Life <= 0) { particles.RemoveAt(i); continue; }
                p.X += p.VX;
                p.Y += p.VY;
                p.VY += p.Kind == 0 ? 0.09f : 0.015f;
                p.VX *= 0.985f;
            }
        }

        private void DrawParticles(Graphics g, bool front)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                bool isFront = p.Kind != 0;
                if (isFront != front) continue;
                float alpha = p.Life / p.MaxLife;
                Color c = Color.FromArgb((int)(p.Color.A * alpha), p.Color.R, p.Color.G, p.Color.B);
                if (p.Kind == 0)
                {
                    using (SolidBrush brush = new SolidBrush(c))
                        g.FillEllipse(brush, p.X, p.Y, p.Size, p.Size * 0.6f);
                }
                else if (p.Kind == 1)
                {
                    DrawHeart(g, p.X, p.Y, p.Size, c);
                }
                else if (p.Kind == 2)
                {
                    DrawStar(g, p.X, p.Y, p.Size, c);
                }
                else
                {
                    using (SolidBrush brush = new SolidBrush(c))
                        g.DrawString("Z", zFont, brush, p.X, p.Y);
                }
            }
        }

        private void DrawHeart(Graphics g, float x, float y, float size, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                float w = size;
                float h = size * 0.9f;
                path.AddBezier(x + w / 2f, y + h, x - w * 0.4f, y + h * 0.55f, x, y, x + w / 2f, y + h * 0.28f);
                path.AddBezier(x + w / 2f, y + h * 0.28f, x + w, y, x + w * 1.4f, y + h * 0.55f, x + w / 2f, y + h);
                path.CloseFigure();
                using (SolidBrush brush = new SolidBrush(color))
                    g.FillPath(brush, path);
            }
        }

        private void DrawStar(Graphics g, float x, float y, float size, Color color)
        {
            PointF[] points = new PointF[10];
            float cx = x + size / 2f;
            float cy = y + size / 2f;
            for (int i = 0; i < 10; i++)
            {
                double angle = -Math.PI / 2 + i * Math.PI / 5;
                float radius = (i % 2 == 0) ? size / 2f : size / 5f;
                points[i] = new PointF((float)(cx + Math.Cos(angle) * radius), (float)(cy + Math.Sin(angle) * radius));
            }
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPolygon(brush, points);
        }

        private void RenderFrame()
        {
            if (frameGraphics == null) return;
            frameGraphics.Clear(Color.Transparent);
            DrawShadow(frameGraphics);
            DrawParticles(frameGraphics, false);
            DrawPet(frameGraphics);
            DrawParticles(frameGraphics, true);
            if (speechAlpha > 0.01f && speech.Length > 0) DrawSpeech(frameGraphics);
            if (settings.ShowStatus && hovering) DrawStatus(frameGraphics);
            if (state == PetState.Glitching) DrawGlitch(frameGraphics);
        }

        private void DrawShadow(Graphics g)
        {
            float height = Math.Max(0f, groundY - posY);
            float scale = ClampF(1f - height / 140f, 0.35f, 1f);
            int alpha = (int)(80f * scale);
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
            {
                g.FillEllipse(brush, ViewW / 2f - 30f * scale, FeetY - 2f, 60f * scale, 11f * scale);
            }
        }

        private void DrawPet(Graphics g)
        {
            int cx = ViewW / 2;
            float sx = 1f + squashX;
            float sy = 1f + squashY;

            GraphicsState savedState = g.Save();
            g.TranslateTransform(cx, FeetY);
            g.ScaleTransform(sx, sy);
            g.TranslateTransform(-cx, -FeetY);

            Color shirtBase = GetShirtColor();
            Color hatBase = Color.FromArgb(235, 60, 70);
            Color pantsBase = Color.FromArgb(55, 58, 72);
            Color skinBase = Color.FromArgb(255, 221, 184);

            bool moving = state == PetState.Walking || state == PetState.Running;
            float freq = state == PetState.Running ? 0.48f : 0.26f;
            int legLift = moving ? (int)(Math.Abs(Math.Sin(animFrame * freq)) * 7f) : 0;
            int armSwing = moving ? (int)(Math.Sin(animFrame * freq) * 16f) : 0;
            if (state == PetState.Sleeping) armSwing = 12;
            if (state == PetState.Dancing) armSwing = (int)(Math.Sin(animFrame * 0.7f) * 26f);

            using (SolidBrush pants = new SolidBrush(pantsBase))
            {
                RoundFill(g, cx - 17, FeetY - 27 - legLift, 12, 27 + legLift, 4, pants, Pens.Black);
                RoundFill(g, cx + 5, FeetY - 27 + legLift / 2, 12, 27 - legLift / 2, 4, pants, Pens.Black);
            }

            RectangleF bodyRect = new RectangleF(cx - 20f, FeetY - 66f, 40f, 44f);
            using (LinearGradientBrush shirt = new LinearGradientBrush(bodyRect,
                       Lighten(shirtBase, 45), Darken(shirtBase, 35), LinearGradientMode.Vertical))
            using (GraphicsPath bodyPath = RoundRectPath(bodyRect, 10f))
            {
                g.FillPath(shirt, bodyPath);
                g.DrawPath(Pens.Black, bodyPath);
            }

            using (Pen limbPen = new Pen(Color.Black, 3f))
            using (Pen sleevePen = new Pen(shirtBase, 5f))
            {
                limbPen.StartCap = LineCap.Round;
                limbPen.EndCap = LineCap.Round;
                sleevePen.StartCap = LineCap.Round;
                sleevePen.EndCap = LineCap.Round;
                g.DrawLine(limbPen, cx - 18, FeetY - 56, cx - 31, FeetY - 30 + armSwing);
                g.DrawLine(limbPen, cx + 18, FeetY - 56, cx + 31, FeetY - 30 - armSwing);
                g.DrawLine(sleevePen, cx - 18, FeetY - 56, cx - 24, FeetY - 44);
                g.DrawLine(sleevePen, cx + 18, FeetY - 56, cx + 24, FeetY - 44);
            }

            int headTop = FeetY - 106;
            RectangleF headRect = new RectangleF(cx - 22f, headTop, 44f, 42f);
            using (LinearGradientBrush skin = new LinearGradientBrush(headRect,
                       Lighten(skinBase, 30), skinBase, LinearGradientMode.Vertical))
            {
                g.FillEllipse(skin, headRect);
                g.DrawEllipse(Pens.Black, headRect);
            }

            RectangleF hatRect = new RectangleF(cx - 24f, headTop - 5f, 48f, 42f);
            using (LinearGradientBrush hat = new LinearGradientBrush(hatRect,
                       Lighten(hatBase, 45), hatBase, LinearGradientMode.Vertical))
            {
                g.FillPie(hat, hatRect.X, hatRect.Y, hatRect.Width, hatRect.Height, 180f, 180f);
                g.DrawArc(Pens.Black, hatRect.X, hatRect.Y, hatRect.Width, hatRect.Height, 180f, 180f);
                g.FillRectangle(hat, cx + 3f, headTop + 12f, 28f, 5f);
                g.DrawRectangle(Pens.Black, cx + 3f, headTop + 12f, 28f, 5f);
            }

            DrawFace(g, cx, headTop);

            if (stats.Happiness > 88f && state != PetState.Sleeping)
            {
                DrawStar(g, cx + 24f, headTop - 12f, 9f, Color.Gold);
            }

            g.Restore(savedState);
        }

        private Color GetShirtColor()
        {
            if (mood == PetMood.Hungry) return Color.FromArgb(220, 130, 70);
            if (mood == PetMood.Sleepy) return Color.FromArgb(90, 110, 165);
            if (mood == PetMood.Sad) return Color.FromArgb(120, 125, 135);
            if (mood == PetMood.Happy) return Color.FromArgb(40, 170, 250);
            return Color.FromArgb(30, 145, 210);
        }

        private void DrawFace(Graphics g, int cx, int headTop)
        {
            using (Pen black = new Pen(Color.Black, 2f))
            using (Pen red = new Pen(Color.FromArgb(220, 40, 50), 2f))
            {
                black.StartCap = LineCap.Round;
                black.EndCap = LineCap.Round;

                if (state == PetState.Glitching)
                {
                    g.DrawLine(red, cx - 15, headTop + 13, cx - 6, headTop + 22);
                    g.DrawLine(red, cx - 6, headTop + 13, cx - 15, headTop + 22);
                    g.DrawLine(red, cx + 6, headTop + 13, cx + 15, headTop + 22);
                    g.DrawLine(red, cx + 15, headTop + 13, cx + 6, headTop + 22);
                }
                else if (state == PetState.Sleeping || blinkTimer > 2)
                {
                    g.DrawArc(black, cx - 15, headTop + 11, 11, 8, 0, 180);
                    g.DrawArc(black, cx + 4, headTop + 11, 11, 8, 0, 180);
                }
                else if (state == PetState.Falling)
                {
                    g.FillEllipse(Brushes.White, cx - 17, headTop + 11, 12, 12);
                    g.FillEllipse(Brushes.Black, cx - 13 + lookX, headTop + 14 + lookY, 5, 5);
                    g.FillEllipse(Brushes.White, cx + 5, headTop + 11, 12, 12);
                    g.FillEllipse(Brushes.Black, cx + 9 + lookX, headTop + 14 + lookY, 5, 5);
                }
                else
                {
                    g.FillEllipse(Brushes.White, cx - 16, headTop + 11, 12, 13);
                    g.FillEllipse(Brushes.White, cx + 4, headTop + 11, 12, 13);
                    g.FillEllipse(Brushes.Black, cx - 12 + lookX, headTop + 14 + lookY, 5, 7);
                    g.FillEllipse(Brushes.Black, cx + 8 + lookX, headTop + 14 + lookY, 5, 7);
                    g.FillEllipse(Brushes.White, cx - 11 + lookX, headTop + 15 + lookY, 2, 2);
                    g.FillEllipse(Brushes.White, cx + 9 + lookX, headTop + 15 + lookY, 2, 2);
                }

                if (mood == PetMood.Sad || mood == PetMood.Hungry)
                {
                    g.DrawArc(black, cx - 10, headTop + 31, 20, 12, 200, 140);
                }
                else if (state == PetState.Falling || state == PetState.Running)
                {
                    g.FillEllipse(Brushes.Black, cx - 4, headTop + 29, 8, 8);
                }
                else
                {
                    g.DrawArc(black, cx - 9, headTop + 27, 18, 11, 15, 150);
                }

                if (mood == PetMood.Sleepy && state != PetState.Sleeping)
                {
                    g.DrawLine(black, cx - 14, headTop + 7, cx - 6, headTop + 9);
                    g.DrawLine(black, cx + 6, headTop + 9, cx + 14, headTop + 7);
                }
            }
        }

        private void DrawSpeech(Graphics g)
        {
            int alpha = (int)(255f * speechAlpha);
            if (alpha < 4) return;

            float maxWidth = ViewW - 40f;
            SizeF measured = g.MeasureString(speech, speechFont, (int)maxWidth, centerFormat);
            float boxW = Math.Min(ViewW - 20f, measured.Width + 24f);
            float boxH = Math.Max(30f, measured.Height + 16f);
            float boxX = (ViewW - boxW) / 2f;
            float boxY = 6f;

            using (GraphicsPath path = RoundRectPath(new RectangleF(boxX + 2f, boxY + 3f, boxW, boxH), 9f))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(alpha / 3, 0, 0, 0)))
            {
                g.FillPath(shadow, path);
            }

            using (GraphicsPath path = RoundRectPath(new RectangleF(boxX, boxY, boxW, boxH), 9f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
            using (Pen border = new Pen(Color.FromArgb(alpha, 90, 100, 115), 1.5f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            PointF[] tail =
            {
                new PointF(ViewW / 2f - 7f, boxY + boxH - 1f),
                new PointF(ViewW / 2f + 7f, boxY + boxH - 1f),
                new PointF(ViewW / 2f, boxY + boxH + 10f)
            };
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
            using (Pen border = new Pen(Color.FromArgb(alpha, 90, 100, 115), 1.5f))
            {
                g.FillPolygon(fill, tail);
                g.DrawLine(border, tail[0], tail[2]);
                g.DrawLine(border, tail[1], tail[2]);
            }

            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(alpha, 35, 40, 50)))
            {
                g.DrawString(speech, speechFont, textBrush, new RectangleF(boxX + 8f, boxY + 5f, boxW - 16f, boxH - 10f), centerFormat);
            }
        }

        private void DrawStatus(Graphics g)
        {
            float x = 8f;
            float y = 10f;
            float w = 72f;
            float h = 7f;
            DrawBar(g, x, y, w, h, stats.Hunger, Color.FromArgb(255, 160, 90), "ЕДА");
            DrawBar(g, x, y + 16f, w, h, stats.Happiness, Color.FromArgb(255, 105, 160), "РАДОСТЬ");
            DrawBar(g, x, y + 32f, w, h, stats.Energy, Color.FromArgb(110, 190, 255), "СОН");
        }

        private void DrawBar(Graphics g, float x, float y, float w, float h, float value, Color color, string label)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 30, 30, 35)))
            using (SolidBrush fg = new SolidBrush(color))
            using (Pen border = new Pen(Color.FromArgb(170, 255, 255, 255), 1f))
            {
                g.FillRectangle(bg, x, y, w, h);
                g.FillRectangle(fg, x + 1f, y + 1f, (w - 2f) * ClampF(value / 100f, 0f, 1f), h - 2f);
                g.DrawRectangle(border, x, y, w, h);
            }
            g.DrawString(label, tinyFont, Brushes.White, x + w + 4f, y - 3f);
        }

        private void DrawGlitch(Graphics g)
        {
            using (SolidBrush red = new SolidBrush(Color.FromArgb(45, 255, 40, 60)))
            using (SolidBrush cyan = new SolidBrush(Color.FromArgb(45, 40, 230, 255)))
            {
                int y1 = FeetY - 100 + rnd.Next(50);
                int y2 = FeetY - 100 + rnd.Next(50);
                g.FillRectangle(red, ViewW / 2f - 30f, y1, 60f, 3f);
                g.FillRectangle(cyan, ViewW / 2f - 34f, y2, 64f, 2f);
            }
        }

        private void CreateDibSection()
        {
            layeredReady = false;
            if (screenDC == IntPtr.Zero || memDC == IntPtr.Zero) return;
            BITMAPINFOHEADER header = new BITMAPINFOHEADER();
            header.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            header.biWidth = ViewW;
            header.biHeight = -ViewH;
            header.biPlanes = 1;
            header.biBitCount = 32;
            header.biCompression = 0;
            BITMAPINFO info = new BITMAPINFO();
            info.bmiHeader = header;
            IntPtr bits;
            dibHandle = CreateDIBSection(memDC, ref info, 0, out bits, IntPtr.Zero, 0);
            if (dibHandle == IntPtr.Zero) return;
            dibBits = bits;
            oldDib = SelectObject(memDC, dibHandle);
            layeredReady = true;
        }

        private void CopyFrameToDib()
        {
            if (frame == null || dibBits == IntPtr.Zero) return;
            BitmapData data = frame.LockBits(new Rectangle(0, 0, ViewW, ViewH),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = ViewW * 4;
                byte[] row = new byte[rowBytes];
                for (int y = 0; y < ViewH; y++)
                {
                    IntPtr src = IntPtr.Add(data.Scan0, y * data.Stride);
                    IntPtr dst = IntPtr.Add(dibBits, y * rowBytes);
                    Marshal.Copy(src, row, 0, rowBytes);
                    Marshal.Copy(row, 0, dst, rowBytes);
                }
            }
            finally
            {
                frame.UnlockBits(data);
            }
        }

        private void Present()
        {
            if (!layeredReady || this.Handle == IntPtr.Zero || !this.Visible) return;
            try
            {
                CopyFrameToDib();

                WINPOINT destination = new WINPOINT((int)posX, (int)posY);
                WINSIZE size = new WINSIZE(ViewW, ViewH);
                WINPOINT source = new WINPOINT(0, 0);
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = (byte)(settings.Opacity * 255 / 100);
                blend.AlphaFormat = AC_SRC_ALPHA;

                UpdateLayeredWindow(this.Handle, screenDC, ref destination, ref size,
                    memDC, ref source, 0, ref blend, ULW_ALPHA);
            }
            catch { }
        }

        private void PetForm_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            isDragging = true;
            suppressClick = false;
            lastMouseScreen = Cursor.Position;
            dragVX = 0f;
            dragVY = 0f;
            this.Capture = true;
            SetState(PetState.Dragging, 0);
            Say(GetPhrase(dragPhrases));
        }

        private void PetForm_MouseMove(object sender, MouseEventArgs e)
        {
            if (!isDragging) { hovering = true; return; }
            Point screen = Cursor.Position;
            float dx = screen.X - lastMouseScreen.X;
            float dy = screen.Y - lastMouseScreen.Y;
            lastMouseScreen = screen;

            posX += dx;
            posY += dy;
            dragVX = dragVX * 0.65f + dx * 0.35f;
            dragVY = dragVY * 0.65f + dy * 0.35f;

            if (Math.Abs(dx) + Math.Abs(dy) > 1f) suppressClick = true;
        }

        private void PetForm_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            isDragging = false;
            this.Capture = false;
            velX = ClampF(dragVX * 0.75f, -14f, 14f);
            velY = ClampF(dragVY * 0.75f, -18f, 18f);
            SetState(PetState.Falling, 0);
            Say(GetPhrase(dropPhrases));
        }

        private void PetForm_Click(object sender, EventArgs e)
        {
            if (suppressClick)
            {
                suppressClick = false;
                return;
            }
            Petting();
        }

        private void PetForm_DoubleClick(object sender, EventArgs e)
        {
            suppressClick = true;
            Play();
        }

        private static GraphicsPath RoundRectPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
            path.AddArc(rect.X, rect.Y, r, r, 180f, 90f);
            path.AddArc(rect.Right - r, rect.Y, r, r, 270f, 90f);
            path.AddArc(rect.Right - r, rect.Bottom - r, r, r, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - r, r, r, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static void RoundFill(Graphics g, float x, float y, float w, float h, float radius, Brush brush, Pen pen)
        {
            using (GraphicsPath path = RoundRectPath(new RectangleF(x, y, w, h), radius))
            {
                g.FillPath(brush, path);
                if (pen != null) g.DrawPath(pen, path);
            }
        }

        private static Color Lighten(Color c, int amount)
        {
            return Color.FromArgb(Math.Min(255, c.R + amount), Math.Min(255, c.G + amount), Math.Min(255, c.B + amount));
        }

        private static Color Darken(Color c, int amount)
        {
            return Color.FromArgb(Math.Max(0, c.R - amount), Math.Max(0, c.G - amount), Math.Max(0, c.B - amount));
        }

        private static float ClampF(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private float RandomRange(float min, float max)
        {
            return min + (float)rnd.NextDouble() * (max - min);
        }
    }
}
