using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public enum ScriptSyntaxMode
    {
        None = 0,
        CSource = 1,
        Assembly = 2
    }

    /// <summary>
    /// Visual Studio–style code editor surface: RichTextBox paired with a synchronized
    /// double-buffered Line Number Gutter and flicker-free debounced syntax highlighting.
    /// </summary>
    public sealed class ScriptCodeEditor : Panel
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref POINT lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const int WM_SETREDRAW = 0x000B;
        private const int EM_GETLINECOUNT = 0x00BA;
        private const int EM_GETSCROLLPOS = 0x04DD;
        private const int EM_SETSCROLLPOS = 0x04DE;

        // VS Dark Palette
        public static readonly Color VsEditorBg = Color.FromArgb(30, 30, 30);
        public static readonly Color VsEditorFg = Color.FromArgb(212, 212, 212);
        public static readonly Color VsGutterBg = Color.FromArgb(37, 37, 38);
        public static readonly Color VsGutterBorder = Color.FromArgb(51, 51, 55);
        public static readonly Color VsGutterNum = Color.FromArgb(133, 133, 133);
        public static readonly Color VsGutterActive = Color.FromArgb(230, 230, 230);

        private static readonly Color ColKeyword = Color.FromArgb(86, 156, 214);      // VS Blue
        private static readonly Color ColControl = Color.FromArgb(197, 134, 192);     // VS Purple (if/else/while/return)
        private static readonly Color ColBuiltin = Color.FromArgb(220, 220, 170);     // VS Yellow (API functions)
        private static readonly Color ColString = Color.FromArgb(206, 145, 120);      // VS Orange/Salmon
        private static readonly Color ColComment = Color.FromArgb(106, 153, 85);      // VS Green
        private static readonly Color ColNumber = Color.FromArgb(181, 206, 168);      // VS Mint
        private static readonly Color ColVar = Color.FromArgb(156, 220, 254);         // VS Light Cyan (self, v0, r0)
        private static readonly Color ColLabel = Color.FromArgb(78, 201, 176);        // VS Teal (routine r0 / L123:)
        private static readonly Color ColErrorLineBg = Color.FromArgb(76, 28, 32);    // Soft dark red error band
        private static readonly Color ColErrorGutterBg = Color.FromArgb(148, 36, 42); // Gutter error badge background
        private static readonly Color ColErrorGutterFg = Color.White;

        private static readonly Regex CTokenRegex = new Regex(
            @"(?<comment>//[^\r\n]*)" +
            @"|(?<string>""(?:\\.|[^""\\\r\n])*"")" +
            @"|(?<control>\b(?:if|else|while|for|switch|case|default|break|continue|return|latent)\b)" +
            @"|(?<keyword>\b(?:routine|entry|slots|globals|functions|const|var|float|vec|cash|data|init|main|damaged|touched|callback)\b)" +
            @"|(?<label>\br[0-9]+\b)" +
            @"|(?<var>\b(?:self|player|camera|frametime|g_map_pos|p_action|p_weapon|p_lives|p_speedfactor|cb_msg|cb_parm1|v[0-9]+)\b)" +
            @"|(?<number>\b(?:0x[0-9a-fA-F]+|-?[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)\b)" +
            @"|(?<call>\b[A-Za-z_][A-Za-z0-9_]*(?=\s*\())",
            RegexOptions.Compiled);

        private static readonly Regex AsmTokenRegex = new Regex(
            @"(?<comment>;[^\r\n]*)" +
            @"|(?<string>""(?:\\.|[^""\\\r\n])*"")" +
            @"|(?<label>\bL[0-9]+:|\bL[0-9]+\b)" +
            @"|(?<builtin>@[A-Za-z_][A-Za-z0-9_]*)" +
            @"|(?<var>\$[A-Za-z_][A-Za-z0-9_]*|\b(?:r[0-9]+|v[0-9]+|s[0-9]+)\b)" +
            @"|(?<keyword>\b(?:RET|MOV|LOAD|STORE|ADD|SUB|MUL|DIV|AND|OR|XOR|NOT|NEG|EQ|NE|LT|LE|GT|GE|JMP|JZ|JNZ|CALL|PUSHF|POPF|NOP)(?:\.[0-9a-fA-F]{4})?\b)" +
            @"|(?<number>\b(?:0x[0-9a-fA-F]+|-?[0-9]+(?:\.[0-9]+)?f?)\b)",
            RegexOptions.Compiled);

        private sealed class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        public RichTextBox Editor { get; }
        public ScriptSyntaxMode SyntaxMode { get; set; }
        public bool IsHighlighting { get; private set; }
        public Func<bool> SuppressEnterAutoIndent { get; set; }
        public int ErrorLine { get; private set; }
        public string ErrorMessage { get; private set; } = "";
        public int LineCount => Editor.IsHandleCreated
            ? Math.Max(1, (int)SendMessage(Editor.Handle, EM_GETLINECOUNT, IntPtr.Zero, IntPtr.Zero))
            : 1;

        private readonly DoubleBufferedPanel gutter;
        private readonly Timer highlightTimer;
        private float baseFontSize = 10f;
        private int lastTextLength;
        private bool pendingFullHighlight;
        private int lastErrorLine;

        public ScriptCodeEditor(ScriptSyntaxMode mode, bool readOnly = false)
        {
            SyntaxMode = mode;
            Dock = DockStyle.Fill;
            BackColor = VsEditorBg;

            gutter = new DoubleBufferedPanel
            {
                Dock = DockStyle.Left,
                Width = 52,
                BackColor = VsGutterBg,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            gutter.Paint += Gutter_Paint;

            Editor = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                WordWrap = false,
                AcceptsTab = true,
                DetectUrls = false,
                HideSelection = false,
                ReadOnly = readOnly,
                ScrollBars = RichTextBoxScrollBars.Both,
                BorderStyle = BorderStyle.None,
                Font = EditorTheme.Font("Consolas", baseFontSize),
                BackColor = VsEditorBg,
                ForeColor = VsEditorFg,
            };

            highlightTimer = new Timer { Interval = 120 };
            highlightTimer.Tick += (s, e) =>
            {
                highlightTimer.Stop();
                if (pendingFullHighlight)
                {
                    pendingFullHighlight = false;
                    ApplyFullRtfHighlightPreservingState();
                }
                else
                {
                    HighlightCurrentLine();
                }
            };

            // Scrolling ONLY repaints the double-buffered line-number gutter;
            // never mutate RichTextBox selection/colors during scroll (prevents blank-screen flicker).
            Editor.VScroll += (s, e) => gutter.Invalidate();
            Editor.Resize += (s, e) => gutter.Invalidate();
            Editor.SelectionChanged += (s, e) => gutter.Invalidate();
            Editor.FontChanged += (s, e) => gutter.Invalidate();
            Editor.TextChanged += (s, e) =>
            {
                gutter.Invalidate();
                if (IsHighlighting || SyntaxMode == ScriptSyntaxMode.None) return;
                if (ErrorLine > 0) ClearErrorLine(repaintRange: false);
                int curLen = Editor.TextLength;
                int delta = Math.Abs(curLen - lastTextLength);
                lastTextLength = curLen;
                if (delta > 4) pendingFullHighlight = true;
                highlightTimer.Stop();
                highlightTimer.Start();
            };

            // Smart Visual Studio Auto-Indent on Enter & Smart Outdent on '}'
            Editor.KeyDown += (s, e) =>
            {
                if (Editor.ReadOnly || SyntaxMode != ScriptSyntaxMode.CSource) return;
                if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt && !e.Shift)
                {
                    if (SuppressEnterAutoIndent != null && SuppressEnterAutoIndent()) return;
                    int caret = Editor.SelectionStart;
                    int lineIdx = Editor.GetLineFromCharIndex(caret);
                    int lineStart = Editor.GetFirstCharIndexFromLine(lineIdx);
                    if (lineStart >= 0 && caret >= lineStart)
                    {
                        string text = Editor.Text;
                        string beforeCaret = text.Substring(lineStart, caret - lineStart);
                        int indentLen = 0;
                        while (indentLen < beforeCaret.Length && (beforeCaret[indentLen] == ' ' || beforeCaret[indentLen] == '\t'))
                            indentLen++;
                        string indent = beforeCaret.Substring(0, indentLen);
                        if (beforeCaret.TrimEnd().EndsWith("{"))
                            indent += "    ";
                        Editor.SelectedText = "\n" + indent;
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                }
            };

            Editor.KeyPress += (s, e) =>
            {
                if (Editor.ReadOnly || SyntaxMode != ScriptSyntaxMode.CSource) return;
                if (e.KeyChar == '}' && Editor.SelectionLength == 0)
                {
                    int caret = Editor.SelectionStart;
                    int lineIdx = Editor.GetLineFromCharIndex(caret);
                    int lineStart = Editor.GetFirstCharIndexFromLine(lineIdx);
                    if (lineStart >= 0 && caret - lineStart >= 4)
                    {
                        string beforeCaret = Editor.Text.Substring(lineStart, caret - lineStart);
                        if (beforeCaret.Trim().Length == 0 && beforeCaret.EndsWith("    "))
                        {
                            Editor.Select(caret - 4, 4);
                            Editor.SelectedText = "}";
                            e.Handled = true;
                        }
                    }
                }
            };

            Controls.Add(Editor);
            Controls.Add(gutter);

            Disposed += (s, e) =>
            {
                highlightTimer.Dispose();
            };
        }

        public void MarkRestoredFromPlainText()
        {
            highlightTimer.Stop();
            pendingFullHighlight = false;
            lastTextLength = Editor.TextLength;
            ApplyFullRtfHighlightPreservingState();
        }

        public void SetTextAndHighlight(string text)
        {
            highlightTimer.Stop();
            pendingFullHighlight = false;
            ErrorLine = 0;
            lastErrorLine = 0;
            ErrorMessage = "";

            string normalized = (text ?? "").Replace("\r\n", "\n");
            IsHighlighting = true;
            try
            {
                if (SyntaxMode != ScriptSyntaxMode.None && normalized.Length <= 200000)
                {
                    Editor.Rtf = BuildHighlightedRtf(normalized, SyntaxMode, baseFontSize, 0);
                }
                else
                {
                    Editor.Text = normalized;
                }
                lastTextLength = Editor.TextLength;
                Editor.Select(0, 0);
                Editor.ScrollToCaret();
            }
            catch (Exception logEx)
            {
                AppLog.Warn(logEx);
                Editor.Text = normalized;
                lastTextLength = Editor.TextLength;
            }
            finally
            {
                IsHighlighting = false;
            }
            gutter.Invalidate();
        }

        public void SetErrorLine(int oneBasedLine, string message = "")
        {
            int prev = ErrorLine;
            ErrorLine = Math.Max(0, oneBasedLine);
            ErrorMessage = message ?? "";
            lastErrorLine = ErrorLine;
            if (prev > 0 && prev != ErrorLine)
                HighlightSingleLine(prev - 1);
            if (ErrorLine > 0)
            {
                JumpToLine(ErrorLine);
                HighlightSingleLine(ErrorLine - 1);
            }
            gutter.Invalidate();
        }

        public void ClearErrorLine(bool repaintRange = true)
        {
            int prev = ErrorLine > 0 ? ErrorLine : lastErrorLine;
            if (prev <= 0 && string.IsNullOrEmpty(ErrorMessage)) return;
            ErrorLine = 0;
            lastErrorLine = 0;
            ErrorMessage = "";
            if (repaintRange && prev > 0 && Editor.Visible)
                HighlightSingleLine(prev - 1);
            gutter.Invalidate();
        }

        public void ZoomIn() => SetFontSize(Math.Min(22f, baseFontSize + 1f));
        public void ZoomOut() => SetFontSize(Math.Max(7.5f, baseFontSize - 1f));
        public void ResetZoom() => SetFontSize(10f);

        private void SetFontSize(float size)
        {
            if (Math.Abs(size - baseFontSize) < 0.01f) return;
            baseFontSize = size;
            Editor.Font = EditorTheme.Font("Consolas", baseFontSize);
            gutter.Width = Math.Max(46, (int)(baseFontSize * 5.2f));
            ApplyFullRtfHighlightPreservingState();
            gutter.Invalidate();
        }

        public bool ToggleWordWrap()
        {
            Editor.WordWrap = !Editor.WordWrap;
            gutter.Invalidate();
            return Editor.WordWrap;
        }

        public void JumpToLine(int oneBasedLine)
        {
            int lineIdx = Math.Max(0, oneBasedLine - 1);
            int charIdx = Editor.GetFirstCharIndexFromLine(lineIdx);
            if (charIdx < 0 && Editor.Lines.Length > 0)
                charIdx = Editor.GetFirstCharIndexFromLine(Editor.Lines.Length - 1);
            if (charIdx < 0) return;

            int lineLen = (lineIdx >= 0 && lineIdx < Editor.Lines.Length) ? Editor.Lines[lineIdx].Length : 0;
            Editor.SelectionStart = charIdx;
            Editor.SelectionLength = lineLen;
            Editor.ScrollToCaret();
            Editor.Focus();
            gutter.Invalidate();
        }

        public void HighlightCurrentLine()
        {
            if (SyntaxMode == ScriptSyntaxMode.None || Editor.IsDisposed || !Editor.IsHandleCreated)
                return;
            int line = Editor.GetLineFromCharIndex(Editor.SelectionStart);
            HighlightSingleLine(line);
        }

        private void HighlightSingleLine(int zeroBasedLine)
        {
            if (SyntaxMode == ScriptSyntaxMode.None || Editor.IsDisposed || !Editor.IsHandleCreated)
                return;
            if (zeroBasedLine < 0) return;
            int lineStart = Editor.GetFirstCharIndexFromLine(zeroBasedLine);
            if (lineStart < 0) return;
            int nextLineStart = Editor.GetFirstCharIndexFromLine(zeroBasedLine + 1);
            int lineEnd = nextLineStart >= 0 ? nextLineStart : Editor.TextLength;
            if (lineEnd > lineStart)
                HighlightRange(lineStart, lineEnd - lineStart);
        }

        public void HighlightVisibleRange()
        {
            // Full document is already highlighted via atomic RTF on load/edit;
            // only repaint gutter so tab switches and scrolling never flicker.
            gutter.Invalidate();
        }

        public void ApplySyntaxHighlighting()
        {
            ApplyFullRtfHighlightPreservingState();
        }

        private void ApplyFullRtfHighlightPreservingState()
        {
            if (SyntaxMode == ScriptSyntaxMode.None || Editor.IsDisposed || !Editor.IsHandleCreated)
                return;
            string fullText = Editor.Text;
            if (string.IsNullOrEmpty(fullText) || fullText.Length > 200000) return;

            IsHighlighting = true;
            int savedStart = Editor.SelectionStart;
            int savedLength = Editor.SelectionLength;
            POINT scrollPos = new POINT();

            SendMessage(Editor.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            SendMessage(Editor.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            try
            {
                Editor.Rtf = BuildHighlightedRtf(fullText, SyntaxMode, baseFontSize, ErrorLine);
                lastTextLength = Editor.TextLength;
                int safeStart = Math.Max(0, Math.Min(Editor.TextLength, savedStart));
                int safeLen = Math.Max(0, Math.Min(Editor.TextLength - safeStart, savedLength));
                Editor.Select(safeStart, safeLen);
                SendMessage(Editor.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            }
            catch (Exception logEx)
            {
                AppLog.Warn(logEx);
            }
            finally
            {
                SendMessage(Editor.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                Editor.Invalidate();
                gutter.Invalidate();
                IsHighlighting = false;
            }
        }

        private static string BuildHighlightedRtf(string text, ScriptSyntaxMode mode, float fontSizePt, int errorLine)
        {
            int halfPts = Math.Max(12, (int)Math.Round(fontSizePt * 2f));
            var sb = new System.Text.StringBuilder(text.Length * 2 + 256);
            sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fnil\fcharset0 Consolas;}}");
            sb.Append(@"{\colortbl;");
            AppendRtfColor(sb, VsEditorFg);       // \cf1
            AppendRtfColor(sb, ColComment);       // \cf2
            AppendRtfColor(sb, ColString);        // \cf3
            AppendRtfColor(sb, ColControl);       // \cf4
            AppendRtfColor(sb, ColKeyword);       // \cf5
            AppendRtfColor(sb, ColLabel);         // \cf6
            AppendRtfColor(sb, ColBuiltin);       // \cf7
            AppendRtfColor(sb, ColVar);           // \cf8
            AppendRtfColor(sb, ColNumber);        // \cf9
            AppendRtfColor(sb, VsEditorBg);       // \highlight10
            AppendRtfColor(sb, ColErrorLineBg);   // \highlight11
            sb.Append(@"}");
            sb.Append(@"\viewkind4\uc1\pard\f0\fs").Append(halfPts).Append(@"\cf1 ");

            Regex rx = mode == ScriptSyntaxMode.CSource ? CTokenRegex : AsmTokenRegex;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int lineIdx = 0; lineIdx < lines.Length; lineIdx++)
            {
                bool isErr = errorLine > 0 && (lineIdx + 1) == errorLine;
                if (isErr) sb.Append(@"\highlight11 ");

                string line = lines[lineIdx];
                int pos = 0;
                foreach (Match m in rx.Matches(line))
                {
                    int colorIdx = 1;
                    if (m.Groups["comment"].Success) colorIdx = 2;
                    else if (m.Groups["string"].Success) colorIdx = 3;
                    else if (m.Groups["control"].Success) colorIdx = 4;
                    else if (m.Groups["keyword"].Success) colorIdx = 5;
                    else if (m.Groups["label"].Success) colorIdx = 6;
                    else if (m.Groups["builtin"].Success || m.Groups["call"].Success) colorIdx = 7;
                    else if (m.Groups["var"].Success) colorIdx = 8;
                    else if (m.Groups["number"].Success) colorIdx = 9;
                    else continue;

                    if (m.Index > pos)
                    {
                        sb.Append(@"\cf1 ");
                        AppendRtfEscaped(sb, line, pos, m.Index - pos);
                    }
                    sb.Append(@"\cf").Append(colorIdx).Append(' ');
                    AppendRtfEscaped(sb, line, m.Index, m.Length);
                    pos = m.Index + m.Length;
                }

                if (pos < line.Length)
                {
                    sb.Append(@"\cf1 ");
                    AppendRtfEscaped(sb, line, pos, line.Length - pos);
                }

                if (isErr) sb.Append(@"\highlight0 ");
                if (lineIdx + 1 < lines.Length)
                    sb.Append(@"\par" + "\n");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendRtfColor(System.Text.StringBuilder sb, Color c)
        {
            sb.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
        }

        private static void AppendRtfEscaped(System.Text.StringBuilder sb, string s, int start, int length)
        {
            int end = start + length;
            for (int i = start; i < end; i++)
            {
                char ch = s[i];
                if (ch == '\\' || ch == '{' || ch == '}')
                {
                    sb.Append('\\').Append(ch);
                }
                else if (ch > 127)
                {
                    sb.Append(@"\u").Append(unchecked((short)ch)).Append('?');
                }
                else if (ch != '\r')
                {
                    sb.Append(ch);
                }
            }
        }

        private void HighlightRange(int rangeStart, int rangeLength)
        {
            if (SyntaxMode == ScriptSyntaxMode.None || Editor.IsDisposed || !Editor.IsHandleCreated)
                return;

            string fullText = Editor.Text;
            if (string.IsNullOrEmpty(fullText)) return;
            if (rangeStart < 0) rangeStart = 0;
            if (rangeStart >= fullText.Length) return;
            if (rangeStart + rangeLength > fullText.Length) rangeLength = fullText.Length - rangeStart;
            if (rangeLength <= 0) return;

            string slice = (rangeStart == 0 && rangeLength == fullText.Length)
                ? fullText
                : fullText.Substring(rangeStart, rangeLength);

            IsHighlighting = true;
            int savedStart = Editor.SelectionStart;
            int savedLength = Editor.SelectionLength;
            POINT scrollPos = new POINT();

            SendMessage(Editor.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            SendMessage(Editor.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref scrollPos);

            try
            {
                Editor.Select(rangeStart, rangeLength);
                Editor.SelectionColor = VsEditorFg;
                Editor.SelectionBackColor = VsEditorBg;

                Regex rx = SyntaxMode == ScriptSyntaxMode.CSource ? CTokenRegex : AsmTokenRegex;
                foreach (Match m in rx.Matches(slice))
                {
                    Color col = VsEditorFg;
                    if (m.Groups["comment"].Success) col = ColComment;
                    else if (m.Groups["string"].Success) col = ColString;
                    else if (m.Groups["control"].Success) col = ColControl;
                    else if (m.Groups["keyword"].Success) col = ColKeyword;
                    else if (m.Groups["label"].Success) col = ColLabel;
                    else if (m.Groups["builtin"].Success || m.Groups["call"].Success) col = ColBuiltin;
                    else if (m.Groups["var"].Success) col = ColVar;
                    else if (m.Groups["number"].Success) col = ColNumber;
                    else continue;

                    Editor.Select(rangeStart + m.Index, m.Length);
                    Editor.SelectionColor = col;
                }

                if (ErrorLine > 0)
                {
                    int errStart = Editor.GetFirstCharIndexFromLine(ErrorLine - 1);
                    if (errStart >= 0)
                    {
                        int nextStart = Editor.GetFirstCharIndexFromLine(ErrorLine);
                        int errEnd = nextStart >= 0 ? nextStart : fullText.Length;
                        int errLen = Math.Max(0, errEnd - errStart);
                        if (errLen > 0 && errStart < rangeStart + rangeLength && errEnd > rangeStart)
                        {
                            Editor.Select(errStart, errLen);
                            Editor.SelectionBackColor = ColErrorLineBg;
                        }
                    }
                }

                Editor.Select(savedStart, savedLength);
                Editor.SelectionColor = VsEditorFg;
                Editor.SelectionBackColor = VsEditorBg;
                SendMessage(Editor.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            }
            catch (Exception logEx)
            {
                AppLog.Warn(logEx);
            }
            finally
            {
                SendMessage(Editor.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                Editor.Invalidate();
                gutter.Invalidate();
                IsHighlighting = false;
            }
        }

        private void Gutter_Paint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(VsGutterBg);
            using (var borderPen = new Pen(VsGutterBorder))
                e.Graphics.DrawLine(borderPen, gutter.Width - 1, 0, gutter.Width - 1, gutter.Height);

            if (Editor.IsDisposed || !Editor.IsHandleCreated) return;

            int firstChar = Editor.GetCharIndexFromPosition(new Point(0, 0));
            int firstLine = Editor.GetLineFromCharIndex(firstChar);
            int activeLine = Editor.GetLineFromCharIndex(Editor.SelectionStart);
            int totalLines = LineCount;

            using (var normalBrush = new SolidBrush(VsGutterNum))
            using (var activeBrush = new SolidBrush(VsGutterActive))
            using (var activeBg = new SolidBrush(Color.FromArgb(46, 46, 50)))
            using (var errorBg = new SolidBrush(ColErrorGutterBg))
            using (var errorFg = new SolidBrush(ColErrorGutterFg))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far })
            {
                float lineH = Editor.Font.GetHeight(e.Graphics);
                for (int line = firstLine; line < totalLines; line++)
                {
                    int charIdx = Editor.GetFirstCharIndexFromLine(line);
                    if (charIdx < 0) break;
                    Point pos = Editor.GetPositionFromCharIndex(charIdx);
                    if (pos.Y > gutter.Height) break;

                    bool isError = ErrorLine > 0 && (line + 1) == ErrorLine;
                    if (isError)
                        e.Graphics.FillRectangle(errorBg, 0, pos.Y, gutter.Width - 1, lineH + 1);
                    else if (line == activeLine)
                        e.Graphics.FillRectangle(activeBg, 0, pos.Y, gutter.Width - 1, lineH + 1);

                    e.Graphics.DrawString(
                        (line + 1).ToString(),
                        Editor.Font,
                        isError ? errorFg : (line == activeLine ? activeBrush : normalBrush),
                        new RectangleF(0, pos.Y, gutter.Width - 7, lineH + 2),
                        sf);
                }
            }
        }
    }

    /// <summary>
    /// Pure helper utilities for Script Studio IDE navigation and live API call-tip hints.
    /// </summary>
    public static class ScriptEditorHints
    {
        private static readonly Regex CSourceRoutineRegex =
            new Regex(@"^\s*routine\s+([A-Za-z_][A-Za-z0-9_]*)(?:\s*/\*\s*([^*]+?)\s*\*/)?", RegexOptions.Compiled);
        private static readonly Regex AsmEntryRegex =
            new Regex(@"^\s*\.entry\s+[A-Za-z@]?(\d+)\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
        private static readonly Regex AsmLabelRegex =
            new Regex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*:", RegexOptions.Compiled);

        /// <summary>
        /// Extracts navigable routine or assembly label entries as (displayLabel, oneBasedLine).
        /// </summary>
        public static List<Tuple<string, int>> ParseRoutines(string text, bool isAsm)
        {
            var results = new List<Tuple<string, int>>();
            if (string.IsNullOrEmpty(text)) return results;

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            if (!isAsm)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var m = CSourceRoutineRegex.Match(lines[i]);
                    if (!m.Success) continue;
                    string name = m.Groups[1].Value;
                    string role = m.Groups[2].Success ? " [" + m.Groups[2].Value.Trim() + "]" : "";
                    results.Add(Tuple.Create(name + role + "  (Ln " + (i + 1) + ")", i + 1));
                }
                return results;
            }

            var entryRoles = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++)
            {
                var em = AsmEntryRegex.Match(lines[i]);
                if (!em.Success) continue;
                if (int.TryParse(em.Groups[1].Value, out int slot) && slot >= 0 && slot < ScrFile.RoleNames.Length)
                {
                    string lbl = em.Groups[2].Value;
                    if (!entryRoles.ContainsKey(lbl))
                        entryRoles[lbl] = ScrFile.RoleNames[slot];
                }
            }

            for (int i = 0; i < lines.Length; i++)
            {
                var lm = AsmLabelRegex.Match(lines[i]);
                if (!lm.Success) continue;
                string lbl = lm.Groups[1].Value;
                string role = entryRoles.TryGetValue(lbl, out string r) ? " [" + r + "]" : "";
                results.Add(Tuple.Create(lbl + role + "  (Ln " + (i + 1) + ")", i + 1));
            }
            return results;
        }

        /// <summary>
        /// Finds the enclosing function call around <paramref name="caretPos"/> (e.g. inside
        /// <c>create("item", |self.f5)</c>) and returns the 0-based active parameter index.
        /// If not inside a call's parentheses, falls back to the identifier under the caret
        /// with <paramref name="activeParamIndex"/> = -1.
        /// </summary>
        public static bool TryFindCallOrSymbol(string text, int caretPos, out string symbol, out int activeParamIndex)
        {
            symbol = "";
            activeParamIndex = -1;
            if (string.IsNullOrEmpty(text)) return false;

            int pos = Math.Max(0, Math.Min(text.Length, caretPos));
            int lineStart = text.LastIndexOf('\n', Math.Max(0, pos - 1)) + 1;

            // 1. Scan left-to-right on the current line to track open calls, nested parens, and quoted strings accurately.
            var callStack = new Stack<Tuple<string, int>>();
            bool inQuotes = false;
            for (int i = lineStart; i < pos; i++)
            {
                char ch = text[i];
                if (ch == '\\' && inQuotes && i + 1 < pos)
                {
                    i++;
                    continue;
                }
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }
                if (inQuotes) continue;

                if (ch == '(')
                {
                    int end = i;
                    while (end > lineStart && char.IsWhiteSpace(text[end - 1])) end--;
                    int start = end;
                    while (start > lineStart && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
                        start--;
                    string fn = end > start ? text.Substring(start, end - start) : "";
                    callStack.Push(Tuple.Create(fn, 0));
                }
                else if (ch == ')')
                {
                    if (callStack.Count > 0) callStack.Pop();
                }
                else if (ch == ',')
                {
                    if (callStack.Count > 0)
                    {
                        var top = callStack.Pop();
                        callStack.Push(Tuple.Create(top.Item1, top.Item2 + 1));
                    }
                }
            }

            while (callStack.Count > 0)
            {
                var top = callStack.Pop();
                if (!string.IsNullOrEmpty(top.Item1))
                {
                    symbol = top.Item1;
                    activeParamIndex = top.Item2;
                    return true;
                }
            }

            // 2. Fallback: identifier directly under caret (also strips leading '@' in ASM)
            int s = pos;
            while (s > 0 && (char.IsLetterOrDigit(text[s - 1]) || text[s - 1] == '_')) s--;
            int e = pos;
            while (e < text.Length && (char.IsLetterOrDigit(text[e]) || text[e] == '_')) e++;
            if (e > s)
            {
                symbol = text.Substring(s, e - s);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Formats a single-line API call-tip string, marking the active parameter with guillemets.
        /// </summary>
        public static string FormatCallTip(EngineBuiltin builtin, int activeParamIndex)
        {
            if (builtin == null) return "";
            string sig = builtin.Signature ?? (builtin.Name + "()");

            if (activeParamIndex >= 0)
            {
                int open = sig.IndexOf('(');
                int close = sig.LastIndexOf(')');
                if (open >= 0 && close > open + 1)
                {
                    string[] parms = sig.Substring(open + 1, close - open - 1).Split(',');
                    if (activeParamIndex < parms.Length)
                    {
                        parms[activeParamIndex] = "»" + parms[activeParamIndex].Trim() + "«";
                        sig = sig.Substring(0, open + 1) + string.Join(", ", parms.Select(p => p.Trim())) + sig.Substring(close);
                    }
                }
            }

            return string.Format(
                "{0} -> {1}  {2}  —  {3}",
                sig,
                builtin.ReturnType,
                builtin.ShortTag,
                builtin.Description);
        }
    }
}
