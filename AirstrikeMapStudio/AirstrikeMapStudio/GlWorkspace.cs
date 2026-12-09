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
        private SplitContainer workspaceSplit;
        private ToolStripMenuItem menuToggleInspector;
        private ToolStripMenuItem menuCorridorScroll;
        private ToolStripMenuItem menuUpdateBadge;
        private LightingPreviewDialog lightingTunerWindow;
        private ReleaseInfo cachedAvailableUpdate;
        private bool startupUpdateCheckScheduled;
        private Timer corridorScrollTimer;
        private DateTime corridorScrollLastTick;
        private SplitContainer inspectorDetailsSplit;

        public bool CorridorScrollActive => corridorScrollTimer != null && corridorScrollTimer.Enabled;

        public void ToggleCorridorScroll()
        {
            if (Preview == null || Preview.Map == null) return;
            if (corridorScrollTimer == null)
            {
                corridorScrollTimer = new Timer { Interval = 30 };
                corridorScrollTimer.Tick += (s, e) =>
                {
                    if (IsDisposed || Preview == null || Preview.Map == null)
                    {
                        corridorScrollTimer.Stop();
                        return;
                    }
                    var now = DateTime.UtcNow;
                    double dt = Math.Min(0.1, (now - corridorScrollLastTick).TotalSeconds);
                    corridorScrollLastTick = now;

                    // Real AirStrike 3D scroll speed: 42 world units/sec (1.05 tiles/sec)
                    double tilesPerSec = 42.0 / MapWorld.TileSize;
                    double nextY = Preview.CenterY + tilesPerSec * dt;
                    double maxY = Math.Max(0, Preview.Map.Height - 2);
                    if (nextY >= maxY)
                    {
                        Preview.CenterY = maxY;
                        corridorScrollTimer.Stop();
                        if (menuCorridorScroll != null) menuCorridorScroll.Checked = false;
                        ShowToast("Corridor Scroll Preview reached end of map.");
                    }
                    else
                    {
                        Preview.CenterY = nextY;
                    }
                    Preview.Invalidate();
                };
                Disposed += (s, e) => corridorScrollTimer?.Dispose();
            }

            if (corridorScrollTimer.Enabled)
            {
                corridorScrollTimer.Stop();
                if (menuCorridorScroll != null) menuCorridorScroll.Checked = false;
                ShowToast("Corridor Scroll Preview paused.");
            }
            else
            {
                corridorScrollLastTick = DateTime.UtcNow;
                corridorScrollTimer.Start();
                if (menuCorridorScroll != null) menuCorridorScroll.Checked = true;
                ShowToast("▶ Corridor Scroll Preview running (42 u/s — press F8 to pause).");
            }
        }

        private void OpenQuickStartGuide()
        {
            using (var dlg = new QuickStartDialog(
                onOpenMap: () => OpenDocument(),
                onNewMap: () => NewDocument(),
                onOpenScriptStudio: () => OpenScriptInspector(),
                onOpenLighting: () => OpenLightingTuner(),
                onOpenPalette: () => OpenCommandPalette()))
            {
                dlg.ShowDialog(this);
            }
        }

        public void QuickTestFromCamera()
        {
            if (Preview == null) return;
            string dataRoot = inspectorAssets?.Root ?? "";
            if (string.IsNullOrWhiteSpace(dataRoot) || !Directory.Exists(dataRoot))
            {
                ShowToast("Choose a valid game data folder first.");
                return;
            }
            if (string.IsNullOrWhiteSpace(currentDocumentPath) || !File.Exists(currentDocumentPath))
            {
                ShowToast("Save the map first before playtesting from camera.");
                return;
            }
            if (documentDirty != null && documentDirty())
            {
                SaveDocument(false);
            }

            int missionSlot = -1;
            string levelsPath = Path.Combine(dataRoot, "maps", "levels.txt");
            if (File.Exists(levelsPath))
            {
                try
                {
                    var doc = new MissionDocument(levelsPath);
                    string fullOpen = Path.GetFullPath(currentDocumentPath);
                    for (int i = 0; i < doc.Entries.Count; i++)
                    {
                        string rel = MissionPreset.Quoted(doc.Entries[i].Block, "map");
                        if (!string.IsNullOrEmpty(rel) && string.Equals(MissionSettings.FullPath(dataRoot, rel), fullOpen, StringComparison.OrdinalIgnoreCase))
                        {
                            missionSlot = i;
                            break;
                        }
                    }
                }
                catch (Exception ex) { AppLog.Warn(ex); }
            }

            if (missionSlot < 0)
            {
                ShowToast("Map is not assigned in levels.txt — opening Test Mission dialog…");
                menuTestMission?.PerformClick();
                return;
            }

            var camGrid = new PointF((float)Preview.CenterX, (float)Preview.CenterY);
            var proc = TestGameLauncher.LaunchProcess(dataRoot, null, out string msg, missionSlot, godMode: true, startGrid: camGrid);
            if (proc != null)
                ShowToast($"▶ Launching OpenAirStrike at camera ({camGrid.X:0.#}, {camGrid.Y:0.#}) [God Mode]…");
            else
                MessageBox.Show(this, msg ?? "Could not launch OpenAirStrike.", "Test From Camera", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public void OpenCommandPalette()
        {
            var commands = new List<EditorCommandItem>
            {
                new EditorCommandItem("File", "New Blank Map…", "Ctrl+N", "Create a new empty AirStrike 3D map.", () => NewDocument()),
                new EditorCommandItem("File", "Open Map (.hsc)…", "Ctrl+O", "Open an existing .hsc map file.", () => OpenDocument()),
                new EditorCommandItem("File", "Save Map", "Ctrl+S", "Save current map changes.", () => SaveDocument(false)),
                new EditorCommandItem("File", "Save Map As…", "Ctrl+Shift+S", "Save a copy of the map to a new file.", () => SaveDocument(true)),
                new EditorCommandItem("Test", "Test Mission (Playtest)", "F6", "Open Test Mission runner (OpenAirStrike / Original Trilogy).", () => menuTestMission?.PerformClick()),
                new EditorCommandItem("Test", "Test Mission From Camera Here", "Shift+F6", "Launch OpenAirStrike immediately at current 3D camera position with God Mode.", () => QuickTestFromCamera()),
                new EditorCommandItem("Test", "Verify Map Integrity (Headless)", "F7", "Run sub-second headless OpenAirStrike simulation audit.", () => menuVerifyMap?.PerformClick()),
                new EditorCommandItem("Atmosphere", "Live Lighting, Fog & Water Tuner…", "", "Tune fog, sun color/direction, ambient tint, night mode, and water Z at 60 FPS.", () => OpenLightingTuner()),
                new EditorCommandItem("Campaign", "Campaign & Levels Manager (levels.txt)…", "", "Reorder, add, clone, delete, audit missions and edit story briefings.", () => OpenCampaignManager()),
                new EditorCommandItem("Map", "Mission Settings…", "F4", "Edit full levels.txt environment properties.", () => menuMissionSettings?.PerformClick()),
                new EditorCommandItem("Map", "Resize Map…", "", "Expand or crop the map grid dimensions.", () => menuResizeMap?.PerformClick()),
                new EditorCommandItem("Map", "Encounter & Pacing Stats…", "", "Inspect enemy density along the Y-corridor with click-to-jump.", () => OpenEncounterStats()),
                new EditorCommandItem("Map", "Copy Terrain & Tile Region at Camera…", "", "Copy a grid patch of heights and/or tiles centered on the camera.", () => PromptCopyTerrainRegion()),
                new EditorCommandItem("Map", "Check Map / Diagnostics…", "F5", "Audit missing models, scripts, routes, and out-of-bounds units.", () => menuMapChecks?.PerformClick()),
                new EditorCommandItem("Edit", "Find Placed Objects…", "Ctrl+F", "Search placed units by name, script override, drop item, or position.", () => OpenFindPlacedObjects()),
                new EditorCommandItem("Edit", "Mirror Selection Horizontally", "Ctrl+Alt+H", "Flip selected objects and routes across the X axis.", () => Preview.MirrorGroup(horizontal: true, routes: Preview.MoveRoutes)),
                new EditorCommandItem("Edit", "Mirror Selection Vertically", "Ctrl+Alt+V", "Flip selected objects and routes across the Y axis.", () => Preview.MirrorGroup(horizontal: false, routes: Preview.MoveRoutes)),
                new EditorCommandItem("Edit", "Save Selection as Prefab Stamp…", "", "Save selected formation (including routes & facing) as .as3dstamp.", () => SaveSelectionAsPrefab()),
                new EditorCommandItem("Edit", "Place Prefab Stamp at Camera…", "", "Stamp a saved .as3dstamp formation at camera center.", () => PlacePrefabAtCamera()),
                new EditorCommandItem("View", "Corridor Scroll Preview (Play / Pause)", "F8", "Scroll camera up the map at AirStrike's real 42 u/s speed.", () => ToggleCorridorScroll()),
                new EditorCommandItem("View", "Toggle Inspector Panel", "F9", "Collapse or restore the right-hand Inspector / Palette sidebar.", () => ToggleInspector()),
                new EditorCommandItem("View", "Toggle Dark Mode Theme", "", "Switch between Dark Mode and classic Light Mode.", () => ApplyTheme(!DarkModeEnabled)),
                new EditorCommandItem("View", "Reset Camera Angle", "Home", "Reset 3D camera pitch, heading, and zoom distance.", () => { Preview.Pitch = 45; Preview.Heading = -90; Preview.Distance = 270 / Math.Sin(Math.PI / 4); Preview.Invalidate(); }),
                new EditorCommandItem("Tools", "Script Studio (.scr IDE)…", "Ctrl+Alt+S", "Open the built-in .scr decompiler, compiler, and IntelliSense IDE.", () => OpenScriptInspector()),
                new EditorCommandItem("Tools", "Model Inspector…", "", "Inspect 3D .mdl meshes and skins.", () => LaunchModelTool()),
                new EditorCommandItem("Help", "Quick-Start Guide…", "", "3-step beginner workflow and essential controls cheat sheet.", () => OpenQuickStartGuide()),
                new EditorCommandItem("Help", "Keyboard Shortcuts & Full Guide", "F1", "Searchable hotkeys and workspace manual.", () => EditorHelp.Show(this)),
                new EditorCommandItem("Help", "Check for Updates…", "", "Check GitHub Releases for a newer version of AirStrike Map Studio.", () => CheckForUpdatesInteractive()),
            };

            using (var dlg = new CommandPaletteDialog(commands))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedCommand?.Execute != null)
                {
                    dlg.SelectedCommand.Execute();
                }
            }
        }

        private void OpenLightingTuner()
        {
            if (Preview == null) return;
            if (lightingTunerWindow != null && !lightingTunerWindow.IsDisposed)
            {
                lightingTunerWindow.BringToFront();
                lightingTunerWindow.Activate();
                return;
            }
            string dataRoot = inspectorAssets?.Root ?? "";
            lightingTunerWindow = new LightingPreviewDialog(Preview, dataRoot, currentDocumentPath, msg => ShowToast(msg));
            lightingTunerWindow.Location = new Point(
                Math.Max(20, Right - lightingTunerWindow.Width - 36),
                Math.Max(40, Top + 96));
            lightingTunerWindow.FormClosed += (s, e) => lightingTunerWindow = null;
            lightingTunerWindow.Show(this);
        }

        private void OpenCampaignManager()
        {
            string dataRoot = inspectorAssets?.Root ?? "";
            if (string.IsNullOrWhiteSpace(dataRoot) || !File.Exists(Path.Combine(dataRoot, "maps", "levels.txt")))
            {
                MessageBox.Show(this, "Could not find data\\maps\\levels.txt in the active game data folder.", "Campaign Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                using (var dlg = new CampaignManagerDialog(dataRoot, currentDocumentPath, path => OpenDocumentByPath(path)))
                {
                    dlg.ShowDialog(this);
                    if (dlg.SavedCampaign)
                        ShowToast("✔ Campaign saved to maps\\levels.txt.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open Campaign Manager:\n\n" + ex.Message, "Campaign Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenEncounterStats()
        {
            if (Preview == null || Preview.Map == null) return;
            using (var dlg = new EncounterStatsDialog(Preview.Map, inspectorAssets, y =>
            {
                Preview.CenterY = Math.Max(0, Math.Min(Preview.Map.Height, y));
                Preview.Invalidate();
                ShowToast($"Jumped camera to Y = {y}.");
            }))
            {
                dlg.ShowDialog(this);
            }
        }

        private void PromptCopyTerrainRegion()
        {
            if (Preview == null || Preview.Map == null) return;
            using (var dlg = new Form
            {
                Text = "Copy Terrain & Tile Region",
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(300, 145),
                Font = EditorTheme.UiRegular,
            })
            {
                var lbl = new Label { Text = "Patch size (grid cells centered on camera):", Left = 14, Top = 14, AutoSize = true };
                var lblW = new Label { Text = "Width:", Left = 14, Top = 46, AutoSize = true };
                var numW = new NumericUpDown { Left = 68, Top = 42, Width = 64, Minimum = 1, Maximum = Math.Max(1, Preview.Map.Width), Value = Math.Min(8, Math.Max(1, Preview.Map.Width)) };
                var lblH = new Label { Text = "Height:", Left = 148, Top = 46, AutoSize = true };
                var numH = new NumericUpDown { Left = 206, Top = 42, Width = 64, Minimum = 1, Maximum = Math.Max(1, Preview.Map.Height), Value = Math.Min(8, Math.Max(1, Preview.Map.Height)) };
                var ok = new Button { Text = "Copy Region", DialogResult = DialogResult.OK, Left = 112, Top = 96, Width = 92, Height = 28 };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 212, Top = 96, Width = 72, Height = 28 };
                dlg.Controls.AddRange(new Control[] { lbl, lblW, numW, lblH, numH, ok, cancel });
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                EditorTheme.ApplyToDialog(dlg);

                if (dlg.ShowDialog(this) == DialogResult.OK)
                    Preview.CopyTerrainRegionAtCamera((int)numW.Value, (int)numH.Value);
            }
        }

        public bool InspectorVisible => workspaceSplit == null || !workspaceSplit.Panel2Collapsed;

        public void ToggleInspector()
        {
            if (workspaceSplit == null || workspaceSplit.IsDisposed) return;
            workspaceSplit.Panel2Collapsed = !workspaceSplit.Panel2Collapsed;
            if (menuToggleInspector != null) menuToggleInspector.Checked = !workspaceSplit.Panel2Collapsed;
            Preview?.Invalidate();
            ShowToast(workspaceSplit.Panel2Collapsed
                ? "Inspector hidden (press F9 to restore)."
                : "Inspector shown.");
        }
        private Panel routeBanner;
        private Button routeBannerAddBtn;
        private bool userForcedRouteCollapse;
        private int lastInspectedIndex = -1;

        private Label selectionHeaderTitle;
        private Label selectionHeaderSub;
        private Button headerDupBtn;
        private Button headerDelBtn;
        private Button headerDeselBtn;
        private Button headerScriptBtn;
        private Button headerModelBtn;
        private CheckBox toolbarGizmoCheck;
        private CheckBox toolbarGridSnapCheck;
        private Label modeBadge;
        private Label cursorCoordLabel;
        private Timer toastTimer;
        private string activeToastText;
        private TableLayoutPanel workspaceStatusStrip;
        private ToolTip ribbonToolTip;

        private void SetRibbonTip(Control control, string tip)
        {
            if (control == null || string.IsNullOrEmpty(tip)) return;
            if (ribbonToolTip == null)
            {
                ribbonToolTip = new ToolTip { InitialDelay = 350, ReshowDelay = 150, AutoPopDelay = 7000 };
                Disposed += (s, e) => ribbonToolTip?.Dispose();
            }
            ribbonToolTip.SetToolTip(control, tip);
        }

        /// <summary>
        /// Rebuilds the 3D workspace layout: removes the flat toolbar,
        /// creates the tab strip, splits the client into tabs / workspace /
        /// status, and adds the object browser to the right-hand panel.
        /// </summary>
        private void ArrangeWorkspace(FlowLayoutPanel oldBar, Panel inspector)
        {
            SuspendLayout();

            var tabs = new TabControl { Dock = DockStyle.Top, Height = 74 };
            var editing = new TabPage("Objects & selection");
            var viewing = new TabPage("View & camera");
            tabs.TabPages.Add(editing);
            documentTabs = tabs;

            var editFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(4, 3, 4, 2) };
            var viewFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(4, 3, 4, 2) };
            editing.Controls.Add(editFlow);
            viewing.Controls.Add(viewFlow);

            PopulateEditingAndViewingFlows(oldBar, editFlow, viewFlow);

            OrganizeEditingTools(tabs, editFlow);
            SetupSculptTab(tabs);
            SetupTileTab(tabs);
            tabs.TabPages.Add(viewing);

            Controls.Remove(Preview);
            Controls.Remove(inspector);

            var workspace = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Size = new Size(Math.Max(700, ClientSize.Width), Math.Max(350, ClientSize.Height - 145)),
                SplitterWidth = 7,
                FixedPanel = FixedPanel.Panel2,
            };
            workspaceSplit = workspace;
            workspace.Panel1MinSize = 300;
            workspace.Panel2MinSize = 270;
            workspace.SplitterDistance = Math.Max(300, workspace.Width - 430);
            workspace.Panel1.Controls.Add(Preview);
            inspector.Dock = DockStyle.Fill;
            workspace.Panel2.Controls.Add(inspector);
            SetupObjectBrowser(workspace.Panel2, inspector);
            BuildInspectorPanel(inspector);

            Controls.Clear();
            BuildMainMenu();

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            tabs.Dock = DockStyle.Fill;
            tabs.Margin = workspace.Margin = Padding.Empty;

            documentPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 1,
                Margin = Padding.Empty,
                Visible = true,
            };
            documentBar = new FlowLayoutPanel { Dock = DockStyle.Fill, Visible = true };
            documentPanel.Controls.Add(documentBar, 0, 0);

            var statusStrip = BuildWorkspaceStatusStrip();

            layout.Controls.Add(documentPanel, 0, 0);
            layout.Controls.Add(tabs, 0, 1);
            layout.Controls.Add(workspace, 0, 2);
            layout.Controls.Add(statusStrip, 0, 3);

            Controls.Add(layout);
            Controls.Add(mainMenuBar);
            AdaptToolbarHeight(layout, tabs);

            MinimumSize = new Size(800, 600);
            AttachFileDropHandlers(this);
            AttachFileDropHandlers(Preview);
            Shown += (s, e) => ScheduleStartupUpdateCheck();
            ResumeLayout(true);
        }

        private void AttachFileDropHandlers(Control target)
        {
            if (target == null) return;
            target.AllowDrop = true;
            target.DragEnter += HandleFileDragEnter;
            target.DragDrop += HandleFileDragDrop;
        }

        private void HandleFileDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Any(IsSupportedDropFile))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void HandleFileDragDrop(object sender, DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            string hsc = files.FirstOrDefault(f => string.Equals(Path.GetExtension(f), ".hsc", StringComparison.OrdinalIgnoreCase) && File.Exists(f));
            string scr = files.FirstOrDefault(f => string.Equals(Path.GetExtension(f), ".scr", StringComparison.OrdinalIgnoreCase) && File.Exists(f));

            if (!string.IsNullOrEmpty(hsc))
            {
                OpenDocumentByPath(hsc);
                if (!string.IsNullOrEmpty(scr))
                    OpenScriptStudio(scr);
                return;
            }

            if (!string.IsNullOrEmpty(scr))
            {
                OpenScriptStudio(scr);
                ShowToast("Opened script: " + Path.GetFileName(scr));
                return;
            }

            ShowToast("Unsupported file. Drop a .hsc map or .scr script.");
        }

        private static bool IsSupportedDropFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".hsc", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".scr", StringComparison.OrdinalIgnoreCase);
        }

        private void PopulateEditingAndViewingFlows(FlowLayoutPanel oldBar, FlowLayoutPanel editFlow, FlowLayoutPanel viewFlow)
        {
            var tools = new Control[oldBar.Controls.Count];
            oldBar.Controls.CopyTo(tools, 0);
            Controls.Remove(oldBar);

            bool camera = false;
            foreach (var c in tools)
            {
                if (c is Label && c.Text == "Center X / Y") camera = true;
                bool view = c.Text == "Mission fog" || c.Text == "Route" || camera;
                c.Margin = new Padding(4, 3, 4, 3);
                (view ? viewFlow : editFlow).Controls.Add(c);
            }
            oldBar.Dispose();

            var lightingButton = new Button { Text = "☀ Lighting && Fog…", AutoSize = true };
            lightingButton.Click += (s, e) => OpenLightingTuner();
            viewFlow.Controls.Add(lightingButton);

            var helpButton = new Button { Text = "Help (F1)", AutoSize = true };
            helpButton.Click += (s, e) => EditorHelp.Show(this);
            viewFlow.Controls.Add(helpButton);
            SetupNavigation(viewFlow);
            SetupPrecisionTools(editFlow);
            SetupArrangementTools(editFlow);

            var shared = new Button { Text = "Shared settings…", AutoSize = true, Enabled = false };
            shared.Click += (s, e) => EditSharedSettings();
            Preview.SelectionChanged += (s, e) => shared.Enabled = Preview.SelectedObjects.Length > 1 && !Preview.PlacementPending;
            editFlow.Controls.Add(shared);

            var instantClone = new Button { Text = "Clone +2,+2", AutoSize = true, Enabled = false };
            instantClone.Click += (s, e) => TriggerDuplicateOffset();
            Preview.SelectionChanged += (s, e) => instantClone.Enabled = Preview.SelectedObjects.Length > 0 && !Preview.PlacementPending;
            editFlow.Controls.Add(instantClone);

            var copyRoute = new Button { Text = "Copy Route", AutoSize = true, Enabled = false };
            copyRoute.Click += (s, e) => TriggerCopyRoute();
            Preview.SelectionChanged += (s, e) =>
            {
                var draft = Preview.SelectedDraft();
                copyRoute.Enabled = Preview.SelectedObjects.Length == 1 && draft != null && draft.Route.Count > 0;
            };
            editFlow.Controls.Add(copyRoute);

            var pasteRoute = new Button { Text = "Paste Route", AutoSize = true, Enabled = false };
            pasteRoute.Click += (s, e) => TriggerPasteRoute();
            Preview.SelectionChanged += (s, e) => pasteRoute.Enabled = Preview.SelectedObjects.Length == 1 && !Preview.PlacementPending;
            editFlow.Controls.Add(pasteRoute);

            var rotateRoute = new Button { Text = "Rotate route…", AutoSize = true, Enabled = false };
            rotateRoute.Click += (s, e) => RotateRouteDialog();
            Preview.SelectionChanged += (s, e) => rotateRoute.Enabled = Preview.HasRoutableSelection() && !Preview.PlacementPending;
            editFlow.Controls.Add(rotateRoute);

            var groupRotate = new Button { Text = "Rotate group…", AutoSize = true, Enabled = false };
            groupRotate.Click += (s, e) => RotateGroupDialog();
            Preview.SelectionChanged += (s, e) => groupRotate.Enabled = Preview.SelectedObjects.Length > 1 && !Preview.PlacementPending;
            editFlow.Controls.Add(groupRotate);

            var boxMode = new CheckBox { Text = "Box select", AutoSize = true };
            RegisterEditingCheck(boxMode, EditingMode.Box);
            editFlow.Controls.Add(boxMode);

            editFlow.Controls.Add(new Label
            {
                Text = "Ctrl: toggle group • Alt-click: overlapping objects • Use Delete / Ctrl+D to delete / duplicate",
                AutoSize = true,
                Padding = new Padding(0, 6, 0, 0),
            });
        }

        private void BuildInspectorPanel(Panel inspector)
        {
            var routePanel = (Panel)routeList.Parent;
            inspector.Controls.Clear();

            var selectionHeader = BuildSelectionHeader();
            var details = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Size = new Size(360, Math.Max(340, ClientSize.Height - 270)),
                SplitterWidth = 7,
                FixedPanel = FixedPanel.Panel2,
                Panel1MinSize = 80,
                Panel2MinSize = 120,
            };
            inspectorDetailsSplit = details;

            routeBanner = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                Padding = new Padding(4, 2, 4, 2),
                BackColor = Color.FromArgb(240, 244, 250),
                Visible = false,
            };
            routeBannerAddBtn = new Button
            {
                Dock = DockStyle.Fill,
                Text = "＋ Add Waypoint Route",
                Font = EditorTheme.UiCaptionBold,
                ForeColor = Color.FromArgb(30, 80, 160),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.System,
            };
            routeBannerAddBtn.Click += (s, e) =>
            {
                if (Preview.SelectedIndex < 0) return;
                userForcedRouteCollapse = false;
                var draft = Preview.SelectedDraft();
                if (draft.Route == null || draft.Route.Count == 0)
                    Preview.AddRouteWaypoint();
                SetWaypointPanelCollapsed(false);
            };
            routeBanner.Controls.Add(routeBannerAddBtn);

            details.Panel1.Controls.Add(routeBanner);
            details.Panel1.Controls.Add(objectProperties);
            routeBanner.SendToBack();
            routePanel.Dock = DockStyle.Fill;
            details.Panel2.Controls.Add(routePanel);

            details.SizeChanged += (s, e) =>
            {
                if (details.Panel2Collapsed) return;
                int totalHeight = details.Height;
                if (totalHeight <= details.Panel1MinSize + details.Panel2MinSize) return;
                int desired = Math.Max(details.Panel1MinSize, totalHeight - 200);
                int maxAllowed = totalHeight - details.Panel2MinSize;
                if (desired > details.Panel1MinSize && desired < maxAllowed)
                    details.SplitterDistance = desired;
            };

            inspector.Controls.Add(selectionHeader);
            inspector.Controls.Add(details);
            selectionHeader.SendToBack();

            Preview.SelectionChanged += (s, e) =>
            {
                if (Preview.SelectedIndex != lastInspectedIndex || Preview.SelectedObjects.Length > 1)
                {
                    userForcedRouteCollapse = false;
                    lastInspectedIndex = Preview.SelectedIndex;
                }
                UpdateAdaptiveInspector();
            };
            UpdateAdaptiveInspector();
        }

        private TableLayoutPanel BuildSelectionHeader()
        {
            var selectionHeader = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 62,
                RowCount = 2,
                ColumnCount = 2,
                Padding = new Padding(6, 4, 6, 2),
                Margin = Padding.Empty,
                BackColor = Color.FromArgb(246, 248, 251),
            };
            selectionHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            selectionHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            selectionHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            selectionHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            selectionHeaderTitle = new Label
            {
                Dock = DockStyle.Fill,
                Font = EditorTheme.UiMediumBold,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "No Selection",
            };

            var row0Tools = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                FlowDirection = FlowDirection.LeftToRight,
            };
            headerDupBtn = new Button { Text = "Clone", AutoSize = true, MinimumSize = new Size(54, 25), Margin = new Padding(1), Font = EditorTheme.Font("Segoe UI", 8.25f), Enabled = false };
            headerDelBtn = new Button { Text = "Del", AutoSize = true, MinimumSize = new Size(40, 25), Margin = new Padding(1), Font = EditorTheme.Font("Segoe UI", 8.25f), Enabled = false };
            headerDeselBtn = new Button { Text = "✕", Width = 28, Height = 25, Margin = new Padding(1), Font = EditorTheme.Font("Segoe UI", 8.25f, FontStyle.Bold), Enabled = false };
            SetRibbonTip(headerDupBtn, "Duplicate selected object(s) (Ctrl+D)");
            SetRibbonTip(headerDelBtn, "Delete selected object(s) (Delete)");
            SetRibbonTip(headerDeselBtn, "Clear selection (Esc)");
            row0Tools.Controls.AddRange(new Control[] { headerDupBtn, headerDelBtn, headerDeselBtn });

            selectionHeaderSub = new Label
            {
                Dock = DockStyle.Fill,
                Font = EditorTheme.UiSmall,
                ForeColor = SystemColors.GrayText,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Click an object in 3D view to inspect or edit.",
            };

            var row1Tools = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                FlowDirection = FlowDirection.LeftToRight,
            };
            headerScriptBtn = new Button { Text = "Script…", AutoSize = true, MinimumSize = new Size(58, 24), Margin = new Padding(1), Font = EditorTheme.UiSmall, Enabled = false };
            headerModelBtn = new Button { Text = "Model…", AutoSize = true, MinimumSize = new Size(58, 24), Margin = new Padding(1), Font = EditorTheme.UiSmall, Enabled = false };
            row1Tools.Controls.AddRange(new Control[] { headerScriptBtn, headerModelBtn });

            selectionHeader.Controls.Add(selectionHeaderTitle, 0, 0);
            selectionHeader.Controls.Add(row0Tools, 1, 0);
            selectionHeader.Controls.Add(selectionHeaderSub, 0, 1);
            selectionHeader.Controls.Add(row1Tools, 1, 1);

            var tip = new ToolTip();
            tip.SetToolTip(headerDupBtn, "Clone / duplicate selected object(s) (Ctrl+D)");
            tip.SetToolTip(headerDelBtn, "Delete selected object(s) (Del)");
            tip.SetToolTip(headerDeselBtn, "Deselect or cancel current placement (Esc)");
            tip.SetToolTip(headerScriptBtn, "Open script and definition inspector");
            tip.SetToolTip(headerModelBtn, "Open object model in AS3DModelTool");
            Disposed += (s, e) => tip.Dispose();

            headerDupBtn.Click += (s, e) => { Preview.ArmDuplicate(); Preview.Focus(); };
            headerDelBtn.Click += (s, e) => Preview.DeleteSelected();
            headerDeselBtn.Click += (s, e) =>
            {
                Preview.CancelPlacement();
                Preview.SetObjectSelection(new int[0]);
                Preview.Focus();
            };
            headerScriptBtn.Click += (s, e) => OpenScriptInspector();
            headerModelBtn.Click += (s, e) => LaunchModelTool();

            return selectionHeader;
        }

        private TableLayoutPanel BuildWorkspaceStatusStrip()
        {
            var statusStrip = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(6, 2, 8, 2),
                BackColor = Color.FromArgb(243, 244, 246),
            };
            statusStrip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statusStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            statusStrip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statusStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            workspaceStatusStrip = statusStrip;

            modeBadge = new Label
            {
                AutoSize = true,
                Font = EditorTheme.UiSmallBold,
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(6, 2, 6, 2),
                Margin = new Padding(0, 1, 8, 1),
                BackColor = Color.FromArgb(219, 234, 254),
                ForeColor = Color.FromArgb(30, 64, 175),
                Text = "SELECT",
            };

            status.Font = EditorTheme.UiCaption;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            status.Dock = DockStyle.Fill;
            status.Margin = Padding.Empty;

            cursorCoordLabel = new Label
            {
                AutoSize = true,
                MinimumSize = new Size(155, 0),
                Font = EditorTheme.MonoSmall,
                ForeColor = Color.FromArgb(71, 85, 105),
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(6, 2, 6, 0),
                Margin = new Padding(4, 0, 4, 0),
                Text = "Grid: —",
            };

            documentStatus = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight,
                Font = EditorTheme.UiCaption,
                ForeColor = Color.FromArgb(71, 85, 105),
                Margin = Padding.Empty,
            };

            statusStrip.Controls.Add(modeBadge, 0, 0);
            statusStrip.Controls.Add(status, 1, 0);
            statusStrip.Controls.Add(cursorCoordLabel, 2, 0);
            statusStrip.Controls.Add(documentStatus, 3, 0);

            toastTimer = new Timer { Interval = 3500 };
            toastTimer.Tick += (s, e) =>
            {
                toastTimer.Stop();
                activeToastText = null;
                documentNotice = "";
                RefreshDocumentTitle();
            };
            Disposed += (s, e) => toastTimer?.Dispose();

            Preview.SelectionChanged += (s, e) => UpdateModeBadge();
            Preview.ViewChanged += (s, e) => UpdateModeBadge();
            Preview.CursorGridChanged += (gx, gy, elev, isWater) =>
            {
                if (cursorCoordLabel == null || cursorCoordLabel.IsDisposed) return;
                cursorCoordLabel.Text = (gx < 0 || gy < 0)
                    ? "Grid: —"
                    : $"X:{gx} Y:{gy} Z:{elev}" + (isWater ? " (Water)" : "");
            };
            UpdateModeBadge();

            return statusStrip;
        }

        public void ShowToast(string message, bool isWarning = false)
        {
            if (IsDisposed || string.IsNullOrEmpty(message)) return;
            activeToastText = message;
            documentNotice = message;
            if (documentStatus != null && !documentStatus.IsDisposed)
            {
                documentStatus.Text = message;
                documentStatus.ForeColor = isWarning
                    ? (DarkModeEnabled ? Color.FromArgb(251, 191, 36) : Color.FromArgb(180, 83, 9))
                    : (DarkModeEnabled ? Color.FromArgb(74, 222, 128) : Color.FromArgb(22, 101, 52));
            }
            if (toastTimer != null)
            {
                toastTimer.Stop();
                toastTimer.Start();
            }
        }

        internal void UpdateModeBadge()
        {
            if (modeBadge == null || modeBadge.IsDisposed || Preview == null) return;

            if (Preview.PlacementPending)
            {
                string label = Preview.PendingClone >= 0 ? "DUPLICATE" : "PLACE";
                modeBadge.Text = $"{label}: {Preview.PendingName} (Shift+Click: Stamp)";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(21, 128, 61) : Color.FromArgb(220, 252, 231);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(22, 101, 52);
            }
            else if (Preview.TerrainMode)
            {
                modeBadge.Text = "TERRAIN SCULPT";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(180, 83, 9) : Color.FromArgb(254, 243, 199);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(146, 64, 14);
            }
            else if (Preview.TileMode)
            {
                modeBadge.Text = "TILE PAINT";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(109, 40, 217) : Color.FromArgb(243, 232, 255);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(107, 33, 168);
            }
            else if (Preview.EditRoute)
            {
                modeBadge.Text = "ROUTE EDIT";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(3, 105, 161) : Color.FromArgb(224, 242, 254);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(3, 105, 161);
            }
            else if (Preview.BoxSelectMode)
            {
                modeBadge.Text = "BOX SELECT";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(185, 28, 28) : Color.FromArgb(254, 226, 226);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(153, 27, 27);
            }
            else if (Preview.MoveMode)
            {
                modeBadge.Text = "MOVE DRAG";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(161, 98, 7) : Color.FromArgb(254, 249, 195);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(133, 77, 14);
            }
            else
            {
                modeBadge.Text = "SELECT";
                modeBadge.BackColor = DarkModeEnabled ? Color.FromArgb(30, 64, 175) : Color.FromArgb(219, 234, 254);
                modeBadge.ForeColor = DarkModeEnabled ? Color.White : Color.FromArgb(30, 64, 175);
            }
        }

        public bool DarkModeEnabled { get; private set; }

        public void ApplyTheme(bool dark)
        {
            DarkModeEnabled = dark;
            EditorTheme.IsDarkMode = dark;
            EditorTheme.ApplyDarkTitleBar(this, dark);

            Color bgForm = dark ? Color.FromArgb(24, 30, 41) : SystemColors.Control;
            Color bgSurface = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 249, 250);
            Color bgInput = dark ? Color.FromArgb(15, 23, 42) : SystemColors.Window;
            Color bgButton = dark ? Color.FromArgb(51, 65, 85) : SystemColors.Control;
            Color fgPrimary = dark ? Color.FromArgb(226, 232, 240) : SystemColors.ControlText;
            Color fgMuted = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);

            BackColor = bgForm;
            ForeColor = fgPrimary;

            if (mainMenuBar != null)
            {
                mainMenuBar.BackColor = bgSurface;
                mainMenuBar.ForeColor = fgPrimary;
                foreach (ToolStripItem item in mainMenuBar.Items)
                {
                    if (item == menuQuickTest || item == menuUpdateBadge) continue;
                    item.ForeColor = fgPrimary;
                }
            }

            if (workspaceStatusStrip != null)
            {
                workspaceStatusStrip.BackColor = bgSurface;
                status.ForeColor = fgPrimary;
                if (cursorCoordLabel != null) cursorCoordLabel.ForeColor = fgMuted;
                if (documentStatus != null && string.IsNullOrEmpty(activeToastText))
                    documentStatus.ForeColor = fgMuted;
            }

            Action<Control> walk = null;
            walk = ctrl =>
            {
                if (ctrl == null || ctrl == Preview || ctrl == modeBadge || ctrl == mainMenuBar) return;

                if (ctrl is PropertyGrid pg)
                {
                    pg.ViewBackColor = bgInput;
                    pg.ViewForeColor = fgPrimary;
                    pg.LineColor = dark ? Color.FromArgb(51, 65, 85) : SystemColors.Control;
                    pg.CategoryForeColor = fgPrimary;
                    pg.HelpBackColor = bgSurface;
                    pg.HelpForeColor = fgPrimary;
                    pg.BackColor = bgSurface;
                }
                else if (ctrl is TabControl tc)
                {
                    EditorTheme.ApplyDarkTabControl(tc, dark);
                }
                else if (ctrl is ComboBox cb)
                {
                    cb.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                    cb.BackColor = bgInput;
                    cb.ForeColor = fgPrimary;
                }
                else if (ctrl is ListView lv)
                {
                    EditorTheme.ApplyDarkListView(lv, dark);
                }
                else if (ctrl is TextBox || ctrl is ListBox || ctrl is NumericUpDown)
                {
                    ctrl.BackColor = bgInput;
                    ctrl.ForeColor = fgPrimary;
                }
                else if (ctrl is Button btn)
                {
                    btn.BackColor = bgButton;
                    btn.ForeColor = fgPrimary;
                    btn.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                    if (dark) btn.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
                    EditorTheme.AttachDarkButtonPaint(btn);
                }
                else if (ctrl is TabPage || ctrl is Panel || ctrl is FlowLayoutPanel || ctrl is TableLayoutPanel || ctrl is SplitContainer)
                {
                    if (ctrl != routeBanner)
                        ctrl.BackColor = (ctrl == selectionHeaderTitle?.Parent) ? bgSurface : bgForm;
                    ctrl.ForeColor = fgPrimary;
                }
                else if (ctrl is Label || ctrl is CheckBox || ctrl is RadioButton)
                {
                    if (ctrl == selectionHeaderSub || ctrl == cursorCoordLabel)
                        ctrl.ForeColor = fgMuted;
                    else
                        ctrl.ForeColor = fgPrimary;
                }

                foreach (Control child in ctrl.Controls)
                    walk(child);
            };

            foreach (Control c in Controls)
                walk(c);

            RefreshEditingModeToggles();
            UpdateModeBadge();
            RefreshDocumentTitle();
        }

        internal void SelectTabByTitle(string title)
        {
            if (documentTabs == null) return;
            for (int i = 0; i < documentTabs.TabPages.Count; i++)
            {
                if (documentTabs.TabPages[i].Text.Equals(title, StringComparison.OrdinalIgnoreCase))
                {
                    documentTabs.SelectedIndex = i;
                    break;
                }
            }
        }

        private void BuildMainMenu()
        {
            mainMenuBar = new MenuStrip
            {
                Dock = DockStyle.Top,
                Font = EditorTheme.UiRegular,
                BackColor = Color.FromArgb(248, 249, 250),
                Padding = new Padding(6, 3, 6, 3),
            };

            BuildFileMenu();
            BuildEditMenu();

            menuMap = new ToolStripMenuItem("&Map");
            menuMissionSettings = new ToolStripMenuItem("&Mission Settings…", null, (s, e) => { }, Keys.F4);
            var itemCampaignMgr = new ToolStripMenuItem("&Campaign && Levels Manager (levels.txt)…", null, (s, e) => OpenCampaignManager());
            menuResizeMap = new ToolStripMenuItem("&Resize Map…");
            var itemEncounterStats = new ToolStripMenuItem("&Encounter && Pacing Stats…", null, (s, e) => OpenEncounterStats());
            var itemCopyRegion = new ToolStripMenuItem("Copy Terrain && Tile &Region at Camera…", null, (s, e) => PromptCopyTerrainRegion());
            var itemPasteRegion = new ToolStripMenuItem("&Paste Terrain && Tile Region at Camera", null, (s, e) => Preview.PasteTerrainRegionAtCamera(true, true)) { Enabled = false };
            var itemPasteHeights = new ToolStripMenuItem("Paste Terrain &Heights Only at Camera", null, (s, e) => Preview.PasteTerrainRegionAtCamera(true, false)) { Enabled = false };
            var itemPasteTiles = new ToolStripMenuItem("Paste &Tiles Only at Camera", null, (s, e) => Preview.PasteTerrainRegionAtCamera(false, true)) { Enabled = false };
            menuMapChecks = new ToolStripMenuItem("&Check Map / Diagnostics…", null, (s, e) => { }, Keys.F5);
            menuMap.DropDownOpening += (s, e) =>
            {
                bool hasRegion = Preview != null && Preview.HasCopiedTerrainRegion;
                string sz = hasRegion ? $" ({Preview.CopiedTerrainRegionSummary})" : "";
                itemPasteRegion.Enabled = hasRegion;
                itemPasteHeights.Enabled = hasRegion;
                itemPasteTiles.Enabled = hasRegion;
                itemPasteRegion.Text = "&Paste Terrain && Tile Region at Camera" + sz;
            };
            menuMap.DropDownItems.AddRange(new ToolStripItem[]
            {
                menuMissionSettings, itemCampaignMgr, menuResizeMap, new ToolStripSeparator(),
                itemCopyRegion, itemPasteRegion, itemPasteHeights, itemPasteTiles, new ToolStripSeparator(),
                itemEncounterStats, menuMapChecks
            });

            menuTools = new ToolStripMenuItem("&Tools");
            menuTestMission = new ToolStripMenuItem("&Test Mission (F6)", null, (s, e) => { }, Keys.F6);
            var itemTestFromCam = new ToolStripMenuItem("Test Mission &From Camera Here (Shift+F6)", null, (s, e) => QuickTestFromCamera(), Keys.Shift | Keys.F6);
            menuVerifyMap = new ToolStripMenuItem("&Verify Map Integrity [Headless] (F7)", null, (s, e) => { }, Keys.F7);
            var itemScriptStudio = new ToolStripMenuItem("&Script Studio…", null, (s, e) => OpenScriptInspector()) { ShortcutKeyDisplayString = "Ctrl+Alt+S" };
            var itemModelInspector = new ToolStripMenuItem("&Model Inspector…", null, (s, e) => LaunchModelTool());
            menuTools.DropDownItems.AddRange(new ToolStripItem[]
            {
                menuTestMission, itemTestFromCam, menuVerifyMap, new ToolStripSeparator(), itemScriptStudio, itemModelInspector
            });

            BuildViewMenu();

            menuHelp = new ToolStripMenuItem("&Help");
            menuHelp.DropDownItems.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem("&Command Palette…", null, (s, e) => OpenCommandPalette(), Keys.Control | Keys.P),
                new ToolStripMenuItem("&Quick-Start Guide…", null, (s, e) => OpenQuickStartGuide()),
                new ToolStripMenuItem("&Keyboard Shortcuts & Guide", null, (s, e) => EditorHelp.Show(this), Keys.F1),
                new ToolStripSeparator(),
                new ToolStripMenuItem("Check for &Updates…", null, (s, e) => CheckForUpdatesInteractive()),
                new ToolStripSeparator(),
                new ToolStripMenuItem("&About AirStrike 3D Map Studio", null, (s, e) => EditorHelp.ShowAbout(this)),
            });

            menuUpdateBadge = new ToolStripMenuItem("⬆ Update Available")
            {
                Alignment = ToolStripItemAlignment.Right,
                Font = EditorTheme.UiBold,
                BackColor = Color.FromArgb(219, 234, 254),
                ForeColor = Color.FromArgb(30, 64, 175),
                Margin = new Padding(4, 0, 4, 0),
                Visible = false,
            };
            menuUpdateBadge.Click += (s, e) =>
            {
                if (cachedAvailableUpdate != null)
                    ShowUpdateDialog(cachedAvailableUpdate);
                else
                    CheckForUpdatesInteractive();
            };

            menuQuickTest = new ToolStripMenuItem("▶ Test Mission (F6)")
            {
                Alignment = ToolStripItemAlignment.Right,
                Font = EditorTheme.UiBold,
                BackColor = Color.FromArgb(220, 252, 231),
                ForeColor = Color.FromArgb(22, 101, 52),
                Margin = new Padding(4, 0, 8, 0),
            };

            var menuQuickLighting = new ToolStripMenuItem("☀ Lighting")
            {
                Alignment = ToolStripItemAlignment.Right,
                Font = EditorTheme.UiBold,
                ForeColor = Color.FromArgb(30, 41, 59),
                Margin = new Padding(4, 0, 4, 0),
                ToolTipText = "Open Live Lighting & Atmosphere Tuner",
            };
            menuQuickLighting.Click += (s, e) => OpenLightingTuner();

            menuQuickSave = new ToolStripMenuItem("💾 Save (Ctrl+S)")
            {
                Alignment = ToolStripItemAlignment.Right,
                Font = EditorTheme.UiBold,
                ForeColor = Color.FromArgb(30, 41, 59),
                Margin = new Padding(4, 0, 4, 0),
            };
            menuQuickSave.Click += (s, e) => SaveDocument(false);

            mainMenuBar.Items.AddRange(new ToolStripItem[]
            {
                menuFile, menuEdit, menuMap, menuTools, menuView, menuHelp, menuQuickTest, menuQuickSave, menuQuickLighting, menuUpdateBadge
            });
            MainMenuStrip = mainMenuBar;
        }

        private void ScheduleStartupUpdateCheck()
        {
            if (startupUpdateCheckScheduled || IsDisposed) return;
            startupUpdateCheckScheduled = true;

            var delayTimer = new Timer { Interval = 3000 };
            Disposed += (s, e) => delayTimer.Dispose();
            delayTimer.Tick += async (s, e) =>
            {
                delayTimer.Stop();
                delayTimer.Dispose();
                if (IsDisposed) return;

                var result = await AppUpdater.CheckForUpdatesAsync();
                if (IsDisposed || !result.Success || !result.UpdateAvailable || result.LatestRelease == null)
                    return;

                cachedAvailableUpdate = result.LatestRelease;
                if (menuUpdateBadge != null)
                {
                    menuUpdateBadge.Text = $"⬆ Update {result.LatestRelease.TagName}";
                    menuUpdateBadge.Visible = true;
                }
                ShowToast($"Update {result.LatestRelease.TagName} available! Click '⬆ Update' or Help → Check for Updates.");
            };
            delayTimer.Start();
        }

        public async void CheckForUpdatesInteractive()
        {
            ShowToast("Checking GitHub for updates…");
            var result = await AppUpdater.CheckForUpdatesAsync();
            if (IsDisposed) return;

            if (!result.Success)
            {
                MessageBox.Show(
                    this,
                    "Could not check for updates right now.\n\n" + result.ErrorMessage,
                    "Check for Updates",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!result.UpdateAvailable || result.LatestRelease == null)
            {
                ShowToast($"AirStrike Map Studio v{AppUpdater.CurrentVersionString} is up to date.");
                MessageBox.Show(
                    this,
                    $"You are running the latest version of AirStrike Map Studio (v{AppUpdater.CurrentVersionString}).",
                    "Up to Date",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            cachedAvailableUpdate = result.LatestRelease;
            if (menuUpdateBadge != null)
            {
                menuUpdateBadge.Text = $"⬆ Update {result.LatestRelease.TagName}";
                menuUpdateBadge.Visible = true;
            }

            ShowUpdateDialog(result.LatestRelease);
        }

        private void ShowUpdateDialog(ReleaseInfo release)
        {
            using (var dlg = new UpdateDialog(release, AppUpdater.CurrentVersion, () => documentDirty != null && documentDirty()))
            {
                dlg.ShowDialog(this);
                if (dlg.UpdateInstalledAndRestarting)
                {
                    Application.Exit();
                }
            }
        }

        private void BuildFileMenu()
        {
            menuFile = new ToolStripMenuItem("&File");
            var itemNew = new ToolStripMenuItem("&New Map…", null, (s, e) => NewDocument(), Keys.Control | Keys.N);
            var itemOpen = new ToolStripMenuItem("&Open Map…", null, (s, e) => OpenDocument(), Keys.Control | Keys.O);
            menuRecentMaps = new ToolStripMenuItem("Recent &Maps");
            var itemSave = new ToolStripMenuItem("&Save Map", null, (s, e) => SaveDocument(false), Keys.Control | Keys.S);
            var itemSaveAs = new ToolStripMenuItem("Save Map &As…", null, (s, e) => SaveDocument(true), Keys.Control | Keys.Shift | Keys.S);
            var itemClose = new ToolStripMenuItem("&Close 3D View", null, (s, e) => Close(), Keys.Alt | Keys.F4);

            menuFile.DropDownOpening += (s, e) => PopulateRecentMapsMenu();
            menuFile.DropDownItems.AddRange(new ToolStripItem[]
            {
                itemNew, itemOpen, menuRecentMaps, new ToolStripSeparator(), itemSave, itemSaveAs, new ToolStripSeparator(), itemClose
            });
        }

        private void PopulateRecentMapsMenu()
        {
            menuRecentMaps.DropDownItems.Clear();
            if (RecentMaps == null || RecentMaps.Count == 0)
            {
                menuRecentMaps.DropDownItems.Add(new ToolStripMenuItem("(No recent maps)") { Enabled = false });
                return;
            }
            int n = 1;
            foreach (string path in RecentMaps.ToArray())
            {
                string captured = path;
                var entry = new ToolStripMenuItem($"&{n}. {Path.GetFileName(captured)}   ({Path.GetDirectoryName(captured) ?? ""})")
                {
                    ToolTipText = captured
                };
                entry.Click += (a, b) => OpenDocumentByPath(captured);
                menuRecentMaps.DropDownItems.Add(entry);
                n++;
            }
            menuRecentMaps.DropDownItems.Add(new ToolStripSeparator());
            menuRecentMaps.DropDownItems.Add(new ToolStripMenuItem("&Clear Recent Maps", null, (a, b) => RecentMaps.Clear()));
        }

        private void BuildEditMenu()
        {
            menuEdit = new ToolStripMenuItem("&Edit");
            var itemUndo = new ToolStripMenuItem("&Undo", null, (s, e) => Preview.HistoryMove(false), Keys.Control | Keys.Z);
            var itemRedo = new ToolStripMenuItem("&Redo", null, (s, e) => Preview.HistoryMove(true), Keys.Control | Keys.Y);
            var itemFindObjects = new ToolStripMenuItem("&Find Placed Objects…", null, (s, e) => OpenFindPlacedObjects(), Keys.Control | Keys.F);
            var itemMirrorH = new ToolStripMenuItem("Mirror Selection &Horizontally (X)", null, (s, e) => Preview.MirrorGroup(horizontal: true, routes: Preview.MoveRoutes), Keys.Control | Keys.Alt | Keys.H) { Enabled = false };
            var itemMirrorV = new ToolStripMenuItem("Mirror Selection &Vertically (Y)", null, (s, e) => Preview.MirrorGroup(horizontal: false, routes: Preview.MoveRoutes), Keys.Control | Keys.Alt | Keys.V) { Enabled = false };
            var itemSavePrefab = new ToolStripMenuItem("Save Selection as &Prefab Stamp…", null, (s, e) => SaveSelectionAsPrefab()) { Enabled = false };
            var itemPlacePrefab = new ToolStripMenuItem("&Place Prefab Stamp at Camera…", null, (s, e) => PlacePrefabAtCamera());
            menuDropTable = new ToolStripMenuItem("&Drop-Item Table…", null, (s, e) => EditDropTable());
            var itemShared = new ToolStripMenuItem("Shared &Settings…", null, (s, e) => EditSharedSettings()) { Enabled = false };

            menuEdit.DropDownOpening += (s, e) =>
            {
                if (undoCountProvider != null)
                {
                    int u = undoCountProvider();
                    string uLabel = CurrentUndoLabel;
                    itemUndo.Text = u > 0
                        ? (!string.IsNullOrEmpty(uLabel) ? $"&Undo {uLabel} ({u})" : $"&Undo ({u})")
                        : "&Undo";
                    itemUndo.Enabled = u > 0;
                }
                if (redoCountProvider != null)
                {
                    int r = redoCountProvider();
                    string rLabel = CurrentRedoLabel;
                    itemRedo.Text = r > 0
                        ? (!string.IsNullOrEmpty(rLabel) ? $"&Redo {rLabel} ({r})" : $"&Redo ({r})")
                        : "&Redo";
                    itemRedo.Enabled = r > 0;
                }
            };
            Preview.SelectionChanged += (s, e) =>
            {
                bool hasSel = Preview.SelectedObjects.Length > 0 && !Preview.PlacementPending;
                itemShared.Enabled = Preview.SelectedObjects.Length > 1 && !Preview.PlacementPending;
                itemMirrorH.Enabled = hasSel;
                itemMirrorV.Enabled = hasSel;
                itemSavePrefab.Enabled = hasSel;
            };

            menuEdit.DropDownItems.AddRange(new ToolStripItem[]
            {
                itemUndo, itemRedo, new ToolStripSeparator(),
                itemFindObjects, new ToolStripSeparator(),
                itemMirrorH, itemMirrorV, new ToolStripSeparator(),
                itemSavePrefab, itemPlacePrefab, new ToolStripSeparator(),
                itemShared, menuDropTable
            });
        }

        private string DefaultPrefabsDirectory()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prefabs");
            try { Directory.CreateDirectory(dir); } catch (Exception logEx) { AppLog.Warn(logEx); }
            return dir;
        }

        private void SaveSelectionAsPrefab()
        {
            if (Preview == null || Preview.SelectedObjects.Length == 0) return;
            using (var sfd = new SaveFileDialog
            {
                Title = "Save Selection as Prefab Stamp",
                Filter = "AirStrike Prefab Stamp (*.as3dstamp)|*.as3dstamp|All Files (*.*)|*.*",
                InitialDirectory = DefaultPrefabsDirectory(),
                FileName = "encounter_stamp.as3dstamp",
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string name = Path.GetFileNameWithoutExtension(sfd.FileName);
                    var stamp = Preview.CaptureSelectedPrefab(name);
                    File.WriteAllText(sfd.FileName, stamp.Serialize(), new System.Text.UTF8Encoding(false));
                    ShowToast($"✔ Saved prefab '{stamp.Name}' ({stamp.Entries.Count} object{(stamp.Entries.Count == 1 ? "" : "s")}).");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not save prefab stamp: " + ex.Message, "Save Prefab");
                }
            }
        }

        private void PlacePrefabAtCamera()
        {
            if (Preview == null) return;
            using (var ofd = new OpenFileDialog
            {
                Title = "Place Prefab Stamp at Camera Center",
                Filter = "AirStrike Prefab Stamp (*.as3dstamp)|*.as3dstamp|All Files (*.*)|*.*",
                InitialDirectory = DefaultPrefabsDirectory(),
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var stamp = PrefabStamp.Parse(File.ReadAllText(ofd.FileName, System.Text.Encoding.UTF8));
                    int tx = (int)Math.Round(Preview.CenterX);
                    int ty = (int)Math.Round(Preview.CenterY);
                    Preview.StampPrefabAt(stamp, tx, ty);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not place prefab stamp: " + ex.Message, "Place Prefab");
                }
            }
        }

        private void BuildViewMenu()
        {
            menuView = new ToolStripMenuItem("&View");
            var itemFit = new ToolStripMenuItem("&Focus Selection", null, (s, e) => Preview.FitNavigation(true), Keys.Control | Keys.Shift | Keys.F);
            var itemFitAll = new ToolStripMenuItem("Fit &Entire Map", null, (s, e) => Preview.FitNavigation(false));
            var itemTopDown = new ToolStripMenuItem("&Top-Down Camera", null, (s, e) => { Preview.Pitch = 85; Preview.Heading = -90; Preview.Invalidate(); });
            var itemResetCam = new ToolStripMenuItem("&Reset Camera Angle", null, (s, e) => { Preview.Pitch = 45; Preview.Heading = -90; Preview.Distance = 270 / Math.Sin(Math.PI / 4); Preview.Invalidate(); }) { ShortcutKeyDisplayString = "Home" };
            var itemCamPresets = new ToolStripMenuItem("In-Game &Camera Presets");
            for (int cm = 0; cm < 4; cm++)
            {
                int mode = cm;
                string[] names = { "Camera &1 — Steep (55°, h=270)", "Camera &2 — Default (45°, h=270)", "Camera &3 — Low (40°, h=270)", "Camera &4 — High Top (75°, h=370)" };
                itemCamPresets.DropDownItems.Add(new ToolStripMenuItem(names[mode], null, (s, e) =>
                {
                    string lbl = Preview.ApplyGameCameraPreset(mode);
                    ShowToast("✔ Applied " + lbl + ".");
                }));
            }
            menuCorridorScroll = new ToolStripMenuItem("Corridor &Scroll Preview (Play / Pause)", null, (s, e) => ToggleCorridorScroll(), Keys.F8)
            {
                Checked = false,
            };

            var itemToggleGrid = new ToolStripMenuItem("Toggle &Grid Snap", null, (s, e) =>
            {
                bool next = !Preview.GridSnap;
                Preview.GridSnap = next;
                if (toolbarGridSnapCheck != null && toolbarGridSnapCheck.Checked != next)
                    toolbarGridSnapCheck.Checked = next;
                ((ToolStripMenuItem)s).Checked = next;
                Preview.Invalidate();
            }) { Checked = Preview.GridSnap };

            var itemToggleRoute = new ToolStripMenuItem("Toggle &Route Display", null, (s, e) => Preview.SetRouteDisplayScope((Preview.RouteDisplayScope + 1) % 3));

            var itemToggleGizmo = new ToolStripMenuItem("Show 3D &Transform Gizmo", null, (s, e) =>
            {
                bool next = !Preview.ShowGizmo;
                Preview.ShowGizmo = next;
                if (toolbarGizmoCheck != null && toolbarGizmoCheck.Checked != next)
                    toolbarGizmoCheck.Checked = next;
                ((ToolStripMenuItem)s).Checked = next;
                Preview.Invalidate();
            }) { Checked = Preview.ShowGizmo };

            var itemToggleCorridor = new ToolStripMenuItem("Show &Encounter && Corridor Guide", null, (s, e) =>
            {
                bool next = !Preview.ShowEncounterOverlay;
                Preview.ShowEncounterOverlay = next;
                ((ToolStripMenuItem)s).Checked = next;
                Preview.Invalidate();
                ShowToast(next
                    ? "✔ Encounter & Corridor Guide ON (Cyan: corridor • Green: spawn • Red: despawn • Orange: wake-up)."
                    : "Encounter & Corridor Guide OFF.");
            }) { Checked = Preview.ShowEncounterOverlay };

            var itemToggleDark = new ToolStripMenuItem("&Dark Mode Theme", null, (s, e) =>
            {
                ApplyTheme(!DarkModeEnabled);
                ((ToolStripMenuItem)s).Checked = DarkModeEnabled;
                ShowToast(DarkModeEnabled ? "✔ Dark Mode enabled." : "✔ Light Mode enabled.");
            }) { Checked = DarkModeEnabled };

            menuToggleInspector = new ToolStripMenuItem("Show &Inspector Panel", null, (s, e) => ToggleInspector(), Keys.F9)
            {
                Checked = true,
            };

            menuView.DropDownOpening += (s, e) =>
            {
                itemToggleGrid.Checked = Preview.GridSnap;
                itemToggleGizmo.Checked = Preview.ShowGizmo;
                itemToggleCorridor.Checked = Preview.ShowEncounterOverlay;
                itemToggleDark.Checked = DarkModeEnabled;
                menuToggleInspector.Checked = InspectorVisible;
                menuCorridorScroll.Checked = CorridorScrollActive;
            };

            var itemLightingTuner = new ToolStripMenuItem("Live &Lighting && Atmosphere Tuner…", null, (s, e) => OpenLightingTuner());

            menuView.DropDownItems.AddRange(new ToolStripItem[]
            {
                itemFit, itemFitAll, new ToolStripSeparator(),
                itemTopDown, itemResetCam, itemCamPresets, menuCorridorScroll, itemLightingTuner, new ToolStripSeparator(),
                itemToggleGrid, itemToggleRoute, itemToggleGizmo, itemToggleCorridor, menuToggleInspector, itemToggleDark, new ToolStripSeparator(),
                new ToolStripMenuItem("Mode: Objects && Selection", null, (s, e) => SelectTabByTitle("Objects & selection")),
                new ToolStripMenuItem("Mode: Routes && Waypoints", null, (s, e) => SelectTabByTitle("Routes")),
                new ToolStripMenuItem("Mode: Terrain Sculpting", null, (s, e) => SelectTabByTitle("Terrain")),
                new ToolStripMenuItem("Mode: Tiles && Roads", null, (s, e) => SelectTabByTitle("Tiles & roads")),
                new ToolStripMenuItem("Mode: View && Camera", null, (s, e) => SelectTabByTitle("View & camera")),
                new ToolStripMenuItem("Mode: Assets && Export", null, (s, e) => SelectTabByTitle("Assets & export")),
            });
        }
    }

    public sealed partial class GlTerrainWindow
    {
        private TextBox objectSearch;
        private ComboBox objectCategory;
        private ListView placedObjects;
        private Label objectCount;
        private bool updatingObjects;

        internal TabControl sidebarTabs;
        internal TabPage paletteTab;
        private TextBox paletteSearch;
        private ComboBox paletteCategory;
        internal ListBox paletteList;
        private Label paletteCount;
        private PictureBox palettePreview;
        private Label paletteDetails;
        private Button palettePlaceBtn;
        private Button paletteReplaceBtn;
        private Button paletteCancelBtn;
        private Button palette3dBtn;
        private CheckBox paletteAutoArm;

        internal static string ObjectCategory(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.StartsWith("tank")) return "Tanks";
            if (n.StartsWith("helic") || n.StartsWith("plane") || n.StartsWith("boss")) return "Aircraft / Bosses";
            if (n.StartsWith("item") || n.StartsWith("bonus")) return "Pickups";
            if (n.StartsWith("ship") || n.StartsWith("cutter") || n.StartsWith("boat") || n.StartsWith("sub")
                || n.Contains("boat") || n.StartsWith("avianos") || n.StartsWith("lodka") || n.StartsWith("apl") || n.StartsWith("kater"))
                return "Ships";
            if (n.StartsWith("jeep") || n.StartsWith("truck") || n.StartsWith("rocketlauncher")
                || n.StartsWith("btr") || n.StartsWith("bike") || n.StartsWith("tyagach")
                || n.StartsWith("rl") || n.StartsWith("transport"))
                return "Vehicles / launchers";
            if (n.StartsWith("cannon") || n.StartsWith("turret") || n.StartsWith("gun") || n.StartsWith("pvo"))
                return "Turrets & cannons";
            if (n.StartsWith("dom") || n.StartsWith("build") || n.StartsWith("house")
                || n.StartsWith("tower") || n.StartsWith("factory") || n.StartsWith("hangar")
                || n.StartsWith("bridge") || n.StartsWith("zabor") || n.StartsWith("wall") || n.StartsWith("ruin"))
                return "Buildings & structures";
            if (n.StartsWith("tree") || n.StartsWith("palm") || n.StartsWith("bush")
                || n.StartsWith("flora") || n.StartsWith("stone") || n.StartsWith("rock") || n.StartsWith("kaktus"))
                return "Flora & nature";
            return "Other";
        }

        private bool refreshingPalette;

        /// <summary>
        /// Builds the "Object list" tab in the right-hand panel: search box,
        /// category filter, placed-object list, and status count.
        /// </summary>
        private void SetupObjectBrowser(Control host, Panel inspector)
        {
            host.Controls.Remove(inspector);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            sidebarTabs = tabs;
            var properties = new TabPage("Inspector");
            var objects = new TabPage("Objects");
            properties.Controls.Add(inspector);
            tabs.TabPages.Add(properties);

            SetupObjectPalette(tabs);
            tabs.TabPages.Add(objects);
            SetupMinimap(tabs);
            host.Controls.Add(tabs);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            objects.Controls.Add(layout);

            var searchHeader = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(2) };
            var clearFilters = new Button
            {
                Text = "Clear filters",
                Dock = DockStyle.Right,
                AutoSize = true,
                MinimumSize = new Size(88, 25),
                Margin = Padding.Empty,
                Font = EditorTheme.UiCaption,
            };
            searchHeader.Controls.Add(new Label
            {
                Text = "Search name or #number",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = EditorTheme.UiCaption,
            });
            searchHeader.Controls.Add(clearFilters);
            clearFilters.Click += (s, e) => { objectSearch.Clear(); objectCategory.SelectedIndex = 0; };
            layout.Controls.Add(searchHeader, 0, 0);

            objectSearch = new TextBox { Dock = DockStyle.Fill };
            layout.Controls.Add(objectSearch, 0, 1);

            objectCategory = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            objectCategory.Items.AddRange(new object[]
            {
                "All objects", "Tanks", "Aircraft / Bosses", "Vehicles / launchers",
                "Turrets & cannons", "Ships", "Buildings & structures", "Flora & nature",
                "Pickups", "Other",
            });
            objectCategory.SelectedIndex = 0;
            layout.Controls.Add(objectCategory, 0, 2);

            placedObjects = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = true,
            };
            placedObjects.Columns.Add("#", 42);
            placedObjects.Columns.Add("Object", 170);
            placedObjects.Columns.Add("X, Y", 70);
            layout.Controls.Add(placedObjects, 0, 3);

            objectCount = new Label { Dock = DockStyle.Fill, AutoSize = true, MinimumSize = new Size(0, 42) };
            layout.Controls.Add(objectCount, 0, 4);

            WireObjectBrowserEvents(tabs, properties, objects);
            RefreshObjectBrowser();
        }

        private void WireObjectBrowserEvents(TabControl tabs, TabPage properties, TabPage objects)
        {
            var objectSearchTimer = new Timer { Interval = 120 };
            objectSearchTimer.Tick += (s, e) => { objectSearchTimer.Stop(); RefreshObjectBrowser(); };
            Disposed += (s, e) => objectSearchTimer.Dispose();

            objectSearch.TextChanged += (s, e) => { objectSearchTimer.Stop(); objectSearchTimer.Start(); };
            objectSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down)
                {
                    if (objectSearchTimer.Enabled) { objectSearchTimer.Stop(); RefreshObjectBrowser(); }
                    if (placedObjects.Items.Count > 0)
                    {
                        placedObjects.Focus();
                        if (placedObjects.SelectedItems.Count == 0) placedObjects.Items[0].Selected = true;
                        e.Handled = true;
                    }
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    if (objectSearchTimer.Enabled) { objectSearchTimer.Stop(); RefreshObjectBrowser(); }
                    if (placedObjects.Items.Count > 0)
                    {
                        Preview.SelectListedObject((int)placedObjects.Items[0].Tag, focus: true);
                        Preview.Focus();
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    objectSearchTimer.Stop();
                    objectSearch.Clear();
                    RefreshObjectBrowser();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            objectCategory.SelectedIndexChanged += (s, e) => RefreshObjectBrowser();

            Action selectRows = () =>
            {
                if (updatingObjects) return;
                var ids = new List<int>(placedObjects.SelectedItems.Count);
                foreach (ListViewItem row in placedObjects.SelectedItems)
                    ids.Add((int)row.Tag);
                selectingFromObjectBrowser = true;
                try
                {
                    Preview.SetObjectSelection(ids.ToArray());
                }
                finally
                {
                    selectingFromObjectBrowser = false;
                }
                UpdateObjectCountLabel(placedObjects.Items.Count, Preview.PlacedObjectNames().Length, ids.Count, ids.Count);
            };
            placedObjects.MouseUp += (s, e) => selectRows();
            placedObjects.KeyUp += (s, e) => { if (e.KeyCode != Keys.ControlKey && e.KeyCode != Keys.ShiftKey) selectRows(); };
            placedObjects.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete && placedObjects.SelectedItems.Count > 0)
                {
                    Preview.DeleteSelected();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter && placedObjects.SelectedItems.Count > 0)
                {
                    Preview.SelectListedObject((int)placedObjects.SelectedItems[0].Tag, true);
                    tabs.SelectedTab = properties;
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            placedObjects.DoubleClick += (s, e) =>
            {
                if (placedObjects.SelectedItems.Count == 0) return;
                Preview.SelectListedObject((int)placedObjects.SelectedItems[0].Tag, true);
                tabs.SelectedTab = properties;
            };
            placedObjects.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || placedObjects.SelectedItems.Count == 0) return;
                int firstIdx = (int)placedObjects.SelectedItems[0].Tag;
                var menu = new ContextMenuStrip();
                menu.Items.Add("Focus in 3D view", null, (a, b) => Preview.SelectListedObject(firstIdx, true));
                menu.Items.Add("Inspect properties", null, (a, b) => { Preview.SelectListedObject(firstIdx, false); tabs.SelectedTab = properties; });
                menu.Items.Add("Select all of this type", null, (a, b) => Preview.SelectAllOfType(firstIdx));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Duplicate (Ctrl+D)", null, (a, b) => { Preview.ArmDuplicate(); Preview.Focus(); });
                menu.Items.Add("Delete (Del)", null, (a, b) => Preview.DeleteSelected());
                menu.Show(placedObjects, e.Location);
            };
            tabs.SelectedIndexChanged += (s, e) =>
            {
                if (tabs.SelectedTab == objects) RefreshObjectBrowser();
                else if (tabs.SelectedTab == properties) RefreshInspectorIfPending();
            };
            Preview.SelectionChanged += (s, e) =>
            {
                if (!selectingFromObjectBrowser && tabs.SelectedTab == objects)
                    RefreshObjectBrowser();
            };
        }

        private void SetupObjectPalette(TabControl tabs)
        {
            paletteTab = new TabPage("Palette");
            tabs.TabPages.Add(paletteTab);

            var mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 205));
            paletteTab.Controls.Add(mainLayout);

            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(2) };
            var browseModal = new Button { Text = "Dialog…", Dock = DockStyle.Right, AutoSize = true, MinimumSize = new Size(65, 25), Margin = Padding.Empty, Font = EditorTheme.UiCaption };
            browseModal.Click += (s, e) => { Preview.ChooseScenery(this); Preview.Focus(); };
            var clearFilters = new Button { Text = "Clear", Dock = DockStyle.Right, AutoSize = true, MinimumSize = new Size(55, 25), Margin = Padding.Empty, Font = EditorTheme.UiCaption };
            header.Controls.Add(new Label { Text = "Object Library", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = EditorTheme.UiCaptionBold });
            header.Controls.Add(clearFilters);
            header.Controls.Add(browseModal);
            mainLayout.Controls.Add(header, 0, 0);

            paletteSearch = new TextBox { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(paletteSearch, 0, 1);

            paletteCategory = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            paletteCategory.Items.AddRange(new object[]
            {
                "All categories", "Tanks", "Aircraft / Bosses", "Vehicles / launchers",
                "Turrets & cannons", "Ships", "Buildings & structures", "Flora & nature",
                "Pickups", "Other",
            });
            var sourceFiles = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in inspectorAssets.Definitions.Values)
            {
                if (!string.IsNullOrEmpty(d.Source))
                    sourceFiles.Add(Path.GetFileName(d.Source));
            }
            foreach (string src in sourceFiles)
                paletteCategory.Items.Add("File: " + src);
            paletteCategory.SelectedIndex = 0;
            mainLayout.Controls.Add(paletteCategory, 0, 2);

            var listPanel = new Panel { Dock = DockStyle.Fill };
            paletteList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Font = EditorTheme.UiMedium };
            paletteCount = new Label { Dock = DockStyle.Bottom, Height = 22, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            listPanel.Controls.Add(paletteList);
            listPanel.Controls.Add(paletteCount);
            mainLayout.Controls.Add(listPanel, 0, 3);

            mainLayout.Controls.Add(BuildPalettePreviewPanel(), 0, 4);
            WirePaletteEvents(tabs, clearFilters);
        }

        private Panel BuildPalettePreviewPanel()
        {
            var bottomPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(2) };
            var previewPanel = new Panel { Dock = DockStyle.Fill };
            palettePreview = new PictureBox
            {
                Dock = DockStyle.Left,
                Width = 95,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(24, 30, 38),
                BorderStyle = BorderStyle.FixedSingle,
            };
            paletteDetails = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 2, 2, 2),
                AutoEllipsis = true,
                Text = "Select an object to preview.",
            };
            previewPanel.Controls.Add(paletteDetails);
            previewPanel.Controls.Add(palettePreview);

            paletteAutoArm = new CheckBox
            {
                Text = "Auto-arm placement on select",
                Dock = DockStyle.Bottom,
                Height = 24,
                Checked = true,
                Margin = new Padding(2),
            };

            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 64, WrapContents = true, Padding = new Padding(2) };
            palettePlaceBtn = new Button { Text = "Place on map", AutoSize = true, Font = EditorTheme.UiBold };
            paletteReplaceBtn = new Button { Text = "Replace selected", AutoSize = true, Enabled = false };
            paletteCancelBtn = new Button { Text = "Cancel placement", AutoSize = true, Enabled = false };
            palette3dBtn = new Button { Text = "3D View…", AutoSize = true, Enabled = false };
            btnFlow.Controls.AddRange(new Control[] { palettePlaceBtn, paletteReplaceBtn, paletteCancelBtn, palette3dBtn });

            bottomPanel.Controls.Add(previewPanel);
            bottomPanel.Controls.Add(paletteAutoArm);
            bottomPanel.Controls.Add(btnFlow);
            return bottomPanel;
        }

        private int palettePreviewGen;
        private Timer paletteArmTimer;
        private string palettePendingArmName;

        private void UpdatePaletteSelection(TabControl tabs)
        {
            int gen = ++palettePreviewGen;
            string selected = paletteList.SelectedItem as string;
            if (string.IsNullOrEmpty(selected))
            {
                paletteArmTimer?.Stop();
                palettePendingArmName = null;
                palettePreview.Image = null;
                paletteDetails.Text = "Select an object to preview model & details.";
                palettePlaceBtn.Enabled = false;
                paletteReplaceBtn.Enabled = false;
                palette3dBtn.Enabled = false;
                return;
            }

            palettePlaceBtn.Enabled = true;
            paletteReplaceBtn.Enabled = Preview.SelectedObjects.Length > 0;

            if (inspectorAssets.TryGetCached(selected, out var cachedImg))
            {
                palettePreview.Image = cachedImg?.Image;
            }
            else
            {
                palettePreview.Image = null;
                string target = selected;
                inspectorAssets.GetAsync(target).ContinueWith(t =>
                {
                    if (t.IsFaulted || IsDisposed || !IsHandleCreated) return;
                    var img = t.Result?.Image;
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (!IsDisposed && gen == palettePreviewGen && palettePreview != null && !palettePreview.IsDisposed)
                                palettePreview.Image = img;
                        }));
                    }
                    catch (Exception logEx) { AppLog.Warn(logEx); }
                });
            }

            if (inspectorAssets.Definitions.TryGetValue(selected, out var def))
            {
                string srcFile = string.IsNullOrEmpty(def.Source) ? "(none)" : Path.GetFileName(def.Source);
                string flags = "";
                if (def.OnWater) flags += "FL_ONWATER ";
                if (def.Hidden) flags += "FL_NODRAW ";
                if (def.Additive) flags += "BLEND_ADD ";
                if (flags.Length == 0) flags = "(none)";

                paletteDetails.Text =
                    def.Name + "\r\n" +
                    "Category: " + ObjectCategory(def.Name) + "\r\n" +
                    "File: " + srcFile + " • Model: " + (def.Model.Length > 0 ? def.Model : "(none)") + "\r\n" +
                    "Flags: " + flags;
                palette3dBtn.Enabled = def.Model.Length > 0 && !def.Hidden && !def.Additive;
            }
            else
            {
                paletteDetails.Text = selected + "\r\nMap prototype (not found in .obj files).";
                palette3dBtn.Enabled = false;
            }

            if (paletteAutoArm.Checked && !refreshingPalette && tabs.SelectedTab == paletteTab)
            {
                palettePendingArmName = selected;
                if (paletteArmTimer == null)
                {
                    paletteArmTimer = new Timer { Interval = 150 };
                    paletteArmTimer.Tick += (s, e) =>
                    {
                        paletteArmTimer.Stop();
                        string toArm = palettePendingArmName;
                        if (string.IsNullOrEmpty(toArm) || IsDisposed || !paletteAutoArm.Checked || tabs.SelectedTab != paletteTab)
                            return;
                        try { Preview.ArmPlacement(toArm, -1); }
                        catch (Exception ex) { AppLog.Warn(ex); }
                    };
                    Disposed += (s, e) => paletteArmTimer?.Dispose();
                }
                paletteArmTimer.Stop();
                paletteArmTimer.Start();
            }
        }

        private void RefreshPaletteList(TabControl tabs)
        {
            refreshingPalette = true;
            try
            {
                string query = paletteSearch.Text.Trim();
                string cat = (string)paletteCategory.SelectedItem ?? "All categories";
                var allNames = Preview.SceneryLibrary();

                paletteList.BeginUpdate();
                try
                {
                    paletteList.Items.Clear();
                    int matched = 0;
                    foreach (string name in allNames)
                    {
                        if (cat != "All categories")
                        {
                            if (cat.StartsWith("File: "))
                            {
                                string targetFile = cat.Substring(6);
                                if (!inspectorAssets.Definitions.TryGetValue(name, out var d)
                                    || !string.Equals(Path.GetFileName(d.Source), targetFile, StringComparison.OrdinalIgnoreCase))
                                    continue;
                            }
                            else if (ObjectCategory(name) != cat)
                            {
                                continue;
                            }
                        }

                        if (query.Length > 0 && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        paletteList.Items.Add(name);
                        matched++;
                    }
                    paletteCount.Text = matched + " / " + allNames.Length + " objects • Double-click or select to place";
                }
                finally { paletteList.EndUpdate(); }

                if (paletteList.Items.Count > 0 && paletteList.SelectedIndex < 0)
                    paletteList.SelectedIndex = 0;
                else
                    UpdatePaletteSelection(tabs);
            }
            finally { refreshingPalette = false; }
        }

        private void ArmSelectedPaletteObject()
        {
            string selected = paletteList.SelectedItem as string;
            if (string.IsNullOrEmpty(selected)) return;
            try
            {
                Preview.ArmPlacement(selected, -1);
                Preview.Focus();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot place object");
            }
        }

        private void WirePaletteEvents(TabControl tabs, Button clearFilters)
        {
            paletteList.SelectedIndexChanged += (s, e) => UpdatePaletteSelection(tabs);
            paletteList.DoubleClick += (s, e) => ArmSelectedPaletteObject();
            palettePlaceBtn.Click += (s, e) => ArmSelectedPaletteObject();

            paletteReplaceBtn.Click += (s, e) =>
            {
                string selected = paletteList.SelectedItem as string;
                if (string.IsNullOrEmpty(selected)) return;
                try
                {
                    if (Preview.PlacementPending) Preview.CancelPlacement();
                    Preview.ReplaceSelected(selected);
                    Preview.Focus();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Cannot replace object");
                }
            };

            paletteCancelBtn.Click += (s, e) => { Preview.CancelPlacement(); Preview.Focus(); };
            palette3dBtn.Click += (s, e) =>
            {
                string selected = paletteList.SelectedItem as string;
                if (string.IsNullOrEmpty(selected)) return;
                try
                {
                    using (var viewer = new ModelViewer(inspectorAssets, selected))
                        viewer.ShowDialog(this);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "3D Model Preview");
                }
            };

            Preview.SelectionChanged += (s, e) =>
            {
                paletteCancelBtn.Enabled = Preview.PlacementPending;
                string selected = paletteList.SelectedItem as string;
                paletteReplaceBtn.Enabled = !string.IsNullOrEmpty(selected) && Preview.SelectedObjects.Length > 0;
            };

            var paletteSearchTimer = new Timer { Interval = 120 };
            paletteSearchTimer.Tick += (s, e) => { paletteSearchTimer.Stop(); RefreshPaletteList(tabs); };
            Disposed += (s, e) => paletteSearchTimer.Dispose();

            paletteSearch.TextChanged += (s, e) => { paletteSearchTimer.Stop(); paletteSearchTimer.Start(); };
            paletteSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down)
                {
                    if (paletteSearchTimer.Enabled) { paletteSearchTimer.Stop(); RefreshPaletteList(tabs); }
                    if (paletteList.Items.Count > 0)
                    {
                        paletteList.Focus();
                        if (paletteList.SelectedIndex < 0) paletteList.SelectedIndex = 0;
                        e.Handled = true;
                    }
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    if (paletteSearchTimer.Enabled) { paletteSearchTimer.Stop(); RefreshPaletteList(tabs); }
                    if (!string.IsNullOrEmpty(paletteList.SelectedItem as string))
                    {
                        ArmSelectedPaletteObject();
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    paletteSearchTimer.Stop();
                    paletteSearch.Clear();
                    RefreshPaletteList(tabs);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            paletteCategory.SelectedIndexChanged += (s, e) => RefreshPaletteList(tabs);
            clearFilters.Click += (s, e) => { paletteSearch.Clear(); paletteCategory.SelectedIndex = 0; };
            tabs.SelectedIndexChanged += (s, e) =>
            {
                if (tabs.SelectedTab == paletteTab && paletteList.Items.Count == 0)
                    RefreshPaletteList(tabs);
            };
            Shown += (s, e) => RefreshPaletteList(tabs);
        }

        private bool selectingFromObjectBrowser;

        private void UpdateObjectCountLabel(int shownCount, int totalCount, int selectedCount, int visibleSelected)
        {
            objectCount.Text =
                shownCount + " / " + totalCount + " objects • " +
                selectedCount + " selected" +
                (selectedCount > visibleSelected
                    ? " (" + (selectedCount - visibleSelected) + " hidden by filter)"
                    : "") +
                "\r\nCtrl-click selects a group. Double-click focuses. " +
                "Categories use names.";
        }

        private void RefreshObjectBrowser()
        {
            if (updatingObjects) return;
            updatingObjects = true;
            placedObjects.BeginUpdate();
            try
            {
                var names = Preview.PlacedObjectNames();
                string query = objectSearch.Text.Trim();
                string category = (string)objectCategory.SelectedItem;

                var rows = new System.Collections.Generic.List<ListViewItem>();
                for (int i = 0; i < names.Length; i++)
                {
                    if (category != "All objects" && ObjectCategory(names[i]) != category)
                        continue;
                    if (query.Length > 0
                        && names[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                        && ("#" + i) != query
                        && i.ToString() != query)
                        continue;

                    rows.Add(new ListViewItem(new[]
                    {
                        i.ToString(), names[i], Preview.PlacedObjectPosition(i),
                    }) { Tag = i });
                }

                // Reuse rows during selection-only updates; rebuilding here
                // disrupts double-clicks.
                bool same = rows.Count == placedObjects.Items.Count;
                for (int i = 0; same && i < rows.Count; i++)
                {
                    same = (int)rows[i].Tag == (int)placedObjects.Items[i].Tag
                        && rows[i].SubItems[1].Text == placedObjects.Items[i].SubItems[1].Text
                        && rows[i].SubItems[2].Text == placedObjects.Items[i].SubItems[2].Text;
                }
                if (!same)
                {
                    placedObjects.Items.Clear();
                    placedObjects.Items.AddRange(rows.ToArray());
                }

                int visible = 0;
                ListViewItem reveal = null;
                var selected = Preview.SelectedObjects;
                var selectedSet = new HashSet<int>(selected);
                foreach (ListViewItem row in placedObjects.Items)
                {
                    bool shouldSelect = selectedSet.Contains((int)row.Tag);
                    if (row.Selected != shouldSelect)
                        row.Selected = shouldSelect;
                    if (shouldSelect)
                    {
                        visible++;
                        if (reveal == null || (int)row.Tag == Preview.SelectedIndex)
                            reveal = row;
                    }
                }
                if (reveal != null) reveal.EnsureVisible();

                UpdateObjectCountLabel(rows.Count, names.Length, selected.Length, visible);
            }
            finally
            {
                placedObjects.EndUpdate();
                updatingObjects = false;
            }
        }

        private bool routeBannerActive;
        internal bool IsWaypointPanelCollapsed => inspectorDetailsSplit != null && inspectorDetailsSplit.Panel2Collapsed;
        internal bool IsRouteBannerVisible => routeBanner != null && (routeBanner.Visible || routeBannerActive);

        private void SetWaypointPanelCollapsed(bool collapsed)
        {
            if (inspectorDetailsSplit == null || inspectorDetailsSplit.IsDisposed) return;

            if (collapsed)
            {
                inspectorDetailsSplit.Panel2Collapsed = true;
                bool hasSelection = Preview.SelectedIndex >= 0 && !Preview.PlacementPending;
                routeBannerActive = hasSelection;
                routeBanner.Visible = hasSelection;
                if (hasSelection)
                {
                    var draft = Preview.SelectedDraft();
                    int routeCount = (draft != null && draft.Route != null)
                        ? draft.Route.Count
                        : 0;
                    routeBannerAddBtn.Text = routeCount > 0
                        ? $"▲ Show Waypoints ({routeCount} pts)"
                        : "＋ Add Waypoint Route";
                }
            }
            else
            {
                routeBannerActive = false;
                routeBanner.Visible = false;
                inspectorDetailsSplit.Panel2Collapsed = false;

                int totalHeight = inspectorDetailsSplit.Height;
                int minP1 = inspectorDetailsSplit.Panel1MinSize;
                int minP2 = inspectorDetailsSplit.Panel2MinSize;
                if (totalHeight > minP1 + minP2)
                {
                    int desired = Math.Max(minP1, totalHeight - 200);
                    int maxAllowed = totalHeight - minP2;
                    if (desired > minP1 && desired < maxAllowed)
                        inspectorDetailsSplit.SplitterDistance = desired;
                }
            }
        }

        private void UpdateAdaptiveInspector()
        {
            UpdateSelectionHeader();

            if (inspectorDetailsSplit == null || inspectorDetailsSplit.IsDisposed) return;

            if (userForcedRouteCollapse)
            {
                SetWaypointPanelCollapsed(true);
                return;
            }

            bool hasRoute = false;
            var currentMap = Preview.CurrentMap;
            if (Preview.SelectedObjects.Length > 1)
            {
                if (currentMap != null)
                {
                    foreach (int idx in Preview.SelectedObjects)
                    {
                        if (idx >= 0 && idx < currentMap.Objects.Count && currentMap.Objects[idx].Route != null && currentMap.Objects[idx].Route.Count > 0)
                        {
                            hasRoute = true;
                            break;
                        }
                    }
                }
            }
            else if (Preview.SelectedIndex >= 0)
            {
                var draft = Preview.SelectedDraft();
                hasRoute = (draft != null && draft.Route != null && draft.Route.Count > 0);
            }

            if (hasRoute || Preview.SelectedObjects.Length > 1)
            {
                SetWaypointPanelCollapsed(false);
            }
            else
            {
                SetWaypointPanelCollapsed(true);
            }
        }

        private void UpdateSelectionHeader()
        {
            if (selectionHeaderTitle == null || selectionHeaderTitle.IsDisposed) return;

            if (Preview.PlacementPending)
            {
                selectionHeaderTitle.Text = (Preview.PendingClone >= 0 ? "Duplicate: " : "Place: ") + Preview.PendingName;
                selectionHeaderSub.Text = $"Facing {Preview.PendingFacing * 30}° • Click to place, Esc to cancel";
                headerDupBtn.Enabled = false;
                headerDelBtn.Enabled = false;
                headerDeselBtn.Enabled = true;
                headerScriptBtn.Enabled = false;
                headerModelBtn.Enabled = false;
                return;
            }

            int selCount = Preview.SelectedObjects.Length;
            if (selCount > 1)
            {
                selectionHeaderTitle.Text = $"{selCount} Objects Selected";
                selectionHeaderSub.Text = "Drag to move group • Shift+Drag to rotate";
                headerDupBtn.Enabled = true;
                headerDelBtn.Enabled = true;
                headerDeselBtn.Enabled = true;
                headerScriptBtn.Enabled = false;
                headerModelBtn.Enabled = false;
                return;
            }

            if (selCount == 1 && Preview.SelectedIndex >= 0)
            {
                int idx = Preview.SelectedIndex;
                var draft = Preview.SelectedDraft();
                var currentMap = Preview.CurrentMap;
                string typeName = (draft != null && currentMap != null && draft.Type >= 0 && draft.Type < currentMap.Types.Count)
                    ? currentMap.Types[draft.Type]
                    : "Object";
                selectionHeaderTitle.Text = $"#{idx} {typeName}";
                int wpCount = (draft != null && draft.Route != null) ? draft.Route.Count : 0;
                int x = draft != null ? draft.X : 0;
                int y = draft != null ? draft.Y : 0;
                int facing = draft != null ? (draft.Setting6 * 30) : 0;
                selectionHeaderSub.Text = $"X:{x} Y:{y} • {facing}° • {wpCount} WP";

                headerDupBtn.Enabled = true;
                headerDelBtn.Enabled = true;
                headerDeselBtn.Enabled = true;
                headerScriptBtn.Enabled = true;
                headerModelBtn.Enabled = true;
                return;
            }

            // No selection
            selectionHeaderTitle.Text = "No Selection";
            selectionHeaderSub.Text = "Click an object in 3D view to inspect or edit.";
            headerDupBtn.Enabled = false;
            headerDelBtn.Enabled = false;
            headerDeselBtn.Enabled = false;
            headerScriptBtn.Enabled = false;
            headerModelBtn.Enabled = false;
        }
    }
}
