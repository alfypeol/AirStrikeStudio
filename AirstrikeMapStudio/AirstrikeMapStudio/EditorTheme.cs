using System;
using System.Collections.Concurrent;
using System.Drawing;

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
    }
}
