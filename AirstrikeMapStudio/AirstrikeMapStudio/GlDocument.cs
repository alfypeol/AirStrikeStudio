using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public sealed partial class GlTerrainWindow
    {
        // ═════════════════════════════════════════════════════════════════
        // Document chrome (title, toolbar, shortcuts)
        // ═════════════════════════════════════════════════════════════════
        // The 3D window is a modal document on top of the 2D Studio. When it
        // closes, the caller reads NextMapPath / NextMapCreated / AssetFolderChanged
        // / MissionSettingsChanged to decide what the 2D editor should do.
        // ═════════════════════════════════════════════════════════════════

        private Func<bool> newDocument, documentDirty;
        private Func<int> undoCountProvider, redoCountProvider;
        private Func<string> undoLabelProvider, redoLabelProvider;
        public bool NextMapCreated { get; private set; }
        public bool MapResized { get; private set; }
        private Func<bool> resizeMapAction;

        public string NextMapPath { get; private set; }

        internal TabControl documentTabs;
        private FlowLayoutPanel documentBar;
        private TableLayoutPanel documentPanel;
        private Button closeButton;
        private Func<bool, bool> saveDocument;
        private Func<string> documentName, openDocument;
        private Func<string, bool> openDocumentPath;
        private string currentDocumentPath;
        public List<string> RecentMaps = new List<string>();
        private Label documentStatus;
        private string documentNotice = "";

        private MenuStrip mainMenuBar;
        private ToolStripMenuItem menuFile;
        private ToolStripMenuItem menuRecentMaps;
        private ToolStripMenuItem menuEdit;
        private ToolStripMenuItem menuMap;
        private ToolStripMenuItem menuTools;
        private ToolStripMenuItem menuView;
        private ToolStripMenuItem menuHelp;
        private ToolStripMenuItem menuMissionSettings;
        private ToolStripMenuItem menuResizeMap;
        private ToolStripMenuItem menuDropTable;
        private ToolStripMenuItem menuMapChecks;
        private ToolStripMenuItem menuTestMission;
        private ToolStripMenuItem menuVerifyMap;
        private ToolStripMenuItem menuQuickSave;
        private ToolStripMenuItem menuQuickTest;

        /// <summary>
        /// Wires a "Resize map…" button into the document toolbar.
        /// </summary>
        public void ConnectResizeMap(Func<bool> resize)
        {
            resizeMapAction = resize;
            Action trigger = () =>
            {
                if (resizeMapAction == null) return;
                try
                {
                    Validate();
                    if (!resizeMapAction()) return;
                    MapResized = true;
                    NextMapCreated = true;
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Could not resize map");
                }
            };
            if (menuResizeMap != null) menuResizeMap.Click += (s, e) => trigger();

            var button = new Button { Text = "Resize map…", AutoSize = true };
            button.Click += (s, e) => trigger();
            AddDocumentTool(button);
        }

        /// <summary>
        /// Wires a "New map…" button into the document toolbar. The button
        /// is inserted before the existing "Return to 2D" button.
        /// </summary>
        public void ConnectNewDocument(Func<bool> create)
        {
            newDocument = create;
            var button = new Button { Text = "New map…", AutoSize = true };
            button.Click += (s, e) => NewDocument();
            documentBar.Controls.Add(button);
            documentBar.Controls.SetChildIndex(button, 0);
        }

        private void NewDocument()
        {
            if (newDocument == null) return;

            try
            {
                Validate();
                if (!newDocument())
                {
                    RefreshDocumentTitle();
                    return;
                }
                NextMapCreated = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Could not create map");
            }
        }

        /// <summary>
        /// Inserts a new button into the document toolbar, before the
        /// "Close 3D view" button (if it exists), and wires it into the main menu bar.
        /// </summary>
        public void AddDocumentTool(Button button)
        {
            if (documentBar == null || button == null) return;
            documentBar.Controls.Add(button);
            if (closeButton != null)
                documentBar.Controls.SetChildIndex(button, documentBar.Controls.GetChildIndex(closeButton));

            WireToolIntoMenu(button);
        }

        private void WireToolIntoMenu(Button button)
        {
            if (button == null || mainMenuBar == null) return;

            string text = button.Text.Trim();
            if (text != "Open map…" && text != "Save map" && text != "Save map as…" && text != "Close 3D view" && text != "New map…"
             && !text.StartsWith("Mission settings", StringComparison.OrdinalIgnoreCase)
             && !text.StartsWith("Resize map", StringComparison.OrdinalIgnoreCase)
             && !text.StartsWith("Drop-item table", StringComparison.OrdinalIgnoreCase)
             && !text.StartsWith("Drop item", StringComparison.OrdinalIgnoreCase)
             && !text.StartsWith("Check map", StringComparison.OrdinalIgnoreCase)
             && !text.StartsWith("Test mission", StringComparison.OrdinalIgnoreCase))
            {
                var item = new ToolStripMenuItem(button.Text);
                item.Click += (s, e) => button.PerformClick();
                button.TextChanged += (s, e) => item.Text = button.Text;
                button.EnabledChanged += (s, e) => item.Enabled = button.Enabled;
                menuTools.DropDownItems.Add(item);
            }
        }

        /// <summary>
        /// Wires a "Drop-item table…" button into the document toolbar.
        /// </summary>
        public void ConnectDropTable()
        {
            var button = new Button { Text = "Drop-item table…", AutoSize = true };
            button.Click += (s, e) => EditDropTable();
            AddDocumentTool(button);
        }

        public void ConnectDocumentState(Func<bool> dirty)
        {
            documentDirty = dirty;
            RefreshDocumentTitle();
        }

        public void ConnectUndoCounts(Func<int> undoCount, Func<int> redoCount)
        {
            undoCountProvider = undoCount;
            redoCountProvider = redoCount;
        }

        public void ConnectUndoLabels(Func<string> undoLabel, Func<string> redoLabel)
        {
            undoLabelProvider = undoLabel;
            redoLabelProvider = redoLabel;
        }

        internal string CurrentUndoLabel => undoLabelProvider != null ? (undoLabelProvider() ?? "") : "";
        internal string CurrentRedoLabel => redoLabelProvider != null ? (redoLabelProvider() ?? "") : "";

        public void RecordRecentMap(string mapPath)
        {
            if (string.IsNullOrWhiteSpace(mapPath)) return;
            try
            {
                string full = Path.GetFullPath(mapPath);
                RecentMaps.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
                RecentMaps.Insert(0, full);
                if (RecentMaps.Count > 8) RecentMaps.RemoveRange(8, RecentMaps.Count - 8);
            }
            catch (Exception logEx) { AppLog.Warn(logEx); }
        }

        /// <summary>
        /// Wires the four standard document toolbar buttons, recent maps, and drag-and-drop .hsc support.
        /// </summary>
        public void ConnectDocument(Func<bool, bool> save, Func<string> name, Func<string> open, Func<string, bool> openPath = null, string currentPath = null)
        {
            saveDocument = save;
            documentName = name;
            openDocument = open;
            openDocumentPath = openPath;
            currentDocumentPath = currentPath;
            if (!string.IsNullOrEmpty(currentPath) && File.Exists(currentPath))
                RecordRecentMap(currentPath);

            documentPanel.Visible = true;

            AllowDrop = true;
            Preview.AllowDrop = true;
            DragEventHandler onDragEnter = (s, e) =>
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Any(f => f.EndsWith(".hsc", StringComparison.OrdinalIgnoreCase)))
                    {
                        e.Effect = DragDropEffects.Copy;
                        return;
                    }
                }
                e.Effect = DragDropEffects.None;
            };
            DragEventHandler onDragDrop = (s, e) =>
            {
                if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                string hsc = files?.FirstOrDefault(f => f.EndsWith(".hsc", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(hsc))
                    BeginInvoke((Action)(() => OpenDocumentByPath(hsc)));
            };
            DragEnter += onDragEnter;
            DragDrop += onDragDrop;
            Preview.DragEnter += onDragEnter;
            Preview.DragDrop += onDragDrop;

            foreach (string label in new[] { "Open map…", "Save map", "Save map as…", "Close 3D view" })
            {
                var button = new Button { Text = label, AutoSize = true };
                string action = label; // local capture
                button.Click += (s, e) =>
                {
                    if (action == "Open map…") OpenDocument();
                    else if (action == "Close 3D view") Close();
                    else SaveDocument(action == "Save map as…");
                };
                documentBar.Controls.Add(button);

                if (label == "Close 3D view") closeButton = button;
            }

            Preview.SelectionChanged += (s, e) =>
            {
                documentNotice = "";
                RefreshDocumentTitle();
            };

            RefreshDocumentTitle();
        }

        private void RefreshDocumentTitle()
        {
            if (documentName == null) return;

            string name = documentName();
            bool dirty = documentDirty != null ? documentDirty() : name.StartsWith("● ");

            Text = name + " — 3D map editor";
            if (documentStatus != null && string.IsNullOrEmpty(activeToastText))
            {
                documentStatus.Text = (dirty ? "● Unsaved changes — " : "Saved — ")
                                    + name.TrimStart('●', ' ')
                                    + (documentNotice.Length > 0 ? "  |  " + documentNotice : "");
                documentStatus.ForeColor = dirty ? Color.DarkRed : Color.FromArgb(71, 85, 105);
            }
            if (menuQuickSave != null)
            {
                menuQuickSave.Text = dirty ? "💾 Save * (Ctrl+S)" : "💾 Save (Ctrl+S)";
            }
        }

        public bool SaveDocument(bool asNew)
        {
            if (saveDocument == null) return false;

            try
            {
                Validate();
                bool result = saveDocument(asNew);
                documentNotice = result ? "Existing files receive a backup." : "Save cancelled.";
                RefreshDocumentTitle();
                return result;
            }
            catch (Exception ex)
            {
                documentNotice = "Save failed; changes remain in the editor.";
                RefreshDocumentTitle();
                MessageBox.Show(this, ex.Message, "Could not save map");
                return false;
            }
        }

        private void OpenDocument()
        {
            if (openDocument == null) return;

            try
            {
                Validate();
                string path = openDocument();
                if (path == null)
                {
                    RefreshDocumentTitle();
                    return;
                }
                RecordRecentMap(path);
                NextMapPath = path;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Could not open map");
            }
        }

        public void OpenDocumentByPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                Validate();
                if (!File.Exists(path))
                {
                    RecentMaps.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
                    MessageBox.Show(this, "File not found:\r\n" + path, "Open Map", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (openDocumentPath != null)
                {
                    if (!openDocumentPath(path))
                    {
                        RefreshDocumentTitle();
                        return;
                    }
                }
                else
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    if (!bytes.SequenceEqual(Map.Load(bytes).Bytes()))
                        throw new InvalidDataException("Map does not round-trip exactly.");
                }
                RecordRecentMap(path);
                NextMapPath = path;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Could not open map");
            }
        }

        private Dictionary<Keys, Func<bool>> globalShortcuts;
        private Dictionary<Keys, Func<bool>> nonEditorShortcuts;
        private HashSet<Keys> valueEditorReservedShortcuts;

        private void EnsureShortcutTables()
        {
            if (globalShortcuts != null) return;

            valueEditorReservedShortcuts = new HashSet<Keys>
            {
                Keys.Control | Keys.Z,
                Keys.Control | Keys.Y,
                Keys.Control | Keys.Shift | Keys.Z,
                Keys.Control | Keys.Shift | Keys.F,
                Keys.Control | Keys.T,
                Keys.Control | Keys.D,
            };

            globalShortcuts = new Dictionary<Keys, Func<bool>>
            {
                [Keys.Escape] = () => HandleEditingEscape(),
                [Keys.F1] = () => { EditorHelp.Show(this); return true; },
                [Keys.F4] = () => InvokeMenuShortcut(menuMissionSettings),
                [Keys.F5] = () => InvokeActionShortcut(runMapChecks),
                [Keys.F6] = () => InvokeActionShortcut(runTestMission),
                [Keys.F7] = () => InvokeMenuShortcut(menuVerifyMap),
                [Keys.Control | Keys.D] = () =>
                {
                    if (!Preview.TerrainMode && !Preview.TileMode && Preview.SelectedIndex >= 0)
                    {
                        Preview.ArmDuplicate();
                        Preview.Focus();
                    }
                    return true;
                },
                [Keys.Control | Keys.T] = () => { NumericTranslateDialog(false); return true; },
                [Keys.Control | Keys.F] = () => { OpenFindPlacedObjects(); return true; },
                [Keys.Control | Keys.Shift | Keys.F] = () => { Preview.FitNavigation(true); return true; },
                [Keys.Control | Keys.Z] = () => { Preview.HistoryMove(false); return true; },
                [Keys.Control | Keys.Y] = () => { Preview.HistoryMove(true); return true; },
                [Keys.Control | Keys.Shift | Keys.Z] = () => { Preview.HistoryMove(true); return true; },
                [Keys.Control | Keys.N] = () =>
                {
                    if (newDocument == null) return false;
                    NewDocument();
                    return true;
                },
                [Keys.Control | Keys.S] = () => InvokeDocumentShortcut(() => SaveDocument(false)),
                [Keys.Control | Keys.Shift | Keys.S] = () => InvokeDocumentShortcut(() => SaveDocument(true)),
                [Keys.Control | Keys.O] = () => InvokeDocumentShortcut(OpenDocument),
            };

            nonEditorShortcuts = new Dictionary<Keys, Func<bool>>
            {
                [Keys.Home] = () =>
                {
                    Preview.Pitch = 45;
                    Preview.Heading = -90;
                    Preview.Distance = 270 / Math.Sin(Math.PI / 4);
                    Preview.Invalidate();
                    return true;
                },
                [Keys.Control | Keys.Shift | Keys.D] = () => { TriggerDuplicateOffset(); return true; },
                [Keys.Control | Keys.Shift | Keys.C] = () => { TriggerCopyRoute(); return true; },
                [Keys.Control | Keys.Shift | Keys.V] = () => { TriggerPasteRoute(); return true; },
                [Keys.Control | Keys.Shift | Keys.R] = () => { RotateRouteDialog(); return true; },
                [Keys.Control | Keys.Alt | Keys.S] = () => { OpenScriptStudio(); return true; },
                [Keys.Control | Keys.Shift | Keys.E] = () => { OpenScriptStudio(); return true; },
            };
        }

        private bool InvokeMenuShortcut(ToolStripMenuItem item)
        {
            if (item == null) return false;
            Validate();
            item.PerformClick();
            return true;
        }

        private bool InvokeActionShortcut(Action action)
        {
            if (action == null) return false;
            Validate();
            action();
            return true;
        }

        private bool InvokeDocumentShortcut(Action action)
        {
            if (saveDocument == null) return false;
            action();
            return true;
        }

        private bool HandleBookmarkShortcut(Keys keyData)
        {
            if (keyData >= (Keys.Control | Keys.D1) && keyData <= (Keys.Control | Keys.D5))
            {
                Preview.StoreBookmark(keyData - (Keys.Control | Keys.D1));
                return true;
            }
            if (keyData >= Keys.D1 && keyData <= Keys.D5)
                return Preview.JumpToBookmark(keyData - Keys.D1);
            return false;
        }

        private bool HandleViewportKey(Keys keyData)
        {
            if (!Preview.Focused) return false;

            if (keyData == Keys.Delete)
            {
                if (Preview.EditRoute && Preview.RouteWaypoint >= 0)
                    Preview.DeleteRouteWaypoint();
                else
                    Preview.DeleteSelected();
                return true;
            }

            if ((keyData & (Keys.Control | Keys.Alt)) != 0) return false;

            Keys baseKey = keyData & Keys.KeyCode;
            bool shift = (keyData & Keys.Shift) != 0;

            if (!Preview.PlacementPending && !Preview.TerrainMode && !Preview.TileMode && Preview.SelectedObjects.Length > 0)
            {
                int step = shift ? 5 : 1;
                if (baseKey == Keys.Left)  { Preview.NudgeSelected(-step, 0); return true; }
                if (baseKey == Keys.Right) { Preview.NudgeSelected(step, 0); return true; }
                if (baseKey == Keys.Up)    { Preview.NudgeSelected(0, step); return true; }
                if (baseKey == Keys.Down)  { Preview.NudgeSelected(0, -step); return true; }
            }

            double panStep = shift ? 70.0 : 28.0;
            switch (baseKey)
            {
                case Keys.W: Preview.PanByPixels(0, panStep); Preview.Invalidate(); return true;
                case Keys.S: Preview.PanByPixels(0, -panStep); Preview.Invalidate(); return true;
                case Keys.A: Preview.PanByPixels(panStep, 0); Preview.Invalidate(); return true;
                case Keys.D: Preview.PanByPixels(-panStep, 0); Preview.Invalidate(); return true;
                case Keys.Q: Preview.Heading -= shift ? 15.0 : 7.5; Preview.Invalidate(); return true;
                case Keys.E: Preview.Heading += shift ? 15.0 : 7.5; Preview.Invalidate(); return true;
                default: return false;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            EnsureShortcutTables();
            bool editorFocused = ValueEditorHasFocus();

            if (!editorFocused && HandleBookmarkShortcut(keyData))
                return true;

            if (!editorFocused && keyData == Keys.Delete && HandleViewportKey(keyData))
                return true;

            if (editorFocused && valueEditorReservedShortcuts.Contains(keyData))
                return base.ProcessCmdKey(ref msg, keyData);

            if (globalShortcuts.TryGetValue(keyData, out var globalHandler) && globalHandler())
                return true;

            if (!editorFocused)
            {
                if (HandleViewportKey(keyData))
                    return true;
                if (nonEditorShortcuts.TryGetValue(keyData, out var handler) && handler())
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>
    /// CSV export and import for a placed object's waypoints.
    /// </summary>
    public static class WaypointCsv
    {
        public static string Format(Placement placement)
        {
            var text = new System.Text.StringBuilder();
            if (placement != null)
                text.Append("# AirStrike Waypoint Route\r\n# SpawnX=").Append(placement.X).Append(",SpawnY=").Append(placement.Y).Append("\r\n");
            text.Append("Index,X,Y,Mode,HandleAX,HandleAY,HandleBX,HandleBY,FinalValue\r\n");
            var culture = System.Globalization.CultureInfo.InvariantCulture;

            int index = 0;
            if (placement != null)
            {
                foreach (var point in placement.Route)
                {
                    text.Append(string.Join(",", new[]
                    {
                        (++index).ToString(culture),
                        point.X.ToString(culture),
                        point.Y.ToString(culture),
                        point.Mode.ToString(culture),
                        point.AX.ToString("R", culture),
                        point.AY.ToString("R", culture),
                        point.BX.ToString("R", culture),
                        point.BY.ToString("R", culture),
                        point.Value.ToString("R", culture),
                    })).Append("\r\n");
                }
            }

            return text.ToString();
        }

        public static bool TryParse(
            string csvText,
            out List<Waypoint> waypoints,
            out int? spawnX,
            out int? spawnY,
            out string errorMessage)
        {
            waypoints = new List<Waypoint>();
            spawnX = null;
            spawnY = null;
            errorMessage = null;

            if (string.IsNullOrWhiteSpace(csvText))
            {
                errorMessage = "CSV content is empty.";
                return false;
            }

            var culture = System.Globalization.CultureInfo.InvariantCulture;
            var lines = csvText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            int lineNum = 0;
            foreach (var rawLine in lines)
            {
                lineNum++;
                string line = rawLine.Trim();
                if (line.Length == 0) continue;

                // Parse metadata comments
                if (line.StartsWith("#") || line.StartsWith("//"))
                {
                    var comment = line.TrimStart('#', '/', ' ');
                    var parts = comment.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var p in parts)
                    {
                        var kv = p.Split('=');
                        if (kv.Length == 2)
                        {
                            string k = kv[0].Trim().ToLowerInvariant();
                            if (k == "spawnx" && int.TryParse(kv[1].Trim(), out int sx)) spawnX = sx;
                            if (k == "spawny" && int.TryParse(kv[1].Trim(), out int sy)) spawnY = sy;
                        }
                    }
                    continue;
                }

                // Skip header line
                if (line.StartsWith("Index", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("X", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var tokens = line.Split(',').Select(t => t.Trim().Trim('"')).ToArray();
                if (tokens.Length < 2) continue;

                try
                {
                    int offset = 0;
                    if (tokens.Length >= 9 && int.TryParse(tokens[0], out _))
                    {
                        offset = 1; // skip 1-based Index column
                    }

                    int x = int.Parse(tokens[offset + 0], culture);
                    int y = int.Parse(tokens[offset + 1], culture);
                    int mode = 0;
                    float ax = x, ay = y, bx = x, by = y, val = 0;

                    if (tokens.Length >= offset + 3)
                    {
                        if (int.TryParse(tokens[offset + 2], out int m))
                            mode = m;
                    }

                    if (tokens.Length >= offset + 7)
                    {
                        ax = float.Parse(tokens[offset + 3], culture);
                        ay = float.Parse(tokens[offset + 4], culture);
                        bx = float.Parse(tokens[offset + 5], culture);
                        by = float.Parse(tokens[offset + 6], culture);
                    }
                    else if (tokens.Length >= offset + 6)
                    {
                        ax = float.Parse(tokens[offset + 2], culture);
                        ay = float.Parse(tokens[offset + 3], culture);
                        bx = float.Parse(tokens[offset + 4], culture);
                        by = float.Parse(tokens[offset + 5], culture);
                    }

                    if (tokens.Length >= offset + 8)
                    {
                        val = float.Parse(tokens[offset + 7], culture);
                    }

                    waypoints.Add(new Waypoint
                    {
                        X = x,
                        Y = y,
                        Mode = mode,
                        AX = ax,
                        AY = ay,
                        BX = bx,
                        BY = by,
                        Value = val,
                    });
                }
                catch (Exception ex)
                {
                    errorMessage = "Line " + lineNum + ": " + ex.Message;
                    return false;
                }
            }

            if (waypoints.Count == 0)
            {
                errorMessage = "No valid waypoint rows found in CSV.";
                return false;
            }

            return true;
        }
    }

    public sealed partial class GlTerrainWindow
    {
        public bool AssetFolderChanged { get; private set; }

        /// <summary>
        /// Builds the "Assets &amp; export" tab: choose data folder, asset
        /// diagnostics, model inspector, waypoint CSV export.
        /// </summary>
        public void ConnectAssetTools(string root, Func<string, bool> changeFolder, Func<string> diagnostics)
        {
            var tab = new TabPage("Assets & export");
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(5) };
            tab.Controls.Add(flow);
            documentTabs.TabPages.Add(tab);

            var folder = new Button { Text = "Choose game data folder…", AutoSize = true };
            var report = new Button { Text = "Asset diagnostics…", AutoSize = true };
            var export = new Button { Text = "Export waypoints CSV…", AutoSize = true, Enabled = false };
            var import = new Button { Text = "Import waypoints CSV…", AutoSize = true, Enabled = false };
            var exportHm = new Button { Text = "Export heightmap PNG…", AutoSize = true };
            var importHm = new Button { Text = "Import heightmap PNG…", AutoSize = true };
            var campaign = new Button { Text = "Campaign (levels.txt)…", AutoSize = true };

            flow.Controls.AddRange(new Control[] { folder, campaign, report, export, import, exportHm, importHm });
            flow.Controls.Add(new Label { Text = "Data: " + root, AutoSize = true });

            Action update = () =>
            {
                var draft = Preview.SelectedDraft();
                bool hasSingle = Preview.SelectedObjects.Length == 1 && !Preview.PlacementPending;
                bool hasAny = Preview.SelectedObjects.Length >= 1 && !Preview.PlacementPending;
                export.Enabled = hasSingle && draft != null && draft.Route.Count > 0;
                import.Enabled = hasAny;
            };
            Preview.SelectionChanged += (s, e) => update();
            update();

            export.Click += (s, e) => TriggerExportRouteCsv();
            import.Click += (s, e) => TriggerImportRouteCsv();
            exportHm.Click += (s, e) => ExportHeightmapDialog();
            importHm.Click += (s, e) => ImportHeightmapDialog();
            campaign.Click += (s, e) => OpenCampaignManager();

            folder.Click += (s, e) =>
            {
                if (!FolderPicker.ShowDialog(
                    this,
                    "Choose the game's data folder (objects, models, maps, textures)",
                    root,
                    out string pickedFolder))
                    return;

                try
                {
                    Validate();
                    if (!changeFolder(pickedFolder)) return;
                    AssetFolderChanged = true;
                    NextMapCreated = true;
                    Close();
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Could not change data folder");
                }
            };

            report.Click += (s, e) =>
            {
                try
                {
                    string text = diagnostics()
                        + "\r\n\r\n3D preview: " + Preview.SceneryCount + " objects; "
                        + Preview.MarkerCount + " fallback markers.\r\n"
                        + string.Join("\r\n", Preview.SceneryReport.ToArray())
                        + "\r\n\r\nReports loaded assets and preview fallbacks; this is not a " +
                          "gameplay compatibility check. Use Check map for map-wide validation.";

                    using (var form = new Form
                    {
                        Text = "Asset diagnostics",
                        Width = 780,
                        Height = 530,
                        MinimumSize = new Size(500, 300),
                        StartPosition = FormStartPosition.CenterParent,
                    })
                    {
                        form.Controls.Add(new TextBox
                        {
                            Dock = DockStyle.Fill,
                            Multiline = true,
                            ReadOnly = true,
                            ScrollBars = ScrollBars.Both,
                            WordWrap = false,
                            Text = text,
                        });
                        var close = new Button { Text = "Close", Dock = DockStyle.Bottom, DialogResult = DialogResult.Cancel };
                        form.Controls.Add(close);
                        form.CancelButton = close;
                        form.ShowDialog(this);
                    }
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Asset diagnostics");
                }
            };
        }
    }

    public partial class Studio
    {
        /// <summary>
        /// Swaps the loaded asset folder. On failure, restores the previous
        /// folder and re-throws.
        /// </summary>
        private bool ChangeWorkspaceAssets(string path)
        {
            string previous = assets.Root;

            if (string.Equals(
                    System.IO.Path.GetFullPath(path).TrimEnd('\\'),
                    System.IO.Path.GetFullPath(previous).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase))
                return false;

            // Validate definitions and construct a disposable preview before
            // touching current assets.
            using (var candidate = new Assets()) candidate.Open(path);
            using (var candidate = new GlTerrainWindow(map, file, path, environmentOverride)) { }

            try
            {
                LoadAssets(path);
                RefreshAll(true);
            }
            catch
            {
                LoadAssets(previous);
                RefreshAll(true);
                throw;
            }

            return true;
        }

        private string WorkspaceAssetReport()
        {
            return "Data folder: " + assets.Root + "\r\n"
                 + assets.Definitions.Count + " object definitions loaded.\r\n\r\n"
                 + (assets.Warnings.Count == 0
                        ? "No asset errors recorded by the 2D asset loader."
                        : string.Join("\r\n", assets.Warnings.ToArray()));
        }
    }
}