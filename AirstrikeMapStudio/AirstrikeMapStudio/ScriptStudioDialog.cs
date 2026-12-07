using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Comprehensive standalone desktop Script Studio dialog for AirStrike 3D
    /// compiled .scr ("RCSL") bytecode files. Provides a script library browser,
    /// C-like decompilation, editable assembly, instant F5 assembly &amp; saving,
    /// assembly diff view, engine API reference, and one-click map object assignment.
    /// </summary>
    public sealed class ScriptStudioDialog : Form
    {
        private readonly Assets assets;
        private readonly GlTerrainControl preview;
        private readonly Action<Placement> applyPlacement;

        private string currentFullPath;
        private string currentRelPath;
        private string originalDiskAsm = "";
        private ScrFile currentScr;

        private readonly List<ScriptItem> allScripts = new List<ScriptItem>();

        // UI Controls
        private readonly TextBox searchBox = new TextBox();
        private readonly ComboBox filterCombo = new ComboBox();
        private readonly ListBox scriptList = new ListBox();

        private readonly Label scriptTitleLabel = new Label();
        private readonly Label scriptStatusLabel = new Label();
        private readonly Button assembleBtn = new Button();
        private readonly Button assignToUnitBtn = new Button();
        private readonly Button newCloneBtn = new Button();
        private readonly Button exportSourceBtn = new Button();
        private readonly Button exportAsmBtn = new Button();
        private readonly Button openExternalToolBtn = new Button();

        private readonly TabControl editorTabs = new TabControl();
        private readonly ScriptCodeEditor sourceEditor;
        private readonly ScriptCodeEditor asmEditor;
        private readonly TextBoxBase sourceBox;
        private readonly TextBoxBase asmBox;
        private readonly TextBox diffBox;
        private readonly ListView funcListView = new ListView();
        private readonly TextBox infoBox;
        private readonly TextBox objDefBox;
        private readonly ComboBox routineJumpCombo = new ComboBox();
        private readonly List<int> routineJumpLines = new List<int>();
        private bool syncingRoutineCombo;
        private Label apiHintBar;
        private bool isDirty;
        private bool loadingScript;
        private bool revertingSelection;
        private int lastSelectedScriptIndex = -1;

        public static Dictionary<string, string> KnownApiDocs => EngineBuiltinCatalog.KnownApiDocs;

        private readonly ComboBox targetEngineCombo = new ComboBox();
        private readonly TextBox searchApiBox = new TextBox();
        private readonly ComboBox apiScopeCombo = new ComboBox();
        private readonly ComboBox apiEngineFilterCombo = new ComboBox();
        private readonly ListBox autoCompleteList = new ListBox();
        private readonly ToolTip autoCompleteTip = new ToolTip { InitialDelay = 100, ReshowDelay = 100, AutoPopDelay = 12000 };
        private readonly ToolTip uiToolTip = new ToolTip();

        private TextUndoManager sourceUndo;
        private TextUndoManager asmUndo;
        private bool lastEditedFromSource = true;

        // UI controls promoted to fields for clean modular construction
        private SplitContainer mainSplit;
        private Button sidebarToggleBtn;
        private Panel editorContainer;
        private TabPage tabSource;
        private TabPage tabAsm;
        private TabPage tabDiff;
        private TabPage tabFuncs;
        private TabPage tabInfo;
        private TabPage tabObj;
        private Panel findPanel;
        private TextBox findInput;
        private Label lblReplace;
        private TextBox replaceInput;
        private Button btnReplace;
        private Button btnReplaceAll;
        private CheckBox chkMatchCase;
        private Label findStatusLabel;
        private ToolStripStatusLabel statusCursor;
        private ToolStripStatusLabel statusDocInfo;
        private ToolStripStatusLabel statusMode;
        private ToolStripStatusLabel statusProblems;
        private Timer liveDiagTimer;
        private int liveDiagGen;
        private List<ScriptDiagnosticItem> latestDiagnostics = new List<ScriptDiagnosticItem>();
        private readonly Stack<Tuple<string, string, int, int>> navBackStack = new Stack<Tuple<string, string, int, int>>();

        public sealed class TextUndoManager
        {
            private sealed class Snapshot
            {
                public string Text;
                public int SelectionStart;
                public int SelectionLength;
            }

            private readonly Stack<Snapshot> undoStack = new Stack<Snapshot>();
            private readonly Stack<Snapshot> redoStack = new Stack<Snapshot>();
            private readonly TextBoxBase box;
            private readonly Func<bool> suppressCheck;
            private readonly Action afterRestore;
            private bool isUpdating;
            private DateTime lastChange = DateTime.MinValue;
            private Snapshot lastSnapshot;

            public TextUndoManager(TextBoxBase target, Func<bool> suppress = null, Action onRestore = null)
            {
                box = target;
                suppressCheck = suppress;
                afterRestore = onRestore;
                lastSnapshot = Capture();
                undoStack.Push(lastSnapshot);

                box.TextChanged += (s, e) =>
                {
                    if (isUpdating || (suppressCheck != null && suppressCheck())) return;
                    DateTime now = DateTime.Now;
                    if ((now - lastChange).TotalMilliseconds > 500 && undoStack.Count > 0 && lastSnapshot.Text != undoStack.Peek().Text)
                    {
                        PushSnapshot(lastSnapshot);
                    }
                    lastSnapshot = Capture();
                    lastChange = now;
                    redoStack.Clear();
                };
            }

            private Snapshot Capture() => new Snapshot
            {
                Text = box?.Text ?? "",
                SelectionStart = box?.SelectionStart ?? 0,
                SelectionLength = box?.SelectionLength ?? 0
            };

            public void PushSnapshot() => PushSnapshot(Capture());

            private void PushSnapshot(Snapshot snap)
            {
                if (box == null || snap == null) return;
                if (undoStack.Count > 0 && undoStack.Peek().Text == snap.Text) return;
                undoStack.Push(snap);
                if (undoStack.Count > 80)
                {
                    var arr = undoStack.ToArray();
                    undoStack.Clear();
                    for (int i = Math.Min(arr.Length - 1, 70); i >= 0; i--)
                        undoStack.Push(arr[i]);
                }
            }

            public void ResetHistory()
            {
                undoStack.Clear();
                redoStack.Clear();
                lastSnapshot = Capture();
                undoStack.Push(lastSnapshot);
            }

            public bool CanUndo => undoStack.Count > 1 || (box != null && undoStack.Count > 0 && (box.Text ?? "") != undoStack.Peek().Text);
            public bool CanRedo => redoStack.Count > 0;

            public void Undo()
            {
                if (!CanUndo) return;
                isUpdating = true;
                try
                {
                    string currentText = box.Text ?? "";
                    redoStack.Push(Capture());
                    if (currentText == undoStack.Peek().Text && undoStack.Count > 1)
                        undoStack.Pop();
                    var prev = undoStack.Peek();
                    box.Text = prev.Text;
                    box.SelectionStart = Math.Max(0, Math.Min(box.TextLength, prev.SelectionStart));
                    box.SelectionLength = Math.Max(0, Math.Min(box.TextLength - box.SelectionStart, prev.SelectionLength));
                    box.ScrollToCaret();
                    lastSnapshot = Capture();
                    afterRestore?.Invoke();
                }
                finally
                {
                    isUpdating = false;
                }
            }

            public void Redo()
            {
                if (redoStack.Count == 0) return;
                isUpdating = true;
                try
                {
                    var next = redoStack.Pop();
                    undoStack.Push(next);
                    box.Text = next.Text;
                    box.SelectionStart = Math.Max(0, Math.Min(box.TextLength, next.SelectionStart));
                    box.SelectionLength = Math.Max(0, Math.Min(box.TextLength - box.SelectionStart, next.SelectionLength));
                    box.ScrollToCaret();
                    lastSnapshot = Capture();
                    afterRestore?.Invoke();
                }
                finally
                {
                    isUpdating = false;
                }
            }
        }

        public class ScriptItem
        {
            public string RelativePath;
            public string FullPath;
            public string FileName;
            public bool CallsWaypoints;
            public int InstructionCount;
            public long FileSize;
            public bool IsUsedOnMap;
            public string Note = "";

            public override string ToString()
            {
                string wp = CallsWaypoints ? "[WP] " : "     ";
                string mapTag = IsUsedOnMap ? " ★ " : " ";
                return wp + FileName + mapTag + "(" + InstructionCount + " ops)";
            }
        }

        public ScriptStudioDialog(Assets assets, GlTerrainControl preview = null, Action<Placement> applyPlacement = null, string initialScriptPath = null)
        {
            this.assets = assets;
            this.preview = preview;
            this.applyPlacement = applyPlacement;

            Text = "Script Studio — AirStrike 3D Script Editor & Decompiler (.scr)";
            Width = 1180;
            Height = 760;
            MinimumSize = new Size(880, 560);
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            BackColor = Color.FromArgb(37, 37, 38);
            ForeColor = Color.FromArgb(212, 212, 212);

            var codeFont = EditorTheme.MonoCode;

            sourceEditor = new ScriptCodeEditor(ScriptSyntaxMode.CSource, readOnly: false);
            asmEditor = new ScriptCodeEditor(ScriptSyntaxMode.Assembly, readOnly: false);
            sourceBox = sourceEditor.Editor;
            asmBox = asmEditor.Editor;
            diffBox = CreateCodeTextBox(codeFont, readOnly: true);
            infoBox = CreateCodeTextBox(codeFont, readOnly: true);
            objDefBox = CreateCodeTextBox(codeFont, readOnly: true);

            EnableCtrlASelectAll(sourceBox);
            EnableCtrlASelectAll(asmBox);
            EnableCtrlASelectAll(diffBox);
            EnableCtrlASelectAll(infoBox);
            EnableCtrlASelectAll(objDefBox);

            sourceUndo = new TextUndoManager(sourceBox, () => loadingScript || sourceEditor.IsHighlighting, () => sourceEditor.MarkRestoredFromPlainText());
            asmUndo = new TextUndoManager(asmBox, () => loadingScript || asmEditor.IsHighlighting, () => asmEditor.MarkRestoredFromPlainText());

            Controls.Add(BuildTopHeader());

            mainSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 5,
                BackColor = Color.FromArgb(45, 45, 48),
            };
            mainSplit.Panel1.Controls.Add(BuildExplorerSidebar());

            BuildEditorTabs();
            editorContainer = new Panel { Dock = DockStyle.Fill };
            SetupIntelliSense();
            findPanel = BuildFindReplaceBar();
            apiHintBar = BuildApiHintBar();
            var editorFooter = BuildStatusFooter();

            SetupEditorShortcuts(sourceBox, sourceUndo);
            SetupEditorShortcuts(asmBox, asmUndo);
            AttachEditorContextMenu(sourceBox);
            AttachEditorContextMenu(asmBox);
            WireEditorChangeEvents();

            editorContainer.Controls.Add(findPanel);
            editorContainer.Controls.Add(editorTabs);
            editorContainer.Controls.Add(apiHintBar);
            editorContainer.Controls.Add(editorFooter);
            editorFooter.SendToBack();
            apiHintBar.SendToBack();
            editorFooter.SendToBack();
            editorTabs.BringToFront();
            findPanel.BringToFront();
            autoCompleteList.BringToFront();

            mainSplit.Panel2.Controls.Add(editorContainer);
            Controls.Add(mainSplit);
            mainSplit.BringToFront();

            Load += (s, e) => ApplyInitialSplitterLayout();
            Shown += (s, e) =>
            {
                ApplyInitialSplitterLayout();
                UpdateCursorInfo();
            };
            KeyDown += (s, e) => HandleDialogKeyDown(e);
            EditorTheme.ApplyToDialog(this);
            FormClosing += (s, e) =>
            {
                if (!ConfirmDiscardChanges())
                    e.Cancel = true;
            };

            ScanScripts(initialScriptPath);
        }

        /// <summary>
        /// Selects or loads <paramref name="targetScript"/> in an already-open modeless Script Studio window.
        /// </summary>
        public void OpenOrSelectScript(string targetScript)
        {
            if (string.IsNullOrEmpty(targetScript)) return;
            if (!string.IsNullOrEmpty(currentRelPath) &&
                (currentRelPath.Equals(targetScript, StringComparison.OrdinalIgnoreCase)
                 || (!string.IsNullOrEmpty(currentFullPath) && currentFullPath.Equals(targetScript, StringComparison.OrdinalIgnoreCase))))
                return;

            for (int i = 0; i < scriptList.Items.Count; i++)
            {
                if (scriptList.Items[i] is ScriptItem it &&
                    (it.FullPath.Equals(targetScript, StringComparison.OrdinalIgnoreCase)
                     || it.RelativePath.Equals(targetScript, StringComparison.OrdinalIgnoreCase)
                     || it.FileName.Equals(Path.GetFileName(targetScript), StringComparison.OrdinalIgnoreCase)))
                {
                    scriptList.SelectedIndex = i;
                    return;
                }
            }

            if (File.Exists(targetScript) && ConfirmDiscardChanges())
                LoadScript(targetScript, Path.GetFileName(targetScript));
        }

        private static TextBox CreateCodeTextBox(Font codeFont, bool readOnly) => new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = readOnly,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            AcceptsTab = true,
            Font = codeFont,
            BorderStyle = BorderStyle.None,
            BackColor = readOnly ? Color.FromArgb(24, 24, 24) : ScriptCodeEditor.VsEditorBg,
            ForeColor = ScriptCodeEditor.VsEditorFg,
        };

        private static void EnableCtrlASelectAll(TextBoxBase box)
        {
            box.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.A)
                {
                    box.SelectAll();
                    e.SuppressKeyPress = true;
                }
            };
        }

        private static void StyleVsButton(Button b, Color bg, Color fg)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(63, 63, 70);
            b.BackColor = bg;
            b.ForeColor = fg;
        }

        private TextBoxBase ActiveEditableBox => editorTabs.SelectedTab == tabAsm ? asmBox : sourceBox;
        private ScriptCodeEditor ActiveCodeEditor => editorTabs.SelectedIndex == 1 ? asmEditor : sourceEditor;

        // ── Top Toolbar (Visual Studio Dark Header) ───────────────────────────
        private Panel BuildTopHeader()
        {
            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = Color.FromArgb(45, 45, 48),
                Padding = new Padding(10, 6, 10, 6),
            };

            var titlePanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(45, 45, 48),
                Padding = new Padding(0, 2, 10, 0),
            };

            scriptTitleLabel.Font = EditorTheme.Font("Segoe UI", 11.5f, FontStyle.Bold);
            scriptTitleLabel.ForeColor = Color.FromArgb(241, 245, 249);
            scriptTitleLabel.AutoSize = false;
            scriptTitleLabel.AutoEllipsis = true;
            scriptTitleLabel.Dock = DockStyle.Top;
            scriptTitleLabel.Height = 26;
            scriptTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            scriptTitleLabel.Text = "No script selected";

            scriptStatusLabel.Font = EditorTheme.Font("Segoe UI", 8.75f);
            scriptStatusLabel.ForeColor = Color.FromArgb(156, 163, 175);
            scriptStatusLabel.AutoSize = false;
            scriptStatusLabel.AutoEllipsis = true;
            scriptStatusLabel.Dock = DockStyle.Top;
            scriptStatusLabel.Height = 22;
            scriptStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            scriptStatusLabel.Text = "Select or open a script from the library.";

            titlePanel.Controls.Add(scriptStatusLabel);
            titlePanel.Controls.Add(scriptTitleLabel);

            var actionsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Height = 56,
                WrapContents = false,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 10, 0, 0),
                BackColor = Color.FromArgb(45, 45, 48),
            };

            assembleBtn.Text = "Compile && Save (F5)";
            assembleBtn.Font = EditorTheme.UiBold;
            assembleBtn.AutoSize = true;
            assembleBtn.Height = 32;
            StyleVsButton(assembleBtn, Color.FromArgb(16, 124, 65), Color.White);
            assembleBtn.Click += (s, e) => AssembleAndSave();

            var checkSyntaxBtn = new Button { Text = "Check (F7)", Font = EditorTheme.UiRegular, AutoSize = true, Height = 32 };
            StyleVsButton(checkSyntaxBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));
            checkSyntaxBtn.Click += (s, e) => CheckSyntaxOnly();

            var snippetsBtn = BuildSnippetsButton();
            ConfigureHeaderCombos();
            var moreToolsBtn = BuildToolsMenuButton();

            sidebarToggleBtn = new Button { Text = "Scripts (Ctrl+B)", Font = EditorTheme.UiRegular, AutoSize = true, Height = 32 };
            StyleVsButton(sidebarToggleBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));
            sidebarToggleBtn.Click += (s, e) => ToggleSidebar();

            actionsFlow.Controls.AddRange(new Control[]
            {
                assembleBtn, checkSyntaxBtn, snippetsBtn, routineJumpCombo, targetEngineCombo, moreToolsBtn, sidebarToggleBtn
            });

            topPanel.Controls.Add(titlePanel);
            topPanel.Controls.Add(actionsFlow);
            return topPanel;
        }

        private Button BuildSnippetsButton()
        {
            var snippetsBtn = new Button { Text = "Snippets ▾", Font = EditorTheme.UiRegular, AutoSize = true, Height = 32 };
            StyleVsButton(snippetsBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));

            var snippetsMenu = new ContextMenuStrip();
            Action<string> insertSnippet = code =>
            {
                editorTabs.SelectedIndex = 0;
                sourceUndo?.PushSnapshot();
                sourceBox.SelectedText = code;
                sourceBox.Focus();
            };

            snippetsMenu.Items.Add("Cooldown Timer (frametime)", null, (s, e) => insertSnippet(
                "v17 += frametime;\r\nif (v17 >= 1.0) {\r\n    v17 = 0;\r\n    // action here\r\n}\r\n"));
            snippetsMenu.Items.Add("Fire Weapon + Sound", null, (s, e) => insertSnippet(
                "StartSound(\"sounds/laser.wav\");\r\nShoot(\"e_wpn_laser_orange_small\", \"tag_gun1\", v20);\r\n"));
            snippetsMenu.Items.Add("Waypoint Patrol (lMoveToNextWP)", null, (s, e) => insertSnippet(
                "latent lMoveToNextWP(1);\r\nif (self.f37 > 0) {\r\n    latent sleep(self.f37);\r\n}\r\n"));
            snippetsMenu.Items.Add("Death Explosion & Cleanup (self.f4)", null, (s, e) => insertSnippet(
                "if (self.f4) {\r\n    create(\"expl1\", self.f5);\r\n    remove(self);\r\n    return;\r\n}\r\n"));
            snippetsMenu.Items.Add("Spawn Unit / Pickup (create)", null, (s, e) => insertSnippet(
                "create(\"item_health\", self.f5);\r\n"));
            snippetsBtn.Click += (s, e) => snippetsMenu.Show(snippetsBtn, 0, snippetsBtn.Height);
            return snippetsBtn;
        }

        private void ConfigureHeaderCombos()
        {
            routineJumpCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            routineJumpCombo.Font = EditorTheme.Font("Segoe UI", 8.75f);
            routineJumpCombo.Width = 155;
            routineJumpCombo.Height = 32;
            routineJumpCombo.BackColor = Color.FromArgb(51, 51, 55);
            routineJumpCombo.ForeColor = Color.FromArgb(241, 245, 249);
            routineJumpCombo.Items.Add("Jump to Routine…");
            routineJumpCombo.SelectedIndex = 0;
            routineJumpCombo.SelectedIndexChanged += (s, e) =>
            {
                if (syncingRoutineCombo) return;
                int idx = routineJumpCombo.SelectedIndex - 1;
                if (idx >= 0 && idx < routineJumpLines.Count)
                {
                    if (editorTabs.SelectedTab == tabAsm)
                    {
                        asmEditor.JumpToLine(routineJumpLines[idx]);
                    }
                    else
                    {
                        editorTabs.SelectedIndex = 0;
                        sourceEditor.JumpToLine(routineJumpLines[idx]);
                    }
                }
            };

            targetEngineCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            targetEngineCombo.Font = EditorTheme.Font("Segoe UI", 8.75f);
            targetEngineCombo.Width = 195;
            targetEngineCombo.Height = 32;
            targetEngineCombo.BackColor = Color.FromArgb(51, 51, 55);
            targetEngineCombo.ForeColor = Color.FromArgb(241, 245, 249);
            targetEngineCombo.Items.Add("Target: Auto-Detect");
            targetEngineCombo.Items.Add("Target: AirStrike 3D [85]");
            targetEngineCombo.Items.Add("Target: Sequel / OpenAS [101]");
            targetEngineCombo.SelectedIndex = 0;
            targetEngineCombo.SelectedIndexChanged += (s, e) =>
            {
                CheckScriptCompatibility();
                PopulateApiList();
                ScheduleLiveDiagnostics();
            };
        }

        private Button BuildToolsMenuButton()
        {
            var moreToolsBtn = new Button { Text = "Tools ▾", Font = EditorTheme.UiRegular, AutoSize = true, Height = 32 };
            StyleVsButton(moreToolsBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));

            var moreToolsMenu = new ContextMenuStrip();
            var assignItem = moreToolsMenu.Items.Add("Assign to Selected Map Unit", null, (s, e) => AssignToCurrentMapUnit());
            assignItem.Enabled = preview != null && preview.SelectedIndex >= 0;
            moreToolsMenu.Items.Add("New / Clone Script…", null, (s, e) => ShowNewCloneDialog());
            moreToolsMenu.Items.Add("New Script from Template…", null, (s, e) => ShowNewTemplateDialog());
            var restoreBakItem = moreToolsMenu.Items.Add("Restore Original Backup (.bak)", null, (s, e) => RestoreFromBackup());
            moreToolsMenu.Items.Add(new ToolStripSeparator());
            moreToolsMenu.Items.Add("Find in Script… (Ctrl+F)", null, (s, e) => ShowFindBar(false));
            moreToolsMenu.Items.Add("Find && Replace… (Ctrl+H)", null, (s, e) => ShowFindBar(true));
            moreToolsMenu.Items.Add("Find Across All Scripts… (Ctrl+Shift+F)", null, (s, e) => ShowFindAcrossScripts());
            moreToolsMenu.Items.Add("Find Units Using This Script…", null, (s, e) => ShowScriptReferences());
            moreToolsMenu.Items.Add("Go to Line… (Ctrl+G)", null, (s, e) => ShowGoToLineDialog(ActiveEditableBox));
            moreToolsMenu.Items.Add("Problems && Diagnostics… (F8)", null, (s, e) => ShowDiagnosticsDialog());
            moreToolsMenu.Items.Add("Format / Auto-Indent Script (Ctrl+Shift+I)", null, (s, e) => FormatCurrentScript());
            moreToolsMenu.Items.Add("Entity Flags Calculator (self.f3)…", null, (s, e) => ShowFlagCalculator());
            moreToolsMenu.Items.Add(new ToolStripSeparator());
            moreToolsMenu.Items.Add("Toggle Word Wrap (Alt+Z)", null, (s, e) =>
            {
                bool wrapped = ActiveCodeEditor.ToggleWordWrap();
                scriptStatusLabel.Text = wrapped ? "Word wrap enabled." : "Word wrap disabled.";
            });
            moreToolsMenu.Items.Add("Zoom In (Ctrl++)", null, (s, e) => { sourceEditor.ZoomIn(); asmEditor.ZoomIn(); });
            moreToolsMenu.Items.Add("Zoom Out (Ctrl+-)", null, (s, e) => { sourceEditor.ZoomOut(); asmEditor.ZoomOut(); });
            moreToolsMenu.Items.Add("Reset Zoom (Ctrl+0)", null, (s, e) => { sourceEditor.ResetZoom(); asmEditor.ResetZoom(); });
            moreToolsMenu.Items.Add(new ToolStripSeparator());
            moreToolsMenu.Items.Add("Sync Headers (slots / globals / functions)", null, (s, e) => SyncScriptHeaders());
            moreToolsMenu.Items.Add("Compile Source to ASM View", null, (s, e) => CompileSourceToAsmPreview());
            moreToolsMenu.Items.Add("Export Decompiled C (.c)…", null, (s, e) => ExportFile(false));
            moreToolsMenu.Items.Add("Export Assembly (.asm)…", null, (s, e) => ExportFile(true));
            moreToolsMenu.Items.Add("Batch Export All .scr to C Folder…", null, (s, e) => RunBatchExportAllScripts());
            moreToolsMenu.Items.Add(new ToolStripSeparator());
            moreToolsMenu.Items.Add("Open in External ScriptStudio.py…", null, (s, e) => LaunchExternalScriptStudio());

            moreToolsBtn.Click += (s, e) =>
            {
                assignItem.Enabled = preview != null && preview.SelectedIndex >= 0;
                restoreBakItem.Enabled = !string.IsNullOrEmpty(currentFullPath) && File.Exists(currentFullPath + ".bak");
                moreToolsMenu.Show(moreToolsBtn, 0, moreToolsBtn.Height);
            };
            return moreToolsBtn;
        }

        private void ToggleSidebar()
        {
            mainSplit.Panel1Collapsed = !mainSplit.Panel1Collapsed;
            sidebarToggleBtn.Text = mainSplit.Panel1Collapsed ? "Show Scripts" : "Scripts (Ctrl+B)";
        }

        // ── Left Sidebar (VS Dark Script Explorer) ────────────────────────────
        private Panel BuildExplorerSidebar()
        {
            var sidebar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6), BackColor = Color.FromArgb(37, 37, 38) };

            var sidebarHeaderPanel = new Panel { Dock = DockStyle.Top, Height = 24, BackColor = Color.FromArgb(37, 37, 38) };
            var searchHeader = new Label
            {
                Text = "SCRIPT EXPLORER",
                AutoSize = true,
                Dock = DockStyle.Left,
                Font = EditorTheme.UiSmallBold,
                ForeColor = Color.FromArgb(187, 187, 187),
                Padding = new Padding(0, 3, 0, 0),
            };
            var collapseBtn = new Button
            {
                Text = "«",
                Dock = DockStyle.Right,
                Width = 24,
                Height = 22,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(204, 204, 204),
                BackColor = Color.FromArgb(37, 37, 38),
                Font = EditorTheme.UiCaptionBold,
            };
            collapseBtn.FlatAppearance.BorderSize = 0;
            uiToolTip.SetToolTip(collapseBtn, "Collapse script explorer / maximize editor (Ctrl+B)");
            Disposed += (s, e) => { uiToolTip.Dispose(); autoCompleteTip.Dispose(); };
            collapseBtn.Click += (s, e) =>
            {
                mainSplit.Panel1Collapsed = true;
                sidebarToggleBtn.Text = "📁 Show Scripts";
            };
            sidebarHeaderPanel.Controls.Add(searchHeader);
            sidebarHeaderPanel.Controls.Add(collapseBtn);

            searchBox.Dock = DockStyle.Top;
            searchBox.Font = EditorTheme.UiMedium;
            searchBox.BackColor = Color.FromArgb(60, 60, 60);
            searchBox.ForeColor = Color.FromArgb(241, 245, 249);
            searchBox.BorderStyle = BorderStyle.FixedSingle;
            searchBox.TextChanged += (s, e) => FilterScriptList();

            filterCombo.Dock = DockStyle.Top;
            filterCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            filterCombo.BackColor = Color.FromArgb(60, 60, 60);
            filterCombo.ForeColor = Color.FromArgb(241, 245, 249);
            filterCombo.Items.Add("All scripts");
            filterCombo.Items.Add("Waypoint / Route units only");
            filterCombo.Items.Add("Used on this map");
            filterCombo.SelectedIndex = 0;
            filterCombo.SelectedIndexChanged += (s, e) => FilterScriptList();

            scriptList.Dock = DockStyle.Fill;
            scriptList.Font = EditorTheme.Font("Consolas", 8.75f);
            scriptList.BackColor = Color.FromArgb(30, 30, 30);
            scriptList.ForeColor = Color.FromArgb(212, 212, 212);
            scriptList.BorderStyle = BorderStyle.FixedSingle;
            scriptList.IntegralHeight = false;
            scriptList.HorizontalScrollbar = true;
            scriptList.SelectedIndexChanged += (s, e) => HandleScriptListSelectionChanged();

            var sidebarBottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = Color.FromArgb(37, 37, 38),
            };
            var refreshBtn = new Button { Text = "Refresh", AutoSize = true };
            StyleVsButton(refreshBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));
            refreshBtn.Click += (s, e) => ScanScripts();
            var openAnyBtn = new Button { Text = "Open .scr…", AutoSize = true };
            StyleVsButton(openAnyBtn, Color.FromArgb(62, 62, 66), Color.FromArgb(241, 245, 249));
            openAnyBtn.Click += (s, e) => OpenExternalScrFile();
            sidebarBottom.Controls.AddRange(new Control[] { refreshBtn, openAnyBtn });

            sidebar.Controls.Add(scriptList);
            sidebar.Controls.Add(sidebarBottom);
            sidebar.Controls.Add(filterCombo);
            sidebar.Controls.Add(searchBox);
            sidebar.Controls.Add(sidebarHeaderPanel);

            sidebarHeaderPanel.SendToBack();
            searchBox.SendToBack();
            filterCombo.SendToBack();
            sidebarBottom.SendToBack();
            scriptList.BringToFront();
            return sidebar;
        }

        private void HandleScriptListSelectionChanged()
        {
            if (revertingSelection) return;
            if (!(scriptList.SelectedItem is ScriptItem item)) return;

            if (!string.Equals(item.FullPath, currentFullPath, StringComparison.OrdinalIgnoreCase) && !ConfirmDiscardChanges())
            {
                revertingSelection = true;
                try
                {
                    if (lastSelectedScriptIndex >= 0 && lastSelectedScriptIndex < scriptList.Items.Count)
                        scriptList.SelectedIndex = lastSelectedScriptIndex;
                }
                finally { revertingSelection = false; }
                return;
            }
            lastSelectedScriptIndex = scriptList.SelectedIndex;
            LoadScript(item.FullPath, item.RelativePath);
        }

        // ── Editor Tabs & Engine API Reference Tab ────────────────────────────
        private void BuildEditorTabs()
        {
            tabSource = new TabPage("Decompiled Source (C-like)") { BackColor = ScriptCodeEditor.VsEditorBg };
            tabSource.Controls.Add(sourceEditor);

            tabAsm = new TabPage("Assembly (.asm — Editable)") { BackColor = ScriptCodeEditor.VsEditorBg };
            tabAsm.Controls.Add(asmEditor);

            tabDiff = new TabPage("Assembly Diff (Disk vs Edit)") { BackColor = Color.FromArgb(24, 24, 24) };
            tabDiff.Controls.Add(diffBox);

            tabFuncs = BuildApiReferenceTab();

            tabInfo = new TabPage("String Table & RCSL Info");
            tabInfo.Controls.Add(infoBox);

            tabObj = new TabPage("Object Definitions (.obj)");
            tabObj.Controls.Add(objDefBox);

            editorTabs.Dock = DockStyle.Fill;
            editorTabs.TabPages.AddRange(new[] { tabSource, tabAsm, tabDiff, tabFuncs, tabInfo, tabObj });
        }

        private TabPage BuildApiReferenceTab()
        {
            var tab = new TabPage("Engine API & Functions") { BackColor = Color.FromArgb(30, 30, 30) };
            var apiTopPanel = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(4), BackColor = Color.FromArgb(37, 37, 38) };

            searchApiBox.Dock = DockStyle.Left;
            searchApiBox.Width = 220;
            searchApiBox.Font = EditorTheme.UiRegular;
            searchApiBox.BackColor = Color.FromArgb(60, 60, 60);
            searchApiBox.ForeColor = Color.FromArgb(241, 245, 249);
            searchApiBox.BorderStyle = BorderStyle.FixedSingle;
            searchApiBox.Text = "";

            var searchLbl = new Label
            {
                Text = "Search API:",
                AutoSize = true,
                Dock = DockStyle.Left,
                Padding = new Padding(0, 6, 4, 0),
                Font = EditorTheme.UiCaptionBold,
                ForeColor = Color.FromArgb(204, 204, 204),
            };

            apiScopeCombo.Dock = DockStyle.Left;
            apiScopeCombo.Width = 240;
            apiScopeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            apiScopeCombo.Font = EditorTheme.UiRegular;
            apiScopeCombo.BackColor = Color.FromArgb(60, 60, 60);
            apiScopeCombo.ForeColor = Color.FromArgb(241, 245, 249);
            apiScopeCombo.Items.Add("All 101 Engine Builtins (API Reference)");
            apiScopeCombo.Items.Add("Functions Used in Current Script");
            apiScopeCombo.SelectedIndex = 0;

            apiEngineFilterCombo.Dock = DockStyle.Left;
            apiEngineFilterCombo.Width = 220;
            apiEngineFilterCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            apiEngineFilterCombo.Font = EditorTheme.UiRegular;
            apiEngineFilterCombo.BackColor = Color.FromArgb(60, 60, 60);
            apiEngineFilterCombo.ForeColor = Color.FromArgb(241, 245, 249);
            apiEngineFilterCombo.Items.Add("All Engine Builtins (101)");
            apiEngineFilterCombo.Items.Add("Original AS3D Only (85)");
            apiEngineFilterCombo.Items.Add("Sequel Only (16 Builtins)");
            apiEngineFilterCombo.SelectedIndex = 0;

            var insertApiBtn = new Button { Dock = DockStyle.Right, Text = "Insert Function", AutoSize = true, Font = EditorTheme.UiBold };
            StyleVsButton(insertApiBtn, Color.FromArgb(14, 99, 156), Color.White);

            searchApiBox.TextChanged += (s, e) => PopulateApiList();
            apiScopeCombo.SelectedIndexChanged += (s, e) => PopulateApiList();
            apiEngineFilterCombo.SelectedIndexChanged += (s, e) => PopulateApiList();

            apiTopPanel.Controls.Add(insertApiBtn);
            apiTopPanel.Controls.Add(apiEngineFilterCombo);
            apiTopPanel.Controls.Add(apiScopeCombo);
            apiTopPanel.Controls.Add(searchApiBox);
            apiTopPanel.Controls.Add(searchLbl);

            funcListView.Dock = DockStyle.Fill;
            funcListView.View = View.Details;
            funcListView.FullRowSelect = true;
            funcListView.GridLines = false;
            funcListView.BackColor = Color.FromArgb(30, 30, 30);
            funcListView.ForeColor = Color.FromArgb(212, 212, 212);
            funcListView.BorderStyle = BorderStyle.None;
            funcListView.Columns.Add("Function Name", 160);
            funcListView.Columns.Add("Engine Compatibility", 140);
            funcListView.Columns.Add("Category", 90);
            funcListView.Columns.Add("Calls", 50);
            funcListView.Columns.Add("Signature", 230);
            funcListView.Columns.Add("Description", 400);

            tab.Controls.Add(funcListView);
            tab.Controls.Add(apiTopPanel);

            Action insertSelectedApi = () =>
            {
                if (funcListView.SelectedItems.Count == 0) return;
                string fnName = funcListView.SelectedItems[0].Text;
                var b = EngineBuiltinCatalog.Find(fnName);
                string snippet = b != null ? b.Name + "()" : fnName + "()";
                TextBoxBase target = ActiveEditableBox;
                if (!target.ReadOnly)
                {
                    target.SelectedText = snippet;
                    target.Focus();
                }
            };
            funcListView.DoubleClick += (s, e) => insertSelectedApi();
            insertApiBtn.Click += (s, e) => insertSelectedApi();
            return tab;
        }

        // ── IntelliSense Autocomplete & Parameter Hints ───────────────────────
        private void SetupIntelliSense()
        {
            autoCompleteList.Font = EditorTheme.MonoRegular;
            autoCompleteList.Visible = false;
            autoCompleteList.Width = 420;
            autoCompleteList.Height = 170;
            autoCompleteList.IntegralHeight = false;
            autoCompleteList.BorderStyle = BorderStyle.FixedSingle;
            autoCompleteList.BackColor = Color.FromArgb(37, 37, 38);
            autoCompleteList.ForeColor = Color.FromArgb(226, 232, 240);

            AttachIntelliSenseEvents(sourceBox);
            AttachIntelliSenseEvents(asmBox);

            autoCompleteList.DoubleClick += (s, e) => CommitAutocomplete(ActiveEditableBox);
            autoCompleteList.SelectedIndexChanged += (s, e) =>
            {
                if (autoCompleteList.SelectedIndex < 0 || autoCompleteList.SelectedItem == null) return;
                string item = autoCompleteList.SelectedItem.ToString();
                string token = item.Split(' ')[0];
                Point p = autoCompleteList.Location;
                if (autoCompleteFieldMode && token.StartsWith("f", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(token.Substring(1), out int fIdx))
                {
                    var fi = EngineBuiltinCatalog.FindEntityField(fIdx);
                    if (fi != null)
                        autoCompleteTip.Show(fi.TooltipText, editorContainer, p.X + autoCompleteList.Width + 5, p.Y, 6000);
                    return;
                }
                var b = EngineBuiltinCatalog.Find(token);
                if (b != null)
                    autoCompleteTip.Show(b.TooltipText, editorContainer, p.X + autoCompleteList.Width + 5, p.Y, 5000);
            };

            editorContainer.Controls.Add(autoCompleteList);
            sourceEditor.SuppressEnterAutoIndent = () => autoCompleteList.Visible;
        }

        private void AttachIntelliSenseEvents(TextBoxBase box)
        {
            box.KeyDown += (s, e) =>
            {
                if (autoCompleteList.Visible)
                {
                    if (e.KeyCode == Keys.Down)
                    {
                        if (autoCompleteList.SelectedIndex < autoCompleteList.Items.Count - 1)
                            autoCompleteList.SelectedIndex++;
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        return;
                    }
                    if (e.KeyCode == Keys.Up)
                    {
                        if (autoCompleteList.SelectedIndex > 0)
                            autoCompleteList.SelectedIndex--;
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        return;
                    }
                    if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab)
                    {
                        CommitAutocomplete(box);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        return;
                    }
                    if (e.KeyCode == Keys.Escape)
                    {
                        autoCompleteList.Visible = false;
                        autoCompleteTip.Hide(editorContainer);
                        e.Handled = true;
                        return;
                    }
                }
                else if (e.Control && e.KeyCode == Keys.Space)
                {
                    TriggerAutocomplete(box, true);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            box.KeyUp += (s, e) =>
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape)
                    return;

                if (char.IsLetterOrDigit((char)e.KeyValue) || e.KeyCode == Keys.Back)
                    TriggerAutocomplete(box, false);
                else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
                    autoCompleteList.Visible = false;
            };

            box.KeyPress += (s, e) =>
            {
                if (e.KeyChar == '(')
                    BeginInvoke((Action)(() => CheckParamHint(box)));
                else if (e.KeyChar == '.')
                    BeginInvoke((Action)(() => TriggerAutocomplete(box, false)));
            };

            box.MouseDown += (s, e) => { autoCompleteList.Visible = false; };
        }

        private bool autoCompleteFieldMode;

        private bool TryDetectEntityFieldPrefix(string text, int cursor, out int replaceStart, out string prefix)
        {
            replaceStart = cursor;
            prefix = "";
            int start = cursor;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
                start--;
            if (start <= 0 || text[start - 1] != '.') return false;

            int baseEnd = start - 1;
            int baseStart = baseEnd;
            while (baseStart > 0 && (char.IsLetterOrDigit(text[baseStart - 1]) || text[baseStart - 1] == '_'))
                baseStart--;
            string baseId = text.Substring(baseStart, baseEnd - baseStart);
            bool isEntity = baseId == "self" || baseId == "player" || baseId == "other"
                || baseId == "player1" || baseId == "player2"
                || Regex.IsMatch(baseId, @"^v\d+$");
            if (!isEntity) return false;

            replaceStart = start;
            prefix = text.Substring(start, cursor - start);
            return true;
        }

        private void TriggerAutocomplete(TextBoxBase box, bool force)
        {
            int cursor = box.SelectionStart;
            if (cursor < 0 || cursor > box.TextLength) { autoCompleteList.Visible = false; return; }

            // Entity field completion after `self.`, `player.`, `other.`, etc.
            if (box == sourceBox && TryDetectEntityFieldPrefix(box.Text, cursor, out int fieldStart, out string fieldPrefix))
            {
                var fields = EngineBuiltinCatalog.FilterEntityFields(fieldPrefix);
                if (fields.Count == 0)
                {
                    autoCompleteList.Visible = false;
                    return;
                }
                autoCompleteFieldMode = true;
                autoCompleteList.BeginUpdate();
                autoCompleteList.Items.Clear();
                foreach (var f in fields)
                    autoCompleteList.Items.Add(string.Format(CultureInfo.InvariantCulture, "{0,-6} {1,-16} {2}", f.FieldToken, f.Name, f.Type));
                autoCompleteList.EndUpdate();
                autoCompleteList.SelectedIndex = 0;

                PositionAutocomplete(box, fieldStart);
                autoCompleteTip.Show(fields[0].TooltipText, editorContainer, autoCompleteList.Location.X + autoCompleteList.Width + 5, autoCompleteList.Location.Y, 6000);
                return;
            }

            autoCompleteFieldMode = false;
            int start = cursor;
            while (start > 0 && (char.IsLetterOrDigit(box.Text[start - 1]) || box.Text[start - 1] == '_'))
                start--;

            string prefix = box.Text.Substring(start, cursor - start);
            if (prefix.Length < 2 && !force)
            {
                autoCompleteList.Visible = false;
                return;
            }

            int engFilter = targetEngineCombo.SelectedIndex == 1 ? 1 : 0;
            var matches = EngineBuiltinCatalog.Filter(prefix, engFilter).ToList();
            if (matches.Count == 0 && prefix.Length >= 2)
                matches = EngineBuiltinCatalog.Filter(prefix, 0).ToList();

            if (matches.Count == 0)
            {
                autoCompleteList.Visible = false;
                return;
            }

            autoCompleteList.BeginUpdate();
            autoCompleteList.Items.Clear();
            foreach (var m in matches)
            {
                string tag = m.IsSequelOnly ? "[Sequel]" : "[AS3D]";
                autoCompleteList.Items.Add(string.Format(CultureInfo.InvariantCulture, "{0,-24} {1,-9} {2}", m.Name, tag, m.Category));
            }
            autoCompleteList.EndUpdate();
            autoCompleteList.SelectedIndex = 0;

            PositionAutocomplete(box, start);
            autoCompleteTip.Show(matches[0].TooltipText, editorContainer, autoCompleteList.Location.X + autoCompleteList.Width + 5, autoCompleteList.Location.Y, 5000);
        }

        private void PositionAutocomplete(TextBoxBase box, int charIndex)
        {
            Point pt = box.GetPositionFromCharIndex(charIndex);
            Point containerPt = editorContainer.PointToClient(box.PointToScreen(pt));
            int lineHeight = (int)Math.Ceiling(box.Font.GetHeight()) + 4;
            int posX = Math.Max(10, Math.Min(editorContainer.ClientSize.Width - autoCompleteList.Width - 20, containerPt.X));
            int belowY = containerPt.Y + lineHeight;
            int posY = (belowY + autoCompleteList.Height <= editorContainer.ClientSize.Height - 28)
                ? belowY
                : Math.Max(10, containerPt.Y - autoCompleteList.Height - 4);
            autoCompleteList.Location = new Point(posX, posY);
            autoCompleteList.Visible = true;
            autoCompleteList.BringToFront();
        }

        private void CommitAutocomplete(TextBoxBase box)
        {
            if (!autoCompleteList.Visible || autoCompleteList.SelectedIndex < 0) return;
            string token = autoCompleteList.SelectedItem.ToString().Split(' ')[0];

            int cursor = box.SelectionStart;
            int start = cursor;
            while (start > 0 && (char.IsLetterOrDigit(box.Text[start - 1]) || box.Text[start - 1] == '_'))
                start--;

            if (autoCompleteFieldMode)
            {
                box.Select(start, cursor - start);
                box.SelectedText = token;
                box.SelectionStart = start + token.Length;
                box.SelectionLength = 0;
                autoCompleteList.Visible = false;
                autoCompleteTip.Hide(editorContainer);
                return;
            }

            var b = EngineBuiltinCatalog.Find(token);
            if (b == null) return;

            box.Select(start, cursor - start);
            box.SelectedText = b.Name + "()";
            box.SelectionStart = start + b.Name.Length + 1;
            box.SelectionLength = 0;

            autoCompleteList.Visible = false;
            Point pt = box.GetPositionFromCharIndex(box.SelectionStart);
            int lh = (int)Math.Ceiling(box.Font.GetHeight()) + 6;
            autoCompleteTip.Show(b.Signature + "\r\n" + b.EngineTarget + " | " + b.Description, box, pt.X, pt.Y + lh, 6000);
        }

        private void CheckParamHint(TextBoxBase box)
        {
            int cursor = box.SelectionStart;
            if (cursor <= 0 || cursor > box.TextLength || box.Text[cursor - 1] != '(') return;

            int start = cursor - 1;
            while (start > 0 && char.IsWhiteSpace(box.Text[start - 1])) start--;
            int endName = start;
            while (start > 0 && (char.IsLetterOrDigit(box.Text[start - 1]) || box.Text[start - 1] == '_'))
                start--;
            var b = EngineBuiltinCatalog.Find(box.Text.Substring(start, endName - start));
            if (b == null) return;

            Point pt = box.GetPositionFromCharIndex(cursor);
            int lh = (int)Math.Ceiling(box.Font.GetHeight()) + 6;
            autoCompleteTip.Show("▶ " + b.Signature + "\r\n[" + b.EngineTarget + "] " + b.Description, box, pt.X, pt.Y + lh, 7000);
        }

        // ── Floating In-Editor Find & Replace Bar (VS Dark) ───────────────────
        private Panel BuildFindReplaceBar()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(37, 37, 38),
                Visible = false,
                Padding = new Padding(6, 4, 6, 4),
            };

            var lblFind = new Label { Text = "Find:", AutoSize = true, Location = new Point(8, 10), Font = EditorTheme.UiRegular, ForeColor = Color.FromArgb(204, 204, 204) };
            findInput = new TextBox { Width = 150, Location = new Point(46, 7), Font = EditorTheme.UiRegular, BackColor = Color.FromArgb(60, 60, 60), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var btnFindNext = new Button { Text = "Next (↓)", Width = 64, Height = 25, Location = new Point(202, 6), Font = EditorTheme.UiCaption };
            var btnFindPrev = new Button { Text = "Prev (↑)", Width = 64, Height = 25, Location = new Point(270, 6), Font = EditorTheme.UiCaption };
            chkMatchCase = new CheckBox { Text = "Match Case", AutoSize = true, Location = new Point(340, 9), Font = EditorTheme.UiCaption, ForeColor = Color.FromArgb(204, 204, 204) };

            lblReplace = new Label { Text = "Replace:", AutoSize = true, Location = new Point(434, 10), Font = EditorTheme.UiRegular, ForeColor = Color.FromArgb(204, 204, 204) };
            replaceInput = new TextBox { Width = 130, Location = new Point(490, 7), Font = EditorTheme.UiRegular, BackColor = Color.FromArgb(60, 60, 60), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            btnReplace = new Button { Text = "Replace", Width = 62, Height = 25, Location = new Point(626, 6), Font = EditorTheme.UiCaption };
            btnReplaceAll = new Button { Text = "All", Width = 40, Height = 25, Location = new Point(692, 6), Font = EditorTheme.UiCaption };
            findStatusLabel = new Label { Text = "", AutoSize = true, Location = new Point(738, 10), Font = EditorTheme.UiCaption, ForeColor = Color.FromArgb(156, 163, 175) };

            var btnCloseFind = new Button
            {
                Text = "✕",
                Width = 26,
                Height = 25,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(panel.Width - 32, 6),
                Font = EditorTheme.UiCaptionBold,
            };

            foreach (var btn in new[] { btnFindNext, btnFindPrev, btnReplace, btnReplaceAll, btnCloseFind })
                StyleVsButton(btn, Color.FromArgb(62, 62, 66), Color.White);

            panel.Controls.AddRange(new Control[]
            {
                lblFind, findInput, btnFindNext, btnFindPrev, chkMatchCase,
                lblReplace, replaceInput, btnReplace, btnReplaceAll,
                findStatusLabel, btnCloseFind
            });

            btnFindNext.Click += (s, e) => DoFind(false);
            btnFindPrev.Click += (s, e) => DoFind(true);
            btnReplace.Click += (s, e) => DoReplaceOne();
            btnReplaceAll.Click += (s, e) => DoReplaceAll();
            btnCloseFind.Click += (s, e) => CloseFindBar();

            KeyEventHandler findKeyHandler = (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    DoFind(e.Shift);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    CloseFindBar();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            findInput.KeyDown += findKeyHandler;
            replaceInput.KeyDown += findKeyHandler;
            return panel;
        }

        private void ShowFindBar(bool withReplace)
        {
            findPanel.Visible = true;
            lblReplace.Visible = withReplace;
            replaceInput.Visible = withReplace;
            btnReplace.Visible = withReplace;
            btnReplaceAll.Visible = withReplace;

            TextBoxBase activeBox = ActiveEditableBox;
            if (activeBox.SelectionLength > 0 && !activeBox.SelectedText.Contains("\n"))
                findInput.Text = activeBox.SelectedText;
            findInput.Focus();
            findInput.SelectAll();
        }

        private void CloseFindBar()
        {
            findPanel.Visible = false;
            ActiveEditableBox.Focus();
        }

        private void DoFind(bool reverse)
        {
            TextBoxBase activeBox = ActiveEditableBox;
            string query = findInput.Text;
            if (string.IsNullOrEmpty(query)) return;

            StringComparison comp = chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            string allText = activeBox.Text;
            if (string.IsNullOrEmpty(allText)) { findStatusLabel.Text = "No text"; return; }

            int startPos = activeBox.SelectionStart;
            int foundIdx = -1;

            if (!reverse)
            {
                int searchFrom = startPos + activeBox.SelectionLength;
                if (searchFrom < allText.Length)
                    foundIdx = allText.IndexOf(query, searchFrom, comp);
                if (foundIdx < 0)
                    foundIdx = allText.IndexOf(query, 0, comp);
            }
            else
            {
                int searchFrom = startPos - 1;
                if (searchFrom >= 0)
                    foundIdx = allText.LastIndexOf(query, searchFrom, comp);
                if (foundIdx < 0)
                    foundIdx = allText.LastIndexOf(query, allText.Length - 1, comp);
            }

            if (foundIdx >= 0)
            {
                activeBox.Select(foundIdx, query.Length);
                activeBox.ScrollToCaret();
                activeBox.Focus();
                findStatusLabel.Text = "Found";
                findStatusLabel.ForeColor = Color.FromArgb(22, 101, 52);
            }
            else
            {
                findStatusLabel.Text = "No match";
                findStatusLabel.ForeColor = Color.FromArgb(185, 28, 28);
            }
        }

        private void DoReplaceOne()
        {
            TextBoxBase activeBox = ActiveEditableBox;
            if (activeBox.ReadOnly) return;
            string query = findInput.Text;
            if (string.IsNullOrEmpty(query)) return;
            StringComparison comp = chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            if (activeBox.SelectionLength > 0 && activeBox.SelectedText.Equals(query, comp))
                activeBox.SelectedText = replaceInput.Text;
            DoFind(false);
        }

        private void DoReplaceAll()
        {
            TextBoxBase activeBox = ActiveEditableBox;
            if (activeBox.ReadOnly) return;
            string query = findInput.Text;
            if (string.IsNullOrEmpty(query)) return;
            StringComparison comp = chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            string text = activeBox.Text;
            int count = 0, idx = 0;
            while ((idx = text.IndexOf(query, idx, comp)) >= 0)
            {
                count++;
                idx += query.Length;
            }

            if (count > 0)
            {
                (activeBox == asmBox ? asmUndo : sourceUndo)?.PushSnapshot();
                activeBox.Text = comp == StringComparison.Ordinal
                    ? text.Replace(query, replaceInput.Text)
                    : Regex.Replace(text, Regex.Escape(query), replaceInput.Text.Replace("$", "$$"), RegexOptions.IgnoreCase);
                (activeBox == asmBox ? asmEditor : sourceEditor).MarkRestoredFromPlainText();
                findStatusLabel.Text = string.Format("{0} replaced", count);
                findStatusLabel.ForeColor = Color.FromArgb(22, 101, 52);
            }
            else
            {
                findStatusLabel.Text = "0 replaced";
                findStatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            }
        }

        // ── v1.6.0 Script Studio Tools (Find Across All, Problems, Templates) ──
        private void JumpToSourceLine(int oneBasedLine)
        {
            if (editorTabs != null && tabSource != null)
                editorTabs.SelectedTab = tabSource;
            if (sourceBox == null || sourceBox.IsDisposed) return;
            int lineIdx = Math.Max(0, Math.Min(Math.Max(0, sourceBox.Lines.Length - 1), oneBasedLine - 1));
            int charIdx = sourceBox.GetFirstCharIndexFromLine(lineIdx);
            if (charIdx >= 0)
            {
                int len = lineIdx < sourceBox.Lines.Length ? sourceBox.Lines[lineIdx].Length : 0;
                sourceBox.SelectionStart = charIdx;
                sourceBox.SelectionLength = len;
                sourceBox.ScrollToCaret();
                sourceBox.Focus();
            }
        }

        private void ShowFindAcrossScripts()
        {
            string scriptsDir = assets != null ? Path.Combine(assets.Root, "scripts") : "";
            using (var dlg = new FindAcrossScriptsDialog(scriptsDir, (fullPath, line) =>
            {
                OpenOrSelectScript(fullPath);
                JumpToSourceLine(line);
            }))
            {
                dlg.ShowDialog(this);
            }
        }

        private void FormatCurrentScript()
        {
            if (editorTabs != null && tabSource != null)
                editorTabs.SelectedTab = tabSource;
            if (sourceBox == null || sourceBox.IsDisposed) return;

            string formatted = ScriptStudioTools.FormatScriptSource(sourceBox.Text);
            if (formatted == sourceBox.Text)
            {
                scriptStatusLabel.Text = "Script formatting is already clean.";
                return;
            }

            int caret = sourceBox.SelectionStart;
            sourceUndo?.PushSnapshot();
            sourceBox.Text = formatted;
            sourceBox.SelectionStart = Math.Min(caret, sourceBox.Text.Length);
            sourceBox.SelectionLength = 0;
            sourceUndo?.PushSnapshot();
            scriptStatusLabel.Text = "✔ Formatted and auto-indented script (Ctrl+Z to undo).";
        }

        private void ShowFlagCalculator()
        {
            using (var dlg = new FlagBitmaskDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && sourceBox != null && !sourceBox.IsDisposed)
                {
                    if (editorTabs != null && tabSource != null)
                        editorTabs.SelectedTab = tabSource;
                    sourceUndo?.PushSnapshot();
                    sourceBox.SelectedText = dlg.InsertSnippet;
                    sourceUndo?.PushSnapshot();
                    sourceBox.Focus();
                }
            }
        }

        private void ShowScriptReferences()
        {
            if (string.IsNullOrWhiteSpace(currentRelPath))
            {
                MessageBox.Show(this, "Open a .scr script first.", "Find Units Using This Script", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var refs = ScriptStudioTools.FindScriptReferences(assets, preview?.Map, currentRelPath);
            using (var dlg = new ScriptReferencesDialog(
                currentRelPath,
                refs.Item1,
                refs.Item2,
                preview != null ? (Action<int>)(idx => preview.SelectListedObject(idx, true)) : null))
            {
                dlg.ShowDialog(this);
            }
        }

        private void ShowDiagnosticsDialog()
        {
            bool strictAs3d = targetEngineCombo != null && targetEngineCombo.SelectedIndex == 1;
            var diags = ScriptStudioTools.AnalyzeSource(sourceBox?.Text ?? "", strictAs3d);
            UpdateProblemsBadge(diags);
            using (var dlg = new ScriptDiagnosticsDialog(diags, JumpToSourceLine))
            {
                dlg.ShowDialog(this);
            }
        }

        private void ScheduleLiveDiagnostics()
        {
            if (IsDisposed || liveDiagTimer == null) return;
            liveDiagTimer.Stop();
            liveDiagTimer.Start();
        }

        private void RunLiveDiagnosticsNow()
        {
            if (IsDisposed || sourceBox == null || sourceBox.IsDisposed) return;
            string src = sourceBox.Text;
            if (string.IsNullOrWhiteSpace(src))
            {
                liveDiagGen++;
                UpdateProblemsBadge(new List<ScriptDiagnosticItem>());
                return;
            }
            bool strictAs3d = targetEngineCombo != null && targetEngineCombo.SelectedIndex == 1;
            int gen = ++liveDiagGen;
            System.Threading.Tasks.Task.Run(() => ScriptStudioTools.AnalyzeSource(src, strictAs3d))
                .ContinueWith(t =>
                {
                    if (t.IsFaulted || IsDisposed || !IsHandleCreated) return;
                    var diags = t.Result;
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (!IsDisposed && gen == liveDiagGen)
                                UpdateProblemsBadge(diags);
                        }));
                    }
                    catch (Exception ex) { AppLog.Warn(ex); }
                });
        }

        private void UpdateProblemsBadge(List<ScriptDiagnosticItem> diags)
        {
            latestDiagnostics = diags ?? new List<ScriptDiagnosticItem>();
            if (statusProblems == null) return;
            int errs = latestDiagnostics.Count(d => d.Severity == "Error");
            int warns = latestDiagnostics.Count(d => d.Severity != "Error");
            if (errs == 0 && warns == 0)
            {
                statusProblems.Text = "✔ 0 problems";
                statusProblems.ForeColor = Color.FromArgb(187, 247, 208);
            }
            else if (errs > 0)
            {
                statusProblems.Text = warns > 0
                    ? $"✖ {errs} err • {warns} warn (F8)"
                    : $"✖ {errs} error{(errs == 1 ? "" : "s")} (F8)";
                statusProblems.ForeColor = Color.FromArgb(254, 202, 202);
            }
            else
            {
                statusProblems.Text = $"⚠ {warns} warning{(warns == 1 ? "" : "s")} (F8)";
                statusProblems.ForeColor = Color.FromArgb(254, 240, 138);
            }
        }

        private async void RunBatchExportAllScripts()
        {
            string scriptsDir = assets != null ? Path.Combine(assets.Root, "scripts") : "";
            if (string.IsNullOrWhiteSpace(scriptsDir) || !Directory.Exists(scriptsDir))
            {
                MessageBox.Show(this, "Could not locate data\\scripts folder.", "Batch Export Scripts", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!FolderPicker.ShowDialog(this, "Choose output folder for decompiled .c scripts", scriptsDir, out string outDir))
                return;

            scriptStatusLabel.Text = "Batch-decompiling all .scr scripts…";
            try
            {
                var res = await System.Threading.Tasks.Task.Run(() => ScriptStudioTools.BatchExportScriptsToC(scriptsDir, outDir));
                if (IsDisposed) return;
                string msg = $"Exported {res.Item1} script(s) to:\n{outDir}" + (res.Item2 > 0 ? $"\n({res.Item2} skipped/failed)" : "");
                scriptStatusLabel.Text = $"✔ Batch exported {res.Item1} .c scripts.";
                MessageBox.Show(this, msg, "Batch Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    MessageBox.Show(this, "Batch export failed:\n\n" + ex.Message, "Batch Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowNewTemplateDialog()
        {
            string scriptsDir = assets != null ? Path.Combine(assets.Root, "scripts") : "";
            if (string.IsNullOrWhiteSpace(scriptsDir) || !Directory.Exists(scriptsDir))
            {
                MessageBox.Show(this, "Could not locate data\\scripts folder.", "New Script from Template", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var dlg = new NewScriptTemplateDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ChosenTemplate == null) return;

                string fileName = dlg.ChosenFileName;
                if (string.IsNullOrWhiteSpace(fileName)) fileName = dlg.ChosenTemplate.SuggestedFileName;
                if (!fileName.EndsWith(".scr", StringComparison.OrdinalIgnoreCase)) fileName += ".scr";

                string outPath = Path.Combine(scriptsDir, fileName);
                if (File.Exists(outPath))
                {
                    if (MessageBox.Show(this, $"Overwrite existing script '{fileName}'?", "Overwrite Script", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return;
                }

                try
                {
                    var compiled = ScrFile.CompileSource(dlg.ChosenTemplate.SourceCode);
                    byte[] bytes = compiled.Build();
                    string dir = Path.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllBytes(outPath, bytes);
                    ScanScripts(outPath);
                    scriptStatusLabel.Text = $"✔ Created and compiled '{fileName}' from template ({bytes.Length} bytes).";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not create script from template:\n\n" + ex.Message, "New Script from Template", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // ── Editing Helpers (Go to Line, Comment, Indent, Duplicate, Move) ───
        private void ShowGoToLineDialog(TextBoxBase box)
        {
            using (var dlg = new Form
            {
                Text = "Go to Line",
                Width = 270,
                Height = 140,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
            })
            {
                int totalLines = box.Lines.Length;
                int currentLine = box.GetLineFromCharIndex(box.SelectionStart) + 1;
                var lbl = new Label { Text = string.Format("Line number (1 - {0}):", totalLines), Location = new Point(15, 15), AutoSize = true };
                var num = new NumericUpDown { Minimum = 1, Maximum = Math.Max(1, totalLines), Value = currentLine, Location = new Point(18, 40), Width = 130 };
                var btnGo = new Button { Text = "Go", Location = new Point(160, 38), Width = 75, Height = 26, DialogResult = DialogResult.OK };
                dlg.Controls.AddRange(new Control[] { lbl, num, btnGo });
                dlg.AcceptButton = btnGo;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    int charIdx = box.GetFirstCharIndexFromLine((int)num.Value - 1);
                    if (charIdx >= 0)
                    {
                        box.SelectionStart = charIdx;
                        box.SelectionLength = 0;
                        box.ScrollToCaret();
                        box.Focus();
                    }
                }
            }
        }

        private void ToggleComment(TextBoxBase box)
        {
            int selStart = box.SelectionStart;
            int selLen = box.SelectionLength;
            int startLine = box.GetLineFromCharIndex(selStart);
            int endLine = box.GetLineFromCharIndex(selStart + Math.Max(0, selLen - 1));

            var lines = box.Lines;
            if (lines == null || lines.Length == 0) return;

            bool isAsm = (box == asmBox);
            string token = isAsm ? ";" : "//";
            string prefix = isAsm ? "; " : "// ";

            bool hasNonEmpty = false;
            bool allCommented = true;
            for (int i = startLine; i <= endLine && i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.Length > 0)
                {
                    hasNonEmpty = true;
                    if (!trimmed.StartsWith(token))
                    {
                        allCommented = false;
                        break;
                    }
                }
            }
            if (!hasNonEmpty) allCommented = false;

            for (int i = startLine; i <= endLine && i < lines.Length; i++)
            {
                if (allCommented)
                {
                    int idx = lines[i].IndexOf(token);
                    if (idx >= 0)
                    {
                        int tlen = token.Length;
                        int removeLen = (idx + tlen < lines[i].Length && lines[i][idx + tlen] == ' ') ? tlen + 1 : tlen;
                        lines[i] = lines[i].Remove(idx, removeLen);
                    }
                }
                else
                {
                    int indent = 0;
                    while (indent < lines[i].Length && (lines[i][indent] == ' ' || lines[i][indent] == '\t')) indent++;
                    lines[i] = lines[i].Insert(indent, prefix);
                }
            }

            box.Lines = lines;
            int newCharIndex = box.GetFirstCharIndexFromLine(startLine);
            int endCharIndex = endLine < lines.Length - 1 ? box.GetFirstCharIndexFromLine(endLine + 1) : box.TextLength;
            box.SelectionStart = newCharIndex >= 0 ? newCharIndex : selStart;
            box.SelectionLength = Math.Max(0, endCharIndex - box.SelectionStart);
            box.ScrollToCaret();
            (isAsm ? asmEditor : sourceEditor).MarkRestoredFromPlainText();
        }

        private void HandleIndent(TextBoxBase box, bool outdent)
        {
            int selStart = box.SelectionStart;
            int selLen = box.SelectionLength;
            int startLine = box.GetLineFromCharIndex(selStart);
            int endLine = box.GetLineFromCharIndex(selStart + Math.Max(0, selLen - 1));

            if (startLine == endLine && selLen == 0 && !outdent)
            {
                box.SelectedText = "    ";
                return;
            }

            var lines = box.Lines;
            if (lines == null || lines.Length == 0) return;

            for (int i = startLine; i <= endLine && i < lines.Length; i++)
            {
                if (outdent)
                {
                    if (lines[i].StartsWith("    ")) lines[i] = lines[i].Substring(4);
                    else if (lines[i].StartsWith("\t")) lines[i] = lines[i].Substring(1);
                    else lines[i] = lines[i].TrimStart(' ');
                }
                else
                {
                    lines[i] = "    " + lines[i];
                }
            }

            box.Lines = lines;
            int newStart = box.GetFirstCharIndexFromLine(startLine);
            int newEnd = endLine < lines.Length - 1 ? box.GetFirstCharIndexFromLine(endLine + 1) : box.TextLength;
            box.SelectionStart = newStart >= 0 ? newStart : selStart;
            box.SelectionLength = Math.Max(0, newEnd - box.SelectionStart);
            box.ScrollToCaret();
            (box == asmBox ? asmEditor : sourceEditor).MarkRestoredFromPlainText();
        }

        private static void DuplicateLine(TextBoxBase box)
        {
            int lineIndex = box.GetLineFromCharIndex(box.SelectionStart);
            var lines = box.Lines;
            if (lines == null || lineIndex < 0 || lineIndex >= lines.Length) return;
            string lineText = lines[lineIndex];
            int charIndex = box.GetFirstCharIndexFromLine(lineIndex);
            box.Select(charIndex + lineText.Length, 0);
            box.SelectedText = "\r\n" + lineText;
        }

        private static void MoveLine(TextBoxBase box, bool moveUp)
        {
            int lineIndex = box.GetLineFromCharIndex(box.SelectionStart);
            var lines = box.Lines;
            if (lines == null || lineIndex < 0 || lineIndex >= lines.Length) return;
            int target = moveUp ? lineIndex - 1 : lineIndex + 1;
            if (target < 0 || target >= lines.Length) return;

            string temp = lines[lineIndex];
            lines[lineIndex] = lines[target];
            lines[target] = temp;
            box.Lines = lines;
            int newChar = box.GetFirstCharIndexFromLine(target);
            if (newChar >= 0) box.SelectionStart = newChar;
        }

        private void SetupEditorShortcuts(TextBoxBase box, TextUndoManager undoMgr)
        {
            box.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Z)
                {
                    if (e.Shift) undoMgr.Redo();
                    else undoMgr.Undo();
                }
                else if (e.Control && e.KeyCode == Keys.Y)
                {
                    undoMgr.Redo();
                }
                else if (e.Control && (e.KeyCode == Keys.OemQuestion || e.KeyCode == Keys.Divide))
                {
                    undoMgr.PushSnapshot();
                    ToggleComment(box);
                    undoMgr.PushSnapshot();
                }
                else if (e.KeyCode == Keys.Tab)
                {
                    undoMgr.PushSnapshot();
                    HandleIndent(box, e.Shift);
                    undoMgr.PushSnapshot();
                }
                else if (e.Control && e.KeyCode == Keys.D)
                {
                    undoMgr.PushSnapshot();
                    DuplicateLine(box);
                    undoMgr.PushSnapshot();
                }
                else if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
                {
                    undoMgr.PushSnapshot();
                    MoveLine(box, e.KeyCode == Keys.Up);
                    undoMgr.PushSnapshot();
                }
                else if (e.Control && e.Shift && e.KeyCode == Keys.F) ShowFindAcrossScripts();
                else if (e.Control && e.Shift && e.KeyCode == Keys.I) FormatCurrentScript();
                else if (e.Control && e.KeyCode == Keys.F) ShowFindBar(false);
                else if (e.Control && e.KeyCode == Keys.H) ShowFindBar(true);
                else if (e.Control && e.KeyCode == Keys.G) ShowGoToLineDialog(box);
                else if (e.KeyCode == Keys.F8) ShowDiagnosticsDialog();
                else return;

                e.SuppressKeyPress = true;
                e.Handled = true;
            };
        }

        // ── Go to Definition (F12 — 4-Level OpenAirStrike Resolver) ───────────
        private static string WordAtCaret(TextBoxBase box)
        {
            string txt = box.Text;
            if (string.IsNullOrEmpty(txt)) return "";
            int pos = Math.Max(0, Math.Min(txt.Length, box.SelectionStart));
            if (box.SelectionLength > 0 && !box.SelectedText.Contains("\n"))
                return box.SelectedText.Trim().Trim('"');
            int s = pos;
            while (s > 0 && (char.IsLetterOrDigit(txt[s - 1]) || txt[s - 1] == '_')) s--;
            int e = pos;
            while (e < txt.Length && (char.IsLetterOrDigit(txt[e]) || txt[e] == '_')) e++;
            return e > s ? txt.Substring(s, e - s) : "";
        }

        private static string QuotedStringAtCaret(TextBoxBase box)
        {
            string txt = box.Text;
            if (string.IsNullOrEmpty(txt)) return "";
            int pos = Math.Max(0, Math.Min(txt.Length, box.SelectionStart));
            int lineStart = txt.LastIndexOf('\n', Math.Max(0, pos - 1)) + 1;
            int lineEnd = txt.IndexOf('\n', pos);
            if (lineEnd < 0) lineEnd = txt.Length;

            int openQ = txt.LastIndexOf('"', Math.Max(lineStart, pos - 1));
            if (openQ < lineStart) return "";
            int closeQ = txt.IndexOf('"', Math.Max(openQ + 1, pos));
            if (closeQ < 0 || closeQ > lineEnd) return "";
            return txt.Substring(openQ + 1, closeQ - openQ - 1).Trim();
        }

        private void GoToDefinition(TextBoxBase box)
        {
            string sym = WordAtCaret(box);
            string quoted = QuotedStringAtCaret(box);
            if (string.IsNullOrEmpty(sym) && string.IsNullOrEmpty(quoted)) return;

            bool isAsm = (box == asmBox);
            var lines = box.Lines;

            if (!string.IsNullOrEmpty(sym))
            {
                // Level 1: Local routine (C-Source) or label (ASM)
                string routinePat = isAsm
                    ? @"^\s*" + Regex.Escape(sym) + @"\s*:"
                    : @"^\s*routine\s+" + Regex.Escape(sym) + @"\b";
                for (int i = 0; i < lines.Length; i++)
                {
                    if (Regex.IsMatch(lines[i], routinePat))
                    {
                        navBackStack.Push(Tuple.Create(currentFullPath, currentRelPath, editorTabs.SelectedIndex, box.SelectionStart));
                        (isAsm ? asmEditor : sourceEditor).JumpToLine(i + 1);
                        scriptStatusLabel.Text = "→ Jumped to " + (isAsm ? "label " : "routine ") + sym + " (Ln " + (i + 1) + "). Press Alt+Left to go back.";
                        scriptStatusLabel.ForeColor = Color.FromArgb(147, 197, 253);
                        return;
                    }
                }

                // Level 2: Script variable declaration (var float v18 / var vec v20)
                if (!isAsm)
                {
                    string varPat = @"^\s*var\s+(?:float|vec)\s+" + Regex.Escape(sym) + @"\b";
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (Regex.IsMatch(lines[i], varPat))
                        {
                            navBackStack.Push(Tuple.Create(currentFullPath, currentRelPath, editorTabs.SelectedIndex, box.SelectionStart));
                            sourceEditor.JumpToLine(i + 1);
                            scriptStatusLabel.Text = "→ Jumped to variable " + sym + " (Ln " + (i + 1) + "). Press Alt+Left to go back.";
                            scriptStatusLabel.ForeColor = Color.FromArgb(147, 197, 253);
                            return;
                        }
                    }
                }

                // Level 3: OpenAirStrike Engine Builtin API (101 builtins)
                var builtin = EngineBuiltinCatalog.Find(sym);
                if (builtin != null)
                {
                    navBackStack.Push(Tuple.Create(currentFullPath, currentRelPath, editorTabs.SelectedIndex, box.SelectionStart));
                    searchApiBox.Text = "";
                    apiScopeCombo.SelectedIndex = 0;
                    apiEngineFilterCombo.SelectedIndex = 0;
                    PopulateApiList();
                    editorTabs.SelectedTab = tabFuncs;
                    foreach (ListViewItem row in funcListView.Items)
                    {
                        if (string.Equals(row.Text, builtin.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            row.Selected = true;
                            row.Focused = true;
                            row.EnsureVisible();
                            funcListView.Focus();
                            break;
                        }
                    }
                    scriptStatusLabel.Text = "→ OpenAirStrike API: " + builtin.Signature + " — " + builtin.Description + " (Alt+Left to return)";
                    scriptStatusLabel.ForeColor = Color.FromArgb(253, 224, 71);
                    return;
                }
            }

            // Level 4: Spawned object / projectile entity in quotes -> jump to its .scr script
            string entityName = !string.IsNullOrEmpty(quoted) ? quoted : sym;
            if (assets != null && !string.IsNullOrEmpty(entityName) && assets.Definitions.TryGetValue(entityName, out var def) && !string.IsNullOrEmpty(def.Script))
            {
                string targetRel = def.Script.Replace('/', '\\').TrimStart('\\');
                string targetFull = Path.Combine(assets.Root, targetRel);
                if (!File.Exists(targetFull))
                    targetFull = Path.Combine(assets.Root, "scripts", targetRel);

                if (File.Exists(targetFull))
                {
                    if (!ConfirmDiscardChanges()) return;
                    navBackStack.Push(Tuple.Create(currentFullPath, currentRelPath, editorTabs.SelectedIndex, box.SelectionStart));
                    LoadScript(targetFull, targetRel);
                    scriptStatusLabel.Text = "→ Opened entity '" + entityName + "' script (" + targetRel + "). Press Alt+Left to return.";
                    scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
                    return;
                }
                scriptStatusLabel.Text = "Entity '" + entityName + "' uses script '" + def.Script + "' (file not found in data folder).";
                scriptStatusLabel.ForeColor = Color.FromArgb(253, 224, 71);
                return;
            }

            scriptStatusLabel.Text = "No routine, variable, API, or entity script found for '" + entityName + "'.";
            scriptStatusLabel.ForeColor = Color.FromArgb(156, 163, 175);
        }

        private void NavigateBack()
        {
            if (navBackStack.Count == 0) return;
            var prevLoc = navBackStack.Pop();
            if (!string.IsNullOrEmpty(prevLoc.Item1)
                && !string.Equals(prevLoc.Item1, currentFullPath, StringComparison.OrdinalIgnoreCase)
                && File.Exists(prevLoc.Item1))
            {
                if (!ConfirmDiscardChanges()) return;
                LoadScript(prevLoc.Item1, prevLoc.Item2);
            }
            if (prevLoc.Item3 >= 0 && prevLoc.Item3 < editorTabs.TabPages.Count)
                editorTabs.SelectedIndex = prevLoc.Item3;
            TextBoxBase targetBox = ActiveEditableBox;
            targetBox.SelectionStart = Math.Max(0, Math.Min(targetBox.TextLength, prevLoc.Item4));
            targetBox.SelectionLength = 0;
            targetBox.ScrollToCaret();
            ActiveCodeEditor.HighlightVisibleRange();
            targetBox.Focus();
        }

        private void AttachEditorContextMenu(TextBoxBase box)
        {
            var ctx = new ContextMenuStrip();
            ctx.Items.Add("Go to Definition (F12)", null, (s, e) => GoToDefinition(box));
            ctx.Items.Add("Navigate Back (Alt+Left)", null, (s, e) => NavigateBack());
            ctx.Items.Add(new ToolStripSeparator());
            ctx.Items.Add("Cut (Ctrl+X)", null, (s, e) => box.Cut());
            ctx.Items.Add("Copy (Ctrl+C)", null, (s, e) => box.Copy());
            ctx.Items.Add("Paste (Ctrl+V)", null, (s, e) => box.Paste());
            ctx.Items.Add("Select All (Ctrl+A)", null, (s, e) => box.SelectAll());
            ctx.Items.Add(new ToolStripSeparator());
            ctx.Items.Add("Toggle Comment (Ctrl+/)", null, (s, e) =>
            {
                (box == asmBox ? asmUndo : sourceUndo)?.PushSnapshot();
                ToggleComment(box);
            });
            ctx.Items.Add("Find… (Ctrl+F)", null, (s, e) => ShowFindBar(false));
            ctx.Items.Add("Find && Replace… (Ctrl+H)", null, (s, e) => ShowFindBar(true));
            ctx.Items.Add(new ToolStripSeparator());
            ctx.Items.Add("Check Syntax (F7)", null, (s, e) => CheckSyntaxOnly());
            ctx.Items.Add("Compile && Save (F5)", null, (s, e) => AssembleAndSave());
            box.ContextMenuStrip = ctx;
        }

        // ── Status Strip, API Hint Bar, Tab Events, Layout & Dialog Shortcuts ─
        private Label BuildApiHintBar()
        {
            return new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 10, 0),
                BackColor = Color.FromArgb(37, 37, 42),
                ForeColor = Color.FromArgb(220, 220, 170),
                Font = EditorTheme.Font("Consolas", 8.75f),
                Visible = false,
            };
        }

        private void UpdateApiHintBar(TextBoxBase activeBox)
        {
            if (apiHintBar == null) return;
            if (editorTabs.SelectedTab != tabSource && editorTabs.SelectedTab != tabAsm)
            {
                apiHintBar.Visible = false;
                return;
            }

            var codeEd = activeBox == asmBox ? asmEditor : sourceEditor;
            int curLine = activeBox.GetLineFromCharIndex(activeBox.SelectionStart) + 1;
            if (codeEd.ErrorLine > 0 && curLine == codeEd.ErrorLine && !string.IsNullOrEmpty(codeEd.ErrorMessage))
            {
                apiHintBar.BackColor = Color.FromArgb(76, 28, 32);
                apiHintBar.ForeColor = Color.FromArgb(254, 202, 202);
                apiHintBar.Text = "✖ Error (Ln " + codeEd.ErrorLine + "): " + codeEd.ErrorMessage;
                apiHintBar.Visible = true;
                return;
            }

            if (ScriptEditorHints.TryFindCallOrSymbol(activeBox.Text, activeBox.SelectionStart, out string sym, out int paramIdx))
            {
                var builtin = EngineBuiltinCatalog.Find(sym);
                if (builtin != null)
                {
                    bool warnOriginal = builtin.IsSequelOnly
                        && targetEngineCombo != null
                        && (targetEngineCombo.SelectedIndex == 1
                            || (targetEngineCombo.SelectedIndex == 0 && IsOriginalGameFolder(assets?.Root)));
                    apiHintBar.BackColor = warnOriginal ? Color.FromArgb(62, 34, 48) : Color.FromArgb(37, 37, 42);
                    apiHintBar.ForeColor = warnOriginal ? Color.FromArgb(248, 180, 210) : Color.FromArgb(220, 220, 170);
                    apiHintBar.Text = "ℹ " + ScriptEditorHints.FormatCallTip(builtin, paramIdx);
                    apiHintBar.Visible = true;
                    return;
                }
            }

            // Show entity field documentation when cursor is on `.f<N>` (e.g. self.f34, player.f5)
            if (activeBox == sourceBox && TryFindEntityFieldAtCaret(activeBox.Text, activeBox.SelectionStart, out var fieldInfo))
            {
                apiHintBar.BackColor = Color.FromArgb(37, 37, 42);
                apiHintBar.ForeColor = Color.FromArgb(156, 220, 254);
                apiHintBar.Text = string.Format(CultureInfo.InvariantCulture,
                    "ℹ .{0} ({1} : {2}) — {3}", fieldInfo.FieldToken, fieldInfo.Name, fieldInfo.Type, fieldInfo.Description);
                apiHintBar.Visible = true;
                return;
            }

            apiHintBar.Visible = false;
        }

        private static bool TryFindEntityFieldAtCaret(string text, int caret, out EngineBuiltinCatalog.EntityFieldInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(text) || caret < 0 || caret > text.Length) return false;
            int start = caret;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
            int end = caret;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_')) end++;
            if (start <= 0 || text[start - 1] != '.' || end <= start + 1) return false;
            string tok = text.Substring(start, end - start);
            if ((tok[0] == 'f' || tok[0] == 'F') && int.TryParse(tok.Substring(1), out int idx))
            {
                info = EngineBuiltinCatalog.FindEntityField(idx);
                return info != null;
            }
            return false;
        }

        private StatusStrip BuildStatusFooter()
        {
            var editorFooter = new StatusStrip
            {
                Dock = DockStyle.Bottom,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                SizingGrip = false,
            };
            statusCursor = new ToolStripStatusLabel { Text = "Ln 1, Col 1", AutoSize = false, Width = 110, ForeColor = Color.White };
            statusDocInfo = new ToolStripStatusLabel { Text = "0 lines • 0 chars", AutoSize = false, Width = 150, ForeColor = Color.White };
            statusMode = new ToolStripStatusLabel { Text = "C-Source Mode", AutoSize = false, Width = 120, ForeColor = Color.White };
            statusProblems = new ToolStripStatusLabel
            {
                Text = "✔ 0 problems",
                AutoSize = true,
                ForeColor = Color.FromArgb(187, 247, 208),
                IsLink = false,
                Padding = new Padding(8, 0, 8, 0),
                ToolTipText = "Click to open Problems & Diagnostics (F8)",
            };
            statusProblems.Click += (s, e) =>
            {
                if (latestDiagnostics.Count == 1)
                    JumpToSourceLine(latestDiagnostics[0].Line);
                else
                    ShowDiagnosticsDialog();
            };

            liveDiagTimer = new Timer { Interval = 600 };
            liveDiagTimer.Tick += (s, e) => { liveDiagTimer.Stop(); RunLiveDiagnosticsNow(); };
            Disposed += (s, e) => liveDiagTimer?.Dispose();
            if (sourceBox != null)
                sourceBox.TextChanged += (s, e) => ScheduleLiveDiagnostics();

            var statusHelp = new ToolStripStatusLabel
            {
                Text = "F5: Save | F8: Problems | Ctrl+Shift+F: Search All | Ctrl+F/H: Find | Ctrl+/: Comment",
                Spring = true,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(224, 242, 254),
            };
            editorFooter.Items.AddRange(new ToolStripItem[] { statusCursor, statusDocInfo, statusMode, statusProblems, statusHelp });
            return editorFooter;
        }

        private void UpdateCursorInfo()
        {
            TextBoxBase activeBox = ActiveEditableBox;
            if (editorTabs.SelectedTab == tabDiff) activeBox = diffBox;
            else if (editorTabs.SelectedTab == tabInfo) activeBox = infoBox;
            else if (editorTabs.SelectedTab == tabObj) activeBox = objDefBox;

            int index = activeBox.SelectionStart;
            int line = activeBox.GetLineFromCharIndex(index);
            int firstChar = activeBox.GetFirstCharIndexFromLine(line);
            int col = Math.Max(0, index - firstChar);
            int lineCount = activeBox == sourceBox ? sourceEditor.LineCount
                          : activeBox == asmBox ? asmEditor.LineCount
                          : activeBox.Lines.Length;
            statusCursor.Text = string.Format(CultureInfo.InvariantCulture, "Ln {0}, Col {1}", line + 1, col + 1);
            statusDocInfo.Text = string.Format(CultureInfo.InvariantCulture, "{0} lines • {1:N0} chars", lineCount, activeBox.TextLength);

            statusMode.Text = editorTabs.SelectedTab == tabSource ? "C-Source Mode"
                            : editorTabs.SelectedTab == tabAsm ? "ASM Mode"
                            : "View Mode";

            UpdateApiHintBar(activeBox);
            if (editorTabs.SelectedTab == tabSource || editorTabs.SelectedTab == tabAsm)
                SyncRoutineJumpSelection(line + 1);
        }

        private void SyncRoutineJumpSelection(int oneBasedLine)
        {
            if (routineJumpLines.Count == 0 || routineJumpCombo.DroppedDown) return;
            int bestIdx = -1;
            for (int i = 0; i < routineJumpLines.Count; i++)
            {
                if (routineJumpLines[i] <= oneBasedLine) bestIdx = i;
                else break;
            }
            int targetComboIdx = bestIdx >= 0 ? bestIdx + 1 : 0;
            if (routineJumpCombo.SelectedIndex != targetComboIdx && targetComboIdx < routineJumpCombo.Items.Count)
            {
                syncingRoutineCombo = true;
                try { routineJumpCombo.SelectedIndex = targetComboIdx; }
                finally { syncingRoutineCombo = false; }
            }
        }

        private void WireEditorChangeEvents()
        {
            sourceBox.KeyUp += (s, e) => UpdateCursorInfo();
            sourceBox.MouseUp += (s, e) => UpdateCursorInfo();
            sourceBox.TextChanged += (s, e) =>
            {
                if (!loadingScript && !sourceEditor.IsHighlighting)
                {
                    if (sourceBox.Focused) lastEditedFromSource = true;
                    SetDirty(true);
                }
                UpdateCursorInfo();
            };

            asmBox.KeyUp += (s, e) => UpdateCursorInfo();
            asmBox.MouseUp += (s, e) => UpdateCursorInfo();
            asmBox.TextChanged += (s, e) =>
            {
                if (!loadingScript && !asmEditor.IsHighlighting)
                {
                    if (asmBox.Focused) lastEditedFromSource = false;
                    SetDirty(true);
                }
                UpdateCursorInfo();
            };

            editorTabs.SelectedIndexChanged += (s, e) =>
            {
                if (editorTabs.SelectedTab == tabDiff)
                    UpdateDiff();
                else if (editorTabs.SelectedTab == tabSource)
                {
                    assembleBtn.Text = "Compile && Save (F5)";
                    assembleBtn.BackColor = Color.FromArgb(16, 124, 65);
                    PopulateRoutineJumpList();
                    sourceEditor.HighlightVisibleRange();
                }
                else if (editorTabs.SelectedTab == tabAsm)
                {
                    assembleBtn.Text = "Assemble && Save (F5)";
                    assembleBtn.BackColor = Color.FromArgb(37, 99, 235);
                    PopulateRoutineJumpList();
                    asmEditor.HighlightVisibleRange();
                }
                UpdateCursorInfo();
            };
        }

        private void ApplyInitialSplitterLayout()
        {
            try
            {
                if (mainSplit.Width <= 450) return;
                mainSplit.Panel1MinSize = 160;
                mainSplit.Panel2MinSize = 250;
                int maxDistance = mainSplit.Width - mainSplit.SplitterWidth - mainSplit.Panel2MinSize;
                int desired = Math.Min(300, Math.Max(180, (int)(mainSplit.Width * 0.23f)));
                if (desired >= mainSplit.Panel1MinSize && desired <= maxDistance)
                    mainSplit.SplitterDistance = desired;
            }
            catch (Exception logEx) { AppLog.Warn(logEx); }
        }

        private void HandleDialogKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.B) { ToggleSidebar(); e.Handled = true; }
            else if (e.KeyCode == Keys.F5 && assembleBtn.Enabled) { AssembleAndSave(); e.Handled = true; }
            else if (e.KeyCode == Keys.F7) { CheckSyntaxOnly(); e.Handled = true; }
            else if (e.KeyCode == Keys.F12) { GoToDefinition(ActiveEditableBox); e.Handled = true; }
            else if (e.Alt && e.KeyCode == Keys.Left) { NavigateBack(); e.Handled = true; }
            else if (e.KeyCode == Keys.F3)
            {
                if (string.IsNullOrEmpty(findInput.Text))
                {
                    string w = WordAtCaret(ActiveEditableBox);
                    if (!string.IsNullOrEmpty(w)) findInput.Text = w;
                }
                DoFind(e.Shift);
                e.Handled = true;
            }
            else if (e.Alt && e.KeyCode == Keys.Z)
            {
                bool wrapped = ActiveCodeEditor.ToggleWordWrap();
                scriptStatusLabel.Text = wrapped ? "Word wrap enabled." : "Word wrap disabled.";
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add))
            {
                sourceEditor.ZoomIn();
                asmEditor.ZoomIn();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract))
            {
                sourceEditor.ZoomOut();
                asmEditor.ZoomOut();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0))
            {
                sourceEditor.ResetZoom();
                asmEditor.ResetZoom();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.S && assembleBtn.Enabled) { AssembleAndSave(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.O) { OpenExternalScrFile(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.F) { ShowFindBar(false); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.H) { ShowFindBar(true); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.G) { ShowGoToLineDialog(ActiveEditableBox); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && findPanel.Visible) { CloseFindBar(); e.Handled = true; }
        }

        private void ScanScripts(string preselectPath = null)
        {
            allScripts.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Determine scripts used on current map
            var mapUsedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (preview != null && preview.CurrentMap != null)
            {
                foreach (var obj in preview.CurrentMap.Objects)
                {
                    if (!string.IsNullOrEmpty(obj.Script))
                        mapUsedScripts.Add(obj.Script);
                    if (preview.PlacedObjectNames() != null && obj.Type < preview.CurrentMap.Types.Count)
                    {
                        string name = preview.CurrentMap.Types[obj.Type];
                        if (assets != null && assets.Definitions.TryGetValue(name, out var d) && !string.IsNullOrEmpty(d.Script))
                            mapUsedScripts.Add(d.Script);
                    }
                }
            }

            string root = assets?.Root ?? "";
            if (Directory.Exists(root))
            {
                foreach (string full in Directory.GetFiles(root, "*.scr", SearchOption.AllDirectories))
                {
                    if (full.EndsWith(".scr.bak", StringComparison.OrdinalIgnoreCase)) continue;

                    string rel = full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                        ? full.Substring(root.Length).TrimStart('\\', '/')
                        : full;

                    if (!seen.Add(rel)) continue;

                    var item = new ScriptItem
                    {
                        RelativePath = rel,
                        FullPath = full,
                        FileName = Path.GetFileName(full),
                        FileSize = new FileInfo(full).Length,
                        IsUsedOnMap = mapUsedScripts.Contains(rel),
                    };

                    try
                    {
                        var scr = ScrFile.Parse(File.ReadAllBytes(full));
                        item.CallsWaypoints = scr.CallsWaypointFunctions;
                        item.InstructionCount = scr.Code.Count;
                    }
                    catch (Exception logEx)
                    {
                        AppLog.Warn(logEx);
                        item.InstructionCount = 0;
                    }

                    allScripts.Add(item);
                }
            }

            // Sort: map used first, then alphabetical
            allScripts.Sort((a, b) =>
            {
                if (a.IsUsedOnMap != b.IsUsedOnMap) return b.IsUsedOnMap.CompareTo(a.IsUsedOnMap);
                return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            });

            FilterScriptList();

            // Handle preselection
            if (!string.IsNullOrEmpty(preselectPath))
            {
                for (int i = 0; i < scriptList.Items.Count; i++)
                {
                    if (scriptList.Items[i] is ScriptItem it &&
                        (it.FullPath.Equals(preselectPath, StringComparison.OrdinalIgnoreCase)
                         || it.RelativePath.Equals(preselectPath, StringComparison.OrdinalIgnoreCase)
                         || it.FileName.Equals(Path.GetFileName(preselectPath), StringComparison.OrdinalIgnoreCase)))
                    {
                        scriptList.SelectedIndex = i;
                        return;
                    }
                }
                if (File.Exists(preselectPath))
                {
                    LoadScript(preselectPath, Path.GetFileName(preselectPath));
                    return;
                }
            }

            if (preview != null && preview.SelectedIndex >= 0)
            {
                var draft = preview.SelectedDraft();
                string candidate = !string.IsNullOrEmpty(draft?.Script) ? draft.Script : null;
                if (candidate == null && assets != null)
                {
                    string tName = preview.PlacedObjectNames()[preview.SelectedIndex];
                    if (assets.Definitions.TryGetValue(tName, out var def))
                        candidate = def.Script;
                }

                if (!string.IsNullOrEmpty(candidate))
                {
                    for (int i = 0; i < scriptList.Items.Count; i++)
                    {
                        if (scriptList.Items[i] is ScriptItem it &&
                            (it.RelativePath.Equals(candidate, StringComparison.OrdinalIgnoreCase)
                             || it.FileName.Equals(Path.GetFileName(candidate), StringComparison.OrdinalIgnoreCase)))
                        {
                            scriptList.SelectedIndex = i;
                            return;
                        }
                    }
                }
            }

            if (scriptList.Items.Count > 0)
                scriptList.SelectedIndex = 0;
        }

        private void FilterScriptList()
        {
            scriptList.BeginUpdate();
            scriptList.Items.Clear();

            string query = searchBox.Text.Trim();
            int filter = filterCombo.SelectedIndex;

            foreach (var item in allScripts)
            {
                if (filter == 1 && !item.CallsWaypoints) continue;
                if (filter == 2 && !item.IsUsedOnMap) continue;

                if (query.Length > 0 &&
                    item.FileName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.RelativePath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                scriptList.Items.Add(item);
            }

            scriptList.EndUpdate();
        }

        private void SetDirty(bool dirty)
        {
            if (isDirty == dirty) return;
            isDirty = dirty;
            string name = string.IsNullOrEmpty(currentRelPath) ? "No script selected" : currentRelPath;
            scriptTitleLabel.Text = isDirty ? name + " *" : name;
            Text = (isDirty ? "● " : "") + name + " — Script Studio";
        }

        private bool ConfirmDiscardChanges()
        {
            if (!isDirty || string.IsNullOrEmpty(currentFullPath)) return true;
            var res = MessageBox.Show(
                this,
                "You have unsaved edits in:\r\n" + currentRelPath + "\r\n\r\nCompile & save before continuing?",
                "Unsaved Script Changes",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
            if (res == DialogResult.Cancel) return false;
            if (res == DialogResult.Yes)
            {
                AssembleAndSave();
                return !isDirty;
            }
            SetDirty(false);
            return true;
        }

        private void PopulateRoutineJumpList()
        {
            bool isAsm = editorTabs.SelectedTab == tabAsm;
            syncingRoutineCombo = true;
            routineJumpCombo.BeginUpdate();
            try
            {
                routineJumpCombo.Items.Clear();
                routineJumpLines.Clear();
                routineJumpCombo.Items.Add(isAsm ? "Jump to Label…" : "Jump to Routine…");

                string text = isAsm ? asmBox.Text : sourceBox.Text;
                foreach (var entry in ScriptEditorHints.ParseRoutines(text, isAsm))
                {
                    routineJumpCombo.Items.Add(entry.Item1);
                    routineJumpLines.Add(entry.Item2);
                }
                routineJumpCombo.SelectedIndex = 0;
            }
            finally
            {
                routineJumpCombo.EndUpdate();
                syncingRoutineCombo = false;
            }
        }

        private void TryJumpToErrorLine(string errorMessage, bool isSource)
        {
            if (string.IsNullOrEmpty(errorMessage)) return;
            var m = Regex.Match(errorMessage, @"\bline\s+(\d+)", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int lineNum) && lineNum > 0)
            {
                if (isSource)
                {
                    editorTabs.SelectedIndex = 0;
                    sourceEditor.SetErrorLine(lineNum, errorMessage);
                }
                else
                {
                    editorTabs.SelectedIndex = 1;
                    asmEditor.SetErrorLine(lineNum, errorMessage);
                }
                UpdateCursorInfo();
            }
        }

        private void CheckSyntaxOnly()
        {
            if (string.IsNullOrEmpty(currentFullPath)) return;
            bool fromSource = editorTabs.SelectedIndex == 0
                || (editorTabs.SelectedIndex != 1 && lastEditedFromSource);
            try
            {
                ScrFile built = fromSource
                    ? ScrFile.CompileSource(sourceBox.Text)
                    : ScrFile.Assemble(asmBox.Text);
                byte[] bytes = built.Build();
                sourceEditor.ClearErrorLine();
                asmEditor.ClearErrorLine();
                PopulateRoutineJumpList();
                UpdateCursorInfo();

                if (fromSource)
                {
                    bool targetOriginal = targetEngineCombo != null
                        && (targetEngineCombo.SelectedIndex == 1
                            || (targetEngineCombo.SelectedIndex == 0 && IsOriginalGameFolder(assets?.Root)));
                    var warnings = ScriptStaticAnalyzer.Analyze(sourceBox.Text, targetOriginal);
                    if (warnings.Count > 0)
                    {
                        scriptStatusLabel.Text = string.Format(CultureInfo.InvariantCulture,
                            "⚠ Syntax OK — {0} warning(s) ({1:N0} bytes, {2} ops).",
                            warnings.Count, bytes.Length, built.Code.Count);
                        scriptStatusLabel.ForeColor = Color.FromArgb(253, 224, 71);
                        string msg = string.Join("\r\n", warnings.Select((w, i) => (i + 1) + ". " + w.ToString()));
                        MessageBox.Show(this,
                            "Script compiled cleanly, but static analysis found " + warnings.Count + " warning(s):\r\n\r\n" + msg,
                            "Script Static Analysis Warnings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }

                scriptStatusLabel.Text = string.Format(CultureInfo.InvariantCulture,
                    "✔ Syntax & checks OK ({0}) — {1:N0} bytes, {2} instructions (not saved to disk).",
                    fromSource ? "C-Source" : "ASM", bytes.Length, built.Code.Count);
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
            }
            catch (Exception ex)
            {
                scriptStatusLabel.Text = "❌ Syntax error: " + ex.Message;
                scriptStatusLabel.ForeColor = Color.FromArgb(252, 165, 165);
                TryJumpToErrorLine(ex.Message, fromSource);
                MessageBox.Show(this, ex.Message, fromSource ? "C-Source Syntax Error" : "Assembly Syntax Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SyncScriptHeaders()
        {
            editorTabs.SelectedIndex = 0;
            var res = ScriptHeaderSync.SyncHeaders(sourceBox.Text);
            if (res.Item2.Count == 0)
            {
                scriptStatusLabel.Text = "✔ Headers already in sync (slots, globals, functions).";
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
                return;
            }
            sourceUndo?.PushSnapshot();
            sourceBox.Text = res.Item1;
            SetDirty(true);
            lastEditedFromSource = true;
            scriptStatusLabel.Text = "✔ Synced headers: " + string.Join("; ", res.Item2);
            scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
        }

        private void RestoreFromBackup()
        {
            if (string.IsNullOrEmpty(currentFullPath)) return;
            string bak = currentFullPath + ".bak";
            if (!File.Exists(bak))
            {
                MessageBox.Show(this, "No .bak backup exists for this script yet.", "Restore Backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this,
                "Restore original script from backup?\r\n\r\n" + bak,
                "Restore Original Backup",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            try
            {
                File.Copy(bak, currentFullPath, overwrite: true);
                SetDirty(false);
                LoadScript(currentFullPath, currentRelPath);
                scriptStatusLabel.Text = "✔ Restored original script from .bak backup.";
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not restore backup: " + ex.Message, "Restore Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadScript(string fullPath, string relPath)
        {
            loadingScript = true;
            try
            {
                currentFullPath = fullPath;
                currentRelPath = relPath;

                isDirty = false;
                scriptTitleLabel.Text = relPath;
                Text = relPath + " — Script Studio";
                scriptStatusLabel.ForeColor = Color.FromArgb(156, 163, 175);

                if (!File.Exists(fullPath))
                {
                    scriptStatusLabel.Text = "File not found: " + fullPath;
                    sourceEditor.SetTextAndHighlight("// File missing on disk:\r\n// " + fullPath);
                    asmEditor.SetTextAndHighlight("");
                    diffBox.Text = "No file on disk.";
                    infoBox.Text = "Missing file.";
                    objDefBox.Text = "";
                    assembleBtn.Enabled = false;
                    return;
                }

                try
                {
                    byte[] bytes = File.ReadAllBytes(fullPath);
                    currentScr = ScrFile.Parse(bytes);

                    originalDiskAsm = currentScr.Disassemble().Replace("\r\n", "\n").Replace("\n", "\r\n");
                    asmEditor.SetTextAndHighlight(originalDiskAsm);
                    sourceEditor.SetTextAndHighlight(currentScr.DecompileToSource().Replace("\r\n", "\n").Replace("\n", "\r\n"));
                    infoBox.Text = currentScr.BuildInfoSummary(fullPath);
                    lastEditedFromSource = true;

                    sourceUndo?.ResetHistory();
                    asmUndo?.ResetHistory();
                    PopulateRoutineJumpList();

                    // Populate Engine API tab & check compatibility
                    PopulateApiList();
                    CheckScriptCompatibility();

                    // Populate Object definitions tab
                    var defsSummary = new StringBuilder();
                    if (assets != null)
                    {
                        var matching = assets.Definitions.Values.Where(d =>
                            !string.IsNullOrEmpty(d.Script) &&
                            (d.Script.Equals(relPath, StringComparison.OrdinalIgnoreCase) ||
                             Path.GetFileName(d.Script).Equals(Path.GetFileName(relPath), StringComparison.OrdinalIgnoreCase))).ToList();

                        if (matching.Count > 0)
                        {
                            defsSummary.AppendLine("// Objects using this script as their default in data/objects:");
                            foreach (var m in matching)
                            {
                                defsSummary.AppendLine("// ── " + m.Name + " (" + Path.GetFileName(m.Source) + ") ──");
                                defsSummary.AppendLine(m.Name + " {");
                                if (!string.IsNullOrEmpty(m.Model))  defsSummary.AppendLine("  model  \"" + m.Model + "\"");
                                if (!string.IsNullOrEmpty(m.Skin))   defsSummary.AppendLine("  skin   \"" + m.Skin + "\"");
                                defsSummary.AppendLine("  script \"" + m.Script + "\"");
                                defsSummary.AppendLine("}");
                                defsSummary.AppendLine();
                            }
                        }
                        else
                        {
                            defsSummary.AppendLine("// No loaded .obj definitions set this script as their default.");
                            defsSummary.AppendLine("// It may be assigned via map overrides or triggered by other scripts.");
                        }
                    }
                    objDefBox.Text = defsSummary.ToString();

                    string wpTag = currentScr.CallsWaypointFunctions ? " • [Waypoints: YES]" : "";
                    scriptStatusLabel.Text = string.Format(CultureInfo.InvariantCulture,
                        "{0:N0} bytes • {1} instructions • {2} slots • Active: {3}{4}",
                        bytes.Length, currentScr.Code.Count, currentScr.Slots, currentScr.ActiveEntryRoles(), wpTag);

                    assembleBtn.Enabled = true;
                    UpdateDiff();
                }
                catch (Exception ex)
                {
                    scriptStatusLabel.Text = "Parse error: " + ex.Message;
                    sourceEditor.SetTextAndHighlight("// Failed to parse RCSL: " + ex.Message);
                    asmEditor.SetTextAndHighlight("");
                    diffBox.Text = ex.ToString();
                    infoBox.Text = ex.ToString();
                    assembleBtn.Enabled = false;
                }
            }
            finally
            {
                loadingScript = false;
            }
        }

        private void CompileSourceToAsmPreview()
        {
            if (string.IsNullOrEmpty(sourceBox.Text)) return;
            try
            {
                var built = ScrFile.CompileSource(sourceBox.Text);
                loadingScript = true;
                try
                {
                    asmEditor.SetTextAndHighlight(built.Disassemble().Replace("\r\n", "\n").Replace("\n", "\r\n"));
                }
                finally { loadingScript = false; }
                infoBox.Text = built.BuildInfoSummary(currentFullPath);
                UpdateDiff();
                lastEditedFromSource = false;
                editorTabs.SelectedIndex = 1; // switch to tabAsm
                scriptStatusLabel.Text = "✔ Compiled C source -> " + built.Code.Count + " instructions (preview in ASM tab).";
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
            }
            catch (Exception ex)
            {
                TryJumpToErrorLine(ex.Message, true);
                MessageBox.Show(this, ex.Message, "C-Source Compilation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void AssembleAndSave()
        {
            if (string.IsNullOrEmpty(currentFullPath) || !assembleBtn.Enabled) return;

            bool fromSource = editorTabs.SelectedIndex == 0
                || (editorTabs.SelectedIndex != 1 && lastEditedFromSource);
            try
            {
                ScrFile built;
                if (fromSource)
                {
                    built = ScrFile.CompileSource(sourceBox.Text);
                    loadingScript = true;
                    try { asmEditor.SetTextAndHighlight(built.Disassemble().Replace("\r\n", "\n").Replace("\n", "\r\n")); }
                    finally { loadingScript = false; }
                }
                else
                {
                    built = ScrFile.Assemble(asmBox.Text);
                    loadingScript = true;
                    try { sourceEditor.SetTextAndHighlight(built.DecompileToSource().Replace("\r\n", "\n").Replace("\n", "\r\n")); }
                    finally { loadingScript = false; }
                }

                byte[] bytes = built.Build();

                string bak = currentFullPath + ".bak";
                if (File.Exists(currentFullPath) && !File.Exists(bak))
                    File.Copy(currentFullPath, bak);

                File.WriteAllBytes(currentFullPath, bytes);

                originalDiskAsm = asmBox.Text.Replace("\r\n", "\n").Replace("\n", "\r\n");
                infoBox.Text = built.BuildInfoSummary(currentFullPath);
                sourceEditor.ClearErrorLine();
                asmEditor.ClearErrorLine();
                SetDirty(false);
                PopulateRoutineJumpList();
                UpdateCursorInfo();
                scriptStatusLabel.Text = "✔ " + (fromSource ? "Compiled C-source" : "Assembled") + " & saved " + bytes.Length + " bytes to " + Path.GetFileName(currentFullPath) + " (backup at .bak)";
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
                UpdateDiff();

                MessageBox.Show(this,
                    string.Format("Successfully {0} and saved:\r\n{1}\r\n({2} bytes, {3} instructions)",
                        fromSource ? "compiled from C-like source" : "assembled",
                        currentFullPath,
                        bytes.Length,
                        built.Code.Count),
                    "Script Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                TryJumpToErrorLine(ex.Message, fromSource);
                MessageBox.Show(this, ex.Message, fromSource ? "C-Source Compilation Error" : "Assembly / Build Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateDiff()
        {
            diffBox.Text = ComputeDiff(originalDiskAsm, asmBox.Text);
        }

        private static string ComputeDiff(string orig, string edit)
        {
            if (string.IsNullOrEmpty(orig) && string.IsNullOrEmpty(edit))
                return "No content to compare.";
            if (orig == edit)
                return "Disk script and editor content are identical (Exact match — 0 changes).";

            var oLines = (orig ?? "").Replace("\r\n", "\n").Split('\n');
            var eLines = (edit ?? "").Replace("\r\n", "\n").Split('\n');

            var sb = new StringBuilder();
            sb.AppendLine("── Assembly Diff: Disk Original vs Current Editor ──");
            sb.AppendLine("  ( - ) Removed from disk version");
            sb.AppendLine("  ( + ) Added / changed in editor");
            sb.AppendLine();

            int i = 0, j = 0;
            int count = 0;
            while (i < oLines.Length || j < eLines.Length)
            {
                if (i < oLines.Length && j < eLines.Length && oLines[i] == eLines[j])
                {
                    sb.AppendLine("    " + oLines[i]);
                    i++; j++;
                }
                else
                {
                    count++;
                    int matchJ = -1;
                    for (int k = j; k < Math.Min(j + 10, eLines.Length); k++)
                    {
                        if (i < oLines.Length && oLines[i] == eLines[k]) { matchJ = k; break; }
                    }
                    if (matchJ >= 0)
                    {
                        while (j < matchJ) { sb.AppendLine(" +  " + eLines[j]); j++; }
                    }
                    else
                    {
                        if (i < oLines.Length) { sb.AppendLine(" -  " + oLines[i]); i++; }
                        if (j < eLines.Length) { sb.AppendLine(" +  " + eLines[j]); j++; }
                    }
                }
            }

            if (count == 0) return "Disk script and editor content are identical (Exact match — 0 changes).";
            return sb.ToString();
        }

        private void AssignToCurrentMapUnit()
        {
            if (preview == null || preview.SelectedIndex < 0 || applyPlacement == null || string.IsNullOrEmpty(currentRelPath))
            {
                MessageBox.Show(this, "Select an object on the map first to assign this script.", "Assign Script");
                return;
            }

            var draft = preview.SelectedDraft();
            if (draft == null) return;

            string objName = preview.PlacedObjectNames()[preview.SelectedIndex];
            draft.Script = currentRelPath;
            applyPlacement(draft);

            MessageBox.Show(this,
                string.Format("Successfully assigned map override script:\r\n'{0}'\r\nto Object #{1} ({2}).",
                    currentRelPath, preview.SelectedIndex, objName),
                "Script Assigned", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowNewCloneDialog()
        {
            using (var form = new Form
            {
                Text = "New Script / Clone Script",
                Width = 460,
                Height = 240,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent,
            })
            {
                var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), FlowDirection = FlowDirection.TopDown, WrapContents = false };
                layout.Controls.Add(new Label { Text = "Script template:", AutoSize = true });

                var templateCombo = new ComboBox { Width = 410, DropDownStyle = ComboBoxStyle.DropDownList };
                templateCombo.Items.Add("Clone currently open script (" + (string.IsNullOrEmpty(currentRelPath) ? "none" : Path.GetFileName(currentRelPath)) + ")");
                templateCombo.Items.Add("Waypoint Patrol Enemy (MoveToNextWP template)");
                templateCombo.Items.Add("Turret / Auto-targeting AI (LockTarget template)");
                templateCombo.Items.Add("Empty / Minimal RCSL template");
                templateCombo.SelectedIndex = 0;
                layout.Controls.Add(templateCombo);

                layout.Controls.Add(new Label { Text = "Relative file path (e.g. scripts\\custom_bot.scr):", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
                var pathBox = new TextBox
                {
                    Width = 410,
                    Text = "scripts\\custom_" + (string.IsNullOrEmpty(currentRelPath) ? "unit.scr" : Path.GetFileName(currentRelPath)),
                };
                layout.Controls.Add(pathBox);

                var btnPanel = new FlowLayoutPanel { Width = 410, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
                var cancel = new Button { Text = "Cancel", Width = 80, DialogResult = DialogResult.Cancel };
                var create = new Button { Text = "Create", Width = 80 };
                btnPanel.Controls.Add(cancel);
                btnPanel.Controls.Add(create);
                layout.Controls.Add(btnPanel);

                form.AcceptButton = create;
                form.CancelButton = cancel;

                create.Click += (s, e) =>
                {
                    string targetRel = pathBox.Text.Trim();
                    if (string.IsNullOrEmpty(targetRel))
                    {
                        MessageBox.Show(form, "Please enter a valid relative path.");
                        return;
                    }
                    if (!targetRel.EndsWith(".scr", StringComparison.OrdinalIgnoreCase))
                        targetRel += ".scr";

                    string root = assets?.Root ?? "";
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    {
                        MessageBox.Show(form, "Load a game data folder first.");
                        return;
                    }

                    string full = Path.Combine(root, targetRel);
                    if (File.Exists(full))
                    {
                        if (MessageBox.Show(form, "File already exists. Overwrite?", "File exists", MessageBoxButtons.YesNo) != DialogResult.Yes)
                            return;
                    }

                    string templateAsm = "";
                    int choice = templateCombo.SelectedIndex;
                    if (choice == 0 && !string.IsNullOrEmpty(asmBox.Text))
                        templateAsm = asmBox.Text;
                    else if (choice == 1)
                        templateAsm = ".code\r\n.slots 16\r\n.entry @0 L_init\r\n.entry @1 L_main\r\n.func MoveToNextWP\r\n.func GetWaypointDelay\r\n.var float 2 1.5f\r\n\r\nL_init:\r\n    RETURN\r\n\r\nL_main:\r\n    PUSHF v2\r\n    CALL MoveToNextWP\r\n    RETURN\r\n    END\r\n";
                    else if (choice == 2)
                        templateAsm = ".code\r\n.slots 16\r\n.entry @0 L_init\r\n.entry @1 L_main\r\n.func LockTarget\r\n.func IsValidTarget\r\n.func G_UseMissile\r\n\r\nL_init:\r\n    RETURN\r\n\r\nL_main:\r\n    CALL LockTarget\r\n    CALL IsValidTarget\r\n    JZ L_wait\r\n    CALL G_UseMissile\r\nL_wait:\r\n    RETURN\r\n    END\r\n";
                    else
                        templateAsm = ".code\r\n.slots 16\r\n.entry @0 L_init\r\n.entry @1 L_main\r\n\r\nL_init:\r\n    RETURN\r\n\r\nL_main:\r\n    RETURN\r\n    END\r\n";

                    try
                    {
                        var scr = ScrFile.Assemble(templateAsm);
                        string dir = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        File.WriteAllBytes(full, scr.Build());

                        form.Close();
                        ScanScripts(targetRel);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(form, ex.Message, "Error creating script");
                    }
                };

                form.ShowDialog(this);
            }
        }

        private void ExportFile(bool isAsm)
        {
            if (string.IsNullOrEmpty(currentFullPath)) return;

            using (var sfd = new SaveFileDialog
            {
                Title = isAsm ? "Export Script Assembly" : "Export Decompiled C-like Source",
                Filter = isAsm ? "Assembly Files (*.asm)|*.asm|Text Files (*.txt)|*.txt|All Files (*.*)|*.*"
                               : "C Source Files (*.c)|*.c|Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                FileName = Path.ChangeExtension(Path.GetFileName(currentFullPath), isAsm ? ".asm" : ".c"),
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        File.WriteAllText(sfd.FileName, isAsm ? asmBox.Text : sourceBox.Text);
                        MessageBox.Show(this, "Exported successfully to:\r\n" + sfd.FileName, "Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void OpenExternalScrFile()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "Open AirStrike 3D Compiled Script (.scr)",
                Filter = "Compiled Scripts (*.scr)|*.scr|All Files (*.*)|*.*",
            })
            {
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    string root = assets?.Root ?? "";
                    string rel = (!string.IsNullOrEmpty(root) && ofd.FileName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        ? ofd.FileName.Substring(root.Length).TrimStart('\\', '/')
                        : ofd.FileName;

                    LoadScript(ofd.FileName, rel);
                }
            }
        }

        private void PopulateApiList()
        {
            funcListView.BeginUpdate();
            funcListView.Items.Clear();

            var funcCalls = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (currentScr != null)
            {
                foreach (var instr in currentScr.Code)
                {
                    int op = instr.Item1 & 0xFF;
                    if (op == 0x1C || op == 0x1D) // CALL or CALLP
                    {
                        int fIdx = instr.Item2;
                        if (fIdx < 0 && -fIdx <= currentScr.Funcs.Count)
                        {
                            string fName = currentScr.Funcs[-fIdx - 1];
                            funcCalls[fName] = funcCalls.ContainsKey(fName) ? funcCalls[fName] + 1 : 1;
                        }
                    }
                }
            }

            string search = searchApiBox != null ? searchApiBox.Text.Trim() : "";
            int scope = apiScopeCombo != null ? apiScopeCombo.SelectedIndex : 0;
            int engine = apiEngineFilterCombo != null ? apiEngineFilterCombo.SelectedIndex : 0;

            bool isOriginalTarget = targetEngineCombo != null && (targetEngineCombo.SelectedIndex == 1 ||
                (targetEngineCombo.SelectedIndex == 0 && IsOriginalGameFolder(assets?.Root)));

            var itemsToShow = new List<Tuple<string, EngineBuiltin, int>>();

            if (scope == 1) // Used in script only
            {
                if (currentScr != null)
                {
                    foreach (var fn in currentScr.Funcs)
                    {
                        var b = EngineBuiltinCatalog.Find(fn);
                        if (engine == 1 && b != null && b.IsSequelOnly) continue;
                        if (engine == 2 && (b == null || !b.IsSequelOnly)) continue;
                        if (!string.IsNullOrEmpty(search))
                        {
                            if (fn.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                                (b == null || (b.Description.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                                               b.Category.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)))
                                continue;
                        }
                        int calls = funcCalls.ContainsKey(fn) ? funcCalls[fn] : 0;
                        itemsToShow.Add(Tuple.Create(fn, b, calls));
                    }
                }
            }
            else // All 101 builtins
            {
                var builtins = EngineBuiltinCatalog.Filter(search, engine);
                foreach (var b in builtins)
                {
                    int calls = funcCalls.ContainsKey(b.Name) ? funcCalls[b.Name] : 0;
                    itemsToShow.Add(Tuple.Create(b.Name, b, calls));
                }
            }

            foreach (var item in itemsToShow)
            {
                string fn = item.Item1;
                var b = item.Item2;
                int calls = item.Item3;

                var row = new ListViewItem(fn);
                string compat = b != null ? (b.IsSequelOnly ? "Sequel [AS2/Gulf]" : "Original [AS3D]") : "User Callback";
                string category = b != null ? b.Category : "Custom";
                string sig = b != null ? b.Signature : fn + "(...)";
                string desc = b != null ? b.Description : "User-defined or callback function";

                row.SubItems.Add(compat);
                row.SubItems.Add(category);
                row.SubItems.Add(calls.ToString());
                row.SubItems.Add(sig);
                row.SubItems.Add(desc);

                if (b != null && b.IsSequelOnly)
                {
                    if (isOriginalTarget && calls > 0)
                    {
                        row.ForeColor = Color.FromArgb(252, 165, 165);
                        row.BackColor = Color.FromArgb(69, 10, 10);
                    }
                    else
                    {
                        row.ForeColor = Color.FromArgb(216, 180, 254);
                    }
                }
                else
                {
                    row.ForeColor = Color.FromArgb(134, 239, 172);
                }

                funcListView.Items.Add(row);
            }

            funcListView.EndUpdate();
        }

        private void CheckScriptCompatibility()
        {
            if (currentScr == null) return;
            var sequelCalls = new List<string>();
            foreach (var fn in currentScr.Funcs)
            {
                if (EngineBuiltinCatalog.SequelOnlyNames.Contains(fn))
                    sequelCalls.Add(fn);
            }

            bool isOriginalTarget = targetEngineCombo != null && (targetEngineCombo.SelectedIndex == 1 ||
                (targetEngineCombo.SelectedIndex == 0 && IsOriginalGameFolder(assets?.Root)));

            if (sequelCalls.Count > 0)
            {
                string callList = string.Join(", ", sequelCalls.Distinct());
                if (isOriginalTarget)
                {
                    scriptStatusLabel.Text = "⚠ Compatibility Warning: Script calls Sequel-only builtins (" + callList + "). Will fail on original AirStrike3D.exe!";
                    scriptStatusLabel.ForeColor = Color.FromArgb(252, 165, 165);
                }
                else
                {
                    scriptStatusLabel.Text = "ℹ Sequel builtins active: " + callList + " (Supported in AS2, Gulf Thunder & OpenAirStrike).";
                    scriptStatusLabel.ForeColor = Color.FromArgb(216, 180, 254);
                }
            }
            else
            {
                scriptStatusLabel.Text = "✔ 100% Compatible with all engines (Original AirStrike 3D, AS2, Gulf & OpenAirStrike).";
                scriptStatusLabel.ForeColor = Color.FromArgb(134, 239, 172);
            }
        }

        public static bool IsOriginalGameFolder(string dataFolder)
        {
            if (string.IsNullOrEmpty(dataFolder)) return true;
            string lower = dataFolder.ToLowerInvariant();
            if (lower.Contains("gulf") || lower.Contains("airstrike2") || lower.Contains("airstrike 2") || lower.Contains("as3d2") || lower.Contains("airstrike3dii"))
                return false;
            try
            {
                var parent = Directory.GetParent(dataFolder);
                if (parent != null && (File.Exists(Path.Combine(parent.FullName, "as3d2.exe")) || File.Exists(Path.Combine(parent.FullName, "AirStrike3D II - Gulf.exe"))))
                    return false;
            }
            catch (Exception logEx) { AppLog.Warn(logEx); }
            return true;
        }

        private void LaunchExternalScriptStudio()
        {
            if (string.IsNullOrEmpty(currentFullPath)) return;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string exeCandidate = Path.Combine(baseDir, "ScriptStudio", "dist", "ScriptStudio.exe");
            string exeCandidate2 = Path.Combine(baseDir, "ScriptStudio.exe");
            string pyCandidate = Path.Combine(baseDir, "ScriptStudio", "scrstudio.py");

            try
            {
                if (File.Exists(exeCandidate))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = exeCandidate, Arguments = "\"" + currentFullPath + "\"", UseShellExecute = true });
                }
                else if (File.Exists(exeCandidate2))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = exeCandidate2, Arguments = "\"" + currentFullPath + "\"", UseShellExecute = true });
                }
                else if (File.Exists(pyCandidate))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "python", Arguments = "\"" + pyCandidate + "\" \"" + currentFullPath + "\"", WorkingDirectory = Path.GetDirectoryName(pyCandidate), UseShellExecute = true });
                }
                else
                {
                    MessageBox.Show(this, "External Python ScriptStudio launcher was not found. You can edit, decompile, and assemble scripts right here inside this window!", "Script Studio");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not launch external tool: " + ex.Message + "\r\nAll editing and assembling works natively in this window.", "Script Studio");
            }
        }
    }
}
