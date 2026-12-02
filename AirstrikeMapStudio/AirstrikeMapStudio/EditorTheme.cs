using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Centralized, cached GDI font provider for AirStrike Map Studio.
    /// Sharing immutable <see cref="Font"/> instances prevents Win32 HFONT handle leaks
    /// when dialogs, inspectors, and tabs are opened and closed repeatedly.
    /// </summary>
    public static class EditorTheme
    {
        private readonly struct FontKey : IEquatable<FontKey>
        {
            public readonly string Family;
            public readonly int SizeHundredths;
            public readonly FontStyle Style;

            public FontKey(string family, float size, FontStyle style)
            {
                Family = family ?? "Segoe UI";
                SizeHundredths = (int)Math.Round(size * 100f);
                Style = style;
            }

            public bool Equals(FontKey other) =>
                SizeHundredths == other.SizeHundredths
                && Style == other.Style
                && string.Equals(Family, other.Family, StringComparison.OrdinalIgnoreCase);

            public override bool Equals(object obj) => obj is FontKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = StringComparer.OrdinalIgnoreCase.GetHashCode(Family);
                    h = (h * 397) ^ SizeHundredths;
                    h = (h * 397) ^ (int)Style;
                    return h;
                }
            }
        }

        private static readonly ConcurrentDictionary<FontKey, Font> FontCache = new ConcurrentDictionary<FontKey, Font>();

        /// <summary>
        /// Returns a process-lifetime cached <see cref="Font"/> instance.
        /// Callers must NOT dispose fonts returned by this method.
        /// </summary>
        public static Font Font(string family, float size, FontStyle style = FontStyle.Regular)
        {
            var key = new FontKey(family, size, style);
            return FontCache.GetOrAdd(key, k => new Font(k.Family, k.SizeHundredths / 100f, k.Style));
        }

        /// <summary>
        /// Returns a cached bold/italic/etc. variant of <paramref name="prototype"/>.
        /// </summary>
        public static Font Font(Font prototype, FontStyle style)
        {
            if (prototype == null) return Font("Segoe UI", 9f, style);
            return Font(prototype.FontFamily.Name, prototype.Size, style);
        }

        // Common UI presets
        public static Font UiTiny => Font("Segoe UI", 7.5f);
        public static Font UiSmall => Font("Segoe UI", 8f);
        public static Font UiSmallBold => Font("Segoe UI", 8f, FontStyle.Bold);
        public static Font UiCaption => Font("Segoe UI", 8.5f);
        public static Font UiCaptionBold => Font("Segoe UI", 8.5f, FontStyle.Bold);
        public static Font UiRegular => Font("Segoe UI", 9f);
        public static Font UiBold => Font("Segoe UI", 9f, FontStyle.Bold);
        public static Font UiMedium => Font("Segoe UI", 9.5f);
        public static Font UiMediumBold => Font("Segoe UI", 9.5f, FontStyle.Bold);
        public static Font UiSubhead => Font("Segoe UI", 10f);
        public static Font UiSubheadBold => Font("Segoe UI", 10f, FontStyle.Bold);
        public static Font UiHeading => Font("Segoe UI", 12f, FontStyle.Bold);

        // Common monospace presets
        public static Font MonoSmall => Font("Consolas", 8.5f);
        public static Font MonoRegular => Font("Consolas", 9f);
        public static Font MonoMedium => Font("Consolas", 9.5f);
        public static Font MonoCode => Font("Consolas", 10f);

        /// <summary>Number of unique cached fonts (useful for diagnostics and tests).</summary>
        public static int CachedFontCount => FontCache.Count;

        /// <summary>Tracks the active workspace theme so secondary dialogs inherit Dark Mode automatically.</summary>
        public static bool IsDarkMode { get; set; }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        /// <summary>
        /// Sets the Windows 10/11 native dark title bar attribute on <paramref name="form"/>.
        /// Safely no-ops on older Windows versions or if DWM is unavailable.
        /// </summary>
        public static void ApplyDarkTitleBar(Form form, bool dark)
        {
            if (form == null || form.IsDisposed) return;

            void ApplyNow()
            {
                if (form.IsDisposed || !form.IsHandleCreated) return;
                try
                {
                    int useDark = dark ? 1 : 0;
                    if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                        DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
                catch
                {
                    // Ignore on unsupported OS / non-DWM environments.
                }
            }

            if (form.IsHandleCreated)
            {
                ApplyNow();
            }
            else
            {
                EventHandler onCreated = null;
                onCreated = (s, e) =>
                {
                    form.HandleCreated -= onCreated;
                    ApplyNow();
                };
                form.HandleCreated += onCreated;
            }
        }

        private static readonly ConditionalWeakTable<TabControl, DarkTabPainter> TabPainters = new ConditionalWeakTable<TabControl, DarkTabPainter>();
        private static readonly ConditionalWeakTable<Button, object> ButtonPaintHooks = new ConditionalWeakTable<Button, object>();
        private static readonly ConditionalWeakTable<ListView, object> ListViewDrawHooks = new ConditionalWeakTable<ListView, object>();

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public bool fErase;
            public RECT rcPaint;
            public bool fRestore;
            public bool fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        /// <summary>
        /// Subclasses a WinForms <see cref="TabControl"/> so its tab strip and borders paint in Dark Mode
        /// instead of bright white system chrome, while preserving classic rendering in Light Mode.
        /// </summary>
        public static void ApplyDarkTabControl(TabControl tabControl, bool dark)
        {
            if (tabControl == null || tabControl.IsDisposed) return;
            var painter = TabPainters.GetValue(tabControl, tc => new DarkTabPainter(tc));
            painter.Enabled = dark;
            tabControl.Invalidate();
        }

        /// <summary>
        /// Owner-draws <see cref="ListView"/> column headers in Dark Mode so they match the dark slate theme
        /// instead of rendering a bright white system header strip, while reverting to native drawing in Light Mode.
        /// </summary>
        public static void ApplyDarkListView(ListView lv, bool dark)
        {
            if (lv == null || lv.IsDisposed) return;

            if (!ListViewDrawHooks.TryGetValue(lv, out _))
            {
                ListViewDrawHooks.Add(lv, new object());
                lv.DrawColumnHeader += (s, e) =>
                {
                    if (!IsDarkMode)
                    {
                        e.DrawDefault = true;
                        return;
                    }
                    using (var bg = new SolidBrush(Color.FromArgb(30, 41, 59)))
                    using (var pen = new Pen(Color.FromArgb(51, 65, 85)))
                    {
                        e.Graphics.FillRectangle(bg, e.Bounds);
                        e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                        e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + 2, e.Bounds.Right - 1, e.Bounds.Bottom - 3);
                    }
                    var textRect = new Rectangle(e.Bounds.X + 5, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
                    TextRenderer.DrawText(
                        e.Graphics,
                        e.Header?.Text ?? "",
                        lv.Font,
                        textRect,
                        Color.FromArgb(203, 213, 225),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                };
                lv.DrawItem += (s, e) => { e.DrawDefault = true; };
                lv.DrawSubItem += (s, e) => { e.DrawDefault = true; };
            }

            lv.OwnerDraw = dark;
            lv.BackColor = dark ? Color.FromArgb(15, 23, 42) : SystemColors.Window;
            lv.ForeColor = dark ? Color.FromArgb(226, 232, 240) : SystemColors.WindowText;
            lv.Invalidate();
        }

        /// <summary>
        /// Ensures disabled <see cref="Button"/> controls remain legible in Dark Mode instead of
        /// rendering low-contrast gray-on-dark-slate text.
        /// </summary>
        public static void AttachDarkButtonPaint(Button btn)
        {
            if (btn == null || btn.IsDisposed) return;
            if (ButtonPaintHooks.TryGetValue(btn, out _)) return;
            ButtonPaintHooks.Add(btn, new object());
            btn.Paint += (s, e) =>
            {
                if (!IsDarkMode || btn.Enabled) return;
                var rect = btn.ClientRectangle;
                using (var bg = new SolidBrush(Color.FromArgb(24, 33, 47)))
                using (var pen = new Pen(Color.FromArgb(51, 65, 85)))
                {
                    e.Graphics.FillRectangle(bg, rect);
                    e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, rect.Width - 1), Math.Max(0, rect.Height - 1));
                }
                TextRenderer.DrawText(
                    e.Graphics,
                    btn.Text,
                    btn.Font,
                    rect,
                    Color.FromArgb(148, 163, 184),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
        }

        private sealed class DarkTabPainter : NativeWindow
        {
            private const int WM_PAINT = 0x000F;
            private const int WM_ERASEBKGND = 0x0014;
            private readonly TabControl tc;
            public bool Enabled;

            public DarkTabPainter(TabControl tabControl)
            {
                tc = tabControl;
                tc.HandleCreated += (s, e) => AssignIfNeeded();
                tc.HandleDestroyed += (s, e) => ReleaseHandle();
                tc.Disposed += (s, e) => ReleaseHandle();
                AssignIfNeeded();
            }

            private void AssignIfNeeded()
            {
                if (!tc.IsDisposed && tc.IsHandleCreated && Handle == IntPtr.Zero)
                    AssignHandle(tc.Handle);
            }

            protected override void WndProc(ref Message m)
            {
                if (!Enabled || !IsDarkMode || tc.IsDisposed)
                {
                    base.WndProc(ref m);
                    return;
                }

                if (m.Msg == WM_ERASEBKGND)
                {
                    m.Result = (IntPtr)1;
                    return;
                }

                if (m.Msg == WM_PAINT)
                {
                    IntPtr hdc = BeginPaint(tc.Handle, out PAINTSTRUCT ps);
                    try
                    {
                        using (var g = Graphics.FromHdc(hdc))
                        {
                            PaintDarkTabs(g);
                        }
                    }
                    finally
                    {
                        EndPaint(tc.Handle, ref ps);
                    }
                    return;
                }

                base.WndProc(ref m);
            }

            private void PaintDarkTabs(Graphics g)
            {
                Color bgStrip = Color.FromArgb(24, 30, 41);
                Color bgTab = Color.FromArgb(30, 41, 59);
                Color bgSelected = Color.FromArgb(51, 65, 85);
                Color border = Color.FromArgb(71, 85, 105);
                Color accent = Color.FromArgb(56, 189, 248);
                Color fgNormal = Color.FromArgb(148, 163, 184);
                Color fgSelected = Color.FromArgb(248, 250, 252);

                using (var stripBrush = new SolidBrush(bgStrip))
                using (var tabBrush = new SolidBrush(bgTab))
                using (var selBrush = new SolidBrush(bgSelected))
                using (var accentBrush = new SolidBrush(accent))
                using (var borderPen = new Pen(border))
                {
                    g.FillRectangle(stripBrush, tc.ClientRectangle);

                    // Subtle dark border around the tab page content area
                    if (tc.TabCount > 0)
                    {
                        Rectangle disp = tc.DisplayRectangle;
                        Rectangle frame = new Rectangle(
                            Math.Max(0, disp.Left - 1),
                            Math.Max(0, disp.Top - 1),
                            Math.Min(tc.Width - 1, disp.Width + 1),
                            Math.Min(tc.Height - 1, disp.Height + 1));
                        g.DrawRectangle(borderPen, frame);
                    }

                    for (int i = 0; i < tc.TabCount; i++)
                    {
                        Rectangle r = tc.GetTabRect(i);
                        bool selected = (i == tc.SelectedIndex);
                        Rectangle fillRect = new Rectangle(r.X, r.Y, Math.Max(1, r.Width - 1), r.Height);

                        g.FillRectangle(selected ? selBrush : tabBrush, fillRect);
                        g.DrawRectangle(borderPen, fillRect.X, fillRect.Y, Math.Max(0, fillRect.Width - 1), Math.Max(0, fillRect.Height - 1));

                        if (selected)
                        {
                            g.FillRectangle(accentBrush, fillRect.X + 1, fillRect.Y + 1, Math.Max(0, fillRect.Width - 2), 2);
                        }

                        TextRenderer.DrawText(
                            g,
                            tc.TabPages[i].Text,
                            tc.Font,
                            fillRect,
                            selected ? fgSelected : fgNormal,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    }
                }
            }
        }

        /// <summary>
        /// Applies the workspace's Dark Mode palette to a secondary dialog when <see cref="IsDarkMode"/> is enabled.
        /// Preserves custom-colored code editors (RichTextBox) and leaves Light Mode untouched.
        /// </summary>
        public static void ApplyToDialog(Form form)
        {
            if (form == null || !IsDarkMode) return;
            ApplyDarkTitleBar(form, true);

            Color bgForm = Color.FromArgb(24, 30, 41);
            Color bgSurface = Color.FromArgb(30, 41, 59);
            Color bgInput = Color.FromArgb(15, 23, 42);
            Color bgButton = Color.FromArgb(51, 65, 85);
            Color fgPrimary = Color.FromArgb(226, 232, 240);
            Color borderCol = Color.FromArgb(71, 85, 105);

            form.BackColor = bgForm;
            form.ForeColor = fgPrimary;

            Action<Control> walk = null;
            walk = ctrl =>
            {
                if (ctrl == null || ctrl is RichTextBox) return;

                if (ctrl is TabControl tc)
                {
                    ApplyDarkTabControl(tc, true);
                }
                else if (ctrl is ComboBox cb)
                {
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = bgInput;
                    cb.ForeColor = fgPrimary;
                }
                else if (ctrl is ListView lv)
                {
                    ApplyDarkListView(lv, true);
                }
                else if (ctrl is TextBox || ctrl is ListBox || ctrl is TreeView || ctrl is NumericUpDown)
                {
                    ctrl.BackColor = bgInput;
                    ctrl.ForeColor = fgPrimary;
                }
                else if (ctrl is Button btn)
                {
                    // Preserve intentional accent buttons (e.g., green Compile / red Delete)
                    bool isDefaultBg = btn.UseVisualStyleBackColor
                        || btn.BackColor == SystemColors.Control
                        || btn.BackColor == Color.Empty
                        || (btn.BackColor.R > 215 && btn.BackColor.G > 215 && btn.BackColor.B > 215);
                    if (isDefaultBg)
                    {
                        btn.BackColor = bgButton;
                        btn.ForeColor = fgPrimary;
                    }
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.FlatAppearance.BorderColor = borderCol;
                    AttachDarkButtonPaint(btn);
                }
                else if (ctrl is ToolStrip ts)
                {
                    ts.BackColor = bgSurface;
                    ts.ForeColor = fgPrimary;
                }
                else if (ctrl is GroupBox || ctrl is TabPage || ctrl is Panel || ctrl is FlowLayoutPanel || ctrl is TableLayoutPanel || ctrl is SplitContainer)
                {
                    // Keep intentionally dark/custom panels (like code editor gutters) untouched
                    if (ctrl.BackColor.R > 120 && ctrl.BackColor.G > 120 && ctrl.BackColor.B > 120
                        || ctrl.BackColor == SystemColors.Control
                        || ctrl.BackColor == SystemColors.Window
                        || ctrl.BackColor == Color.Transparent)
                    {
                        ctrl.BackColor = ctrl is GroupBox ? bgSurface : bgForm;
                    }
                    ctrl.ForeColor = fgPrimary;
                }
                else if (ctrl is Label || ctrl is CheckBox || ctrl is RadioButton)
                {
                    if (ctrl.ForeColor == SystemColors.ControlText || (ctrl.ForeColor.R < 90 && ctrl.ForeColor.G < 90 && ctrl.ForeColor.B < 90))
                        ctrl.ForeColor = fgPrimary;
                }

                foreach (Control child in ctrl.Controls)
                    walk(child);
            };

            foreach (Control child in form.Controls)
                walk(child);
        }
    }
}
