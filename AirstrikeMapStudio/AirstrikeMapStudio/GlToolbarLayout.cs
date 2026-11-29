using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public sealed partial class GlTerrainWindow
    {
        private sealed class ExtractedToolbarControls
        {
            public ComboBox RecentCombo;
            public Button CopyRoute, PasteRoute, Add, Replace, Duplicate, Delete, Deselect;
            public Button RotateLeft, RotateRight, MoveTo, DupTo, Align, Shared, Clone, GroupRotate;
            public CheckBox Gizmo, GridSnap, MoveMode, BoxMode;
        }

        /// <summary>
        /// Rearranges editing and route tools into Objects &amp; selection and Routes tabs.
        /// </summary>
        private void OrganizeEditingTools(TabControl tabs, FlowLayoutPanel source)
        {
            tabs.TabPages[0].Text = "Objects & selection";
            var routes = new TabPage("Routes");
            var routeTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(4, 3, 4, 2) };

            AddRouteScopeControls(routeTools);
            var extracted = ExtractSourceToolbarControls(source, routeTools);
            BuildConsolidatedObjectToolbar(source, extracted);
            FinishRouteToolbar(routeTools, extracted.CopyRoute, extracted.PasteRoute);

            routes.Controls.Add(routeTools);
            tabs.TabPages.Add(routes);
            tabs.Multiline = true;
        }

        private void AddRouteScopeControls(FlowLayoutPanel routeTools)
        {
            var scope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            scope.Items.AddRange(new object[] { "Active object", "Selected group", "All objects" });
            scope.SelectedIndex = Preview.RouteDisplayScope;
            scope.SelectedIndexChanged += (sender, args) => Preview.SetRouteDisplayScope(scope.SelectedIndex);
            Preview.RouteScopeChanged += (sender, args) =>
            {
                if (scope.SelectedIndex != Preview.RouteDisplayScope)
                    scope.SelectedIndex = Preview.RouteDisplayScope;
            };
            routeTools.Controls.Add(new Label { Text = "Show routes for", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            routeTools.Controls.Add(scope);

            var appendClick = new CheckBox
            {
                Text = "Click ground: +WP",
                Checked = Preview.AppendRouteOnClick,
                AutoSize = true,
                Margin = new Padding(4, 5, 4, 3),
            };
            appendClick.CheckedChanged += (s, e) => Preview.AppendRouteOnClick = appendClick.Checked;
            routeTools.Controls.Add(appendClick);
        }

        private static ExtractedToolbarControls ExtractSourceToolbarControls(FlowLayoutPanel source, FlowLayoutPanel routeTools)
        {
            var r = new ExtractedToolbarControls { RecentCombo = source.Controls.OfType<ComboBox>().FirstOrDefault() };
            foreach (Control control in source.Controls.Cast<Control>().ToArray())
            {
                string text = control.Text;
                if (text == "Edit route" || text == "Move waypoints" || text == "Align final approach")
                    routeTools.Controls.Add(control);
                else if (text == "Copy Route") r.CopyRoute = control as Button;
                else if (text == "Paste Route") r.PasteRoute = control as Button;
                else if (text == "Add object…") r.Add = control as Button;
                else if (text == "Replace object…") r.Replace = control as Button;
                else if (text == "Duplicate…") r.Duplicate = control as Button;
                else if (text == "Delete") r.Delete = control as Button;
                else if (text == "Deselect") r.Deselect = control as Button;
                else if (text == "Rotate −30°" || text.StartsWith("Rotate -30")) r.RotateLeft = control as Button;
                else if (text == "Rotate +30°" || text.StartsWith("Rotate +30")) r.RotateRight = control as Button;
                else if (text == "Move to…") r.MoveTo = control as Button;
                else if (text == "Duplicate to…") r.DupTo = control as Button;
                else if (text == "Align / space…" || text.StartsWith("Align / space")) r.Align = control as Button;
                else if (text == "Shared settings…") r.Shared = control as Button;
                else if (text == "Clone +2,+2") r.Clone = control as Button;
                else if (text == "Rotate group…") r.GroupRotate = control as Button;
                else if (text == "3D Gizmo") r.Gizmo = control as CheckBox;
                else if (text == "Snap to Grid") r.GridSnap = control as CheckBox;
                else if (text == "Move: drag object") r.MoveMode = control as CheckBox;
                else if (text == "Box select") r.BoxMode = control as CheckBox;
            }
            return r;
        }

        private void BuildConsolidatedObjectToolbar(FlowLayoutPanel source, ExtractedToolbarControls c)
        {
            var dupBtn = new Button { Text = "Duplicate ▾", AutoSize = true, Margin = new Padding(4, 3, 4, 3), Enabled = false };
            var dupMenu = new ContextMenuStrip();
            var menuDupInteractive = new ToolStripMenuItem("Interactive Duplicate (Ctrl+D)", null, (s, e) => c.Duplicate?.PerformClick());
            var menuCloneOffset = new ToolStripMenuItem("Clone +2, +2 (Instant)", null, (s, e) => c.Clone?.PerformClick());
            var menuDupTo = new ToolStripMenuItem("Duplicate to (Coordinates)…", null, (s, e) => c.DupTo?.PerformClick());
            dupMenu.Items.AddRange(new ToolStripItem[] { menuDupInteractive, menuCloneOffset, menuDupTo });
            dupBtn.Click += (s, e) => dupMenu.Show(dupBtn, 0, dupBtn.Height);
            dupBtn.Disposed += (s, e) => dupMenu.Dispose();

            var transformObjBtn = new Button { Text = "Transform ▾", AutoSize = true, Margin = new Padding(4, 3, 4, 3), Enabled = false };
            var transformObjMenu = new ContextMenuStrip();
            var menuRotLeft = new ToolStripMenuItem("Rotate Left 30° ([ or Shift+R)", null, (s, e) => c.RotateLeft?.PerformClick());
            var menuRotRight = new ToolStripMenuItem("Rotate Right 30° (] or R)", null, (s, e) => c.RotateRight?.PerformClick());
            var menuRotGroup = new ToolStripMenuItem("Rotate Group…", null, (s, e) => c.GroupRotate?.PerformClick());
            transformObjMenu.Items.AddRange(new ToolStripItem[] { menuRotLeft, menuRotRight, new ToolStripSeparator(), menuRotGroup });
            transformObjBtn.Click += (s, e) => transformObjMenu.Show(transformObjBtn, 0, transformObjBtn.Height);
            transformObjBtn.Disposed += (s, e) => transformObjMenu.Dispose();

            var groupBtn = new Button { Text = "Group ▾", AutoSize = true, Margin = new Padding(4, 3, 4, 3), Enabled = false };
            var groupMenu = new ContextMenuStrip();
            var menuAlign = new ToolStripMenuItem("Align / Space Selection…", null, (s, e) => c.Align?.PerformClick());
            var menuMoveTo = new ToolStripMenuItem("Move Selection to (Coordinates)…", null, (s, e) => c.MoveTo?.PerformClick());
            var menuShared = new ToolStripMenuItem("Shared Settings (Batch Edit)…", null, (s, e) => c.Shared?.PerformClick());
            groupMenu.Items.AddRange(new ToolStripItem[] { menuAlign, menuMoveTo, new ToolStripSeparator(), menuShared });
            groupBtn.Click += (s, e) => groupMenu.Show(groupBtn, 0, groupBtn.Height);
            groupBtn.Disposed += (s, e) => groupMenu.Dispose();

            Action updateObjDropdowns = () =>
            {
                bool hasSingle = Preview.SelectedIndex >= 0 && Preview.SelectedObjects.Length == 1;
                bool hasAny = Preview.SelectedIndex >= 0 || Preview.SelectedObjects.Length > 0;
                bool notPending = !Preview.PlacementPending;

                dupBtn.Enabled = menuDupInteractive.Enabled = menuCloneOffset.Enabled = menuDupTo.Enabled = hasAny && notPending;
                transformObjBtn.Enabled = Preview.PlacementPending || hasAny;
                menuRotLeft.Enabled = menuRotRight.Enabled = Preview.PlacementPending || hasSingle;
                menuRotGroup.Enabled = Preview.SelectedObjects.Length > 1 && notPending;
                groupBtn.Enabled = menuMoveTo.Enabled = hasAny && notPending;
                menuAlign.Enabled = Preview.SelectedObjects.Length >= 2 && notPending;
                menuShared.Enabled = Preview.SelectedObjects.Length > 1 && notPending;
            };
            Preview.SelectionChanged += (s, e) => updateObjDropdowns();
            updateObjDropdowns();

            Func<Label> makeSep = () => new Label
            {
                Text = "|",
                AutoSize = true,
                ForeColor = Color.FromArgb(203, 213, 225),
                Padding = new Padding(4, 5, 4, 0),
                Margin = new Padding(2, 3, 2, 3),
            };

            if (c.Replace != null) c.Replace.Text = "Replace…";
            if (c.RecentCombo != null) c.RecentCombo.Width = 150;
            if (c.GridSnap != null) c.GridSnap.Text = "Grid snap";
            if (c.MoveMode != null) c.MoveMode.Text = "Move drag";
            if (c.BoxMode != null) c.BoxMode.Text = "Box select";

            toolbarGizmoCheck = c.Gizmo;
            toolbarGridSnapCheck = c.GridSnap;

            SetRibbonTip(c.RecentCombo, "Quick-pick recently placed object types");
            SetRibbonTip(c.Add, "Browse all object definitions and place on terrain");
            SetRibbonTip(c.Replace, "Replace selected object(s) with another type");
            SetRibbonTip(dupBtn, "Duplicate selected (Ctrl+D) or offset clone (Ctrl+Shift+D)");
            SetRibbonTip(c.Delete, "Delete selected object(s) (Delete)");
            SetRibbonTip(c.Deselect, "Clear selection (Esc)");
            SetRibbonTip(transformObjBtn, "Rotate ±30° or numerically translate (Ctrl+T)");
            SetRibbonTip(groupBtn, "Align, distribute, rotate, or edit shared settings");
            SetRibbonTip(c.Gizmo, "Toggle interactive 3D move & rotation gizmo");
            SetRibbonTip(c.GridSnap, "Snap movement and placement to the tile grid");
            SetRibbonTip(c.MoveMode, "Drag selected object(s) directly across terrain (Esc to exit)");
            SetRibbonTip(c.BoxMode, "Drag a marquee rectangle to multi-select objects (Esc to exit)");

            source.Controls.Clear();
            if (c.RecentCombo != null) source.Controls.Add(c.RecentCombo);
            source.Controls.Add(makeSep());
            if (c.Add != null) source.Controls.Add(c.Add);
            if (c.Replace != null) source.Controls.Add(c.Replace);
            source.Controls.Add(makeSep());
            source.Controls.Add(dupBtn);
            if (c.Delete != null) source.Controls.Add(c.Delete);
            if (c.Deselect != null) source.Controls.Add(c.Deselect);
            source.Controls.Add(makeSep());
            source.Controls.Add(transformObjBtn);
            source.Controls.Add(groupBtn);
            source.Controls.Add(makeSep());
            if (c.Gizmo != null) source.Controls.Add(c.Gizmo);
            if (c.GridSnap != null) source.Controls.Add(c.GridSnap);
            if (c.MoveMode != null) source.Controls.Add(c.MoveMode);
            if (c.BoxMode != null) source.Controls.Add(c.BoxMode);
        }

        private void FinishRouteToolbar(FlowLayoutPanel routeTools, Button copyBtn, Button pasteBtn)
        {
            var indepHandles = new CheckBox
            {
                Text = "Independent handles (unlocked)",
                Checked = Preview.IndependentHandles,
                AutoSize = true,
                Margin = new Padding(4, 5, 4, 3),
            };
            indepHandles.CheckedChanged += (s, e) => Preview.IndependentHandles = indepHandles.Checked;
            routeTools.Controls.Add(indepHandles);

            if (copyBtn != null) routeTools.Controls.Add(copyBtn);
            if (pasteBtn != null) routeTools.Controls.Add(pasteBtn);

            var transformBtn = new Button { Text = "Transform ▾", AutoSize = true, Margin = new Padding(4, 3, 4, 3) };
            var transformMenu = new ContextMenuStrip();
            var menuReverse = new ToolStripMenuItem("Reverse Route Direction", null, (s, e) => Preview.ReverseSelectedRoute());
            var menuSmooth = new ToolStripMenuItem("Smooth Bezier Curve", null, (s, e) => Preview.SmoothSelectedRoute((ModifierKeys & Keys.Shift) != 0));
            var menuRotate = new ToolStripMenuItem("Rotate Route…", null, (s, e) => RotateRouteDialog());
            transformMenu.Items.AddRange(new ToolStripItem[] { menuReverse, menuSmooth, menuRotate });
            transformBtn.Click += (s, e) => transformMenu.Show(transformBtn, 0, transformBtn.Height);
            transformBtn.Disposed += (s, e) => transformMenu.Dispose();
            routeTools.Controls.Add(transformBtn);

            var toolsBtn = new Button { Text = "Route Tools ▾", AutoSize = true, Margin = new Padding(4, 3, 4, 3) };
            var toolsMenu = new ContextMenuStrip();
            var menuWaits = new ToolStripMenuItem("Set All Wait Times…", null, (s, e) => BulkRouteWaitDialog());
            var menuExport = new ToolStripMenuItem("Export Route to CSV…", null, (s, e) => TriggerExportRouteCsv());
            var menuImport = new ToolStripMenuItem("Import Route from CSV…", null, (s, e) => TriggerImportRouteCsv());
            toolsMenu.Items.AddRange(new ToolStripItem[] { menuWaits, new ToolStripSeparator(), menuExport, menuImport });
            toolsBtn.Click += (s, e) => toolsMenu.Show(toolsBtn, 0, toolsBtn.Height);
            toolsBtn.Disposed += (s, e) => toolsMenu.Dispose();
            routeTools.Controls.Add(toolsBtn);

            Action updateRouteDropdowns = () =>
            {
                var draft = Preview.SelectedDraft();
                bool hasRoute = (Preview.SelectedObjects.Length == 1 && draft != null && draft.Route.Count > 0)
                             || Preview.SelectedObjects.Length > 1;
                transformBtn.Enabled = hasRoute && !Preview.PlacementPending;
                toolsBtn.Enabled = (hasRoute || Preview.SelectedObjects.Length >= 1) && !Preview.PlacementPending;
                menuReverse.Enabled = menuSmooth.Enabled = menuWaits.Enabled = hasRoute && !Preview.PlacementPending;
                menuRotate.Enabled = Preview.HasRoutableSelection() && !Preview.PlacementPending;
                menuExport.Enabled = (Preview.SelectedObjects.Length == 1 && draft != null && draft.Route.Count > 0) && !Preview.PlacementPending;
                menuImport.Enabled = Preview.SelectedObjects.Length >= 1 && !Preview.PlacementPending;
            };
            Preview.SelectionChanged += (s, e) => updateRouteDropdowns();
            updateRouteDropdowns();

            SetRibbonTip(transformBtn, "Reverse, smooth, or rotate the active route (Ctrl+Shift+R)");
            SetRibbonTip(toolsBtn, "Bulk-set wait times or import/export route CSV");
            if (copyBtn != null) SetRibbonTip(copyBtn, "Copy route from selected object (Ctrl+Shift+C)");
            if (pasteBtn != null) SetRibbonTip(pasteBtn, "Paste copied route onto selected object (Ctrl+Shift+V)");
        }

        /// <summary>
        /// Dynamically sizes the toolbar row to fit the currently-selected
        /// tab's controls, while preserving a minimum usable scene area below.
        /// </summary>
        private void AdaptToolbarHeight(TableLayoutPanel layout, TabControl tabs)
        {
            bool updating = false;

            Action resize = () =>
            {
                if (updating || tabs.SelectedTab == null) return;
                updating = true;
                try
                {
                    int rows = Math.Max(1, tabs.RowCount);
                    int header = rows * Math.Max(20, tabs.ItemSize.Height) + 6;
                    int content = 36;

                    foreach (FlowLayoutPanel flow in tabs.SelectedTab.Controls.OfType<FlowLayoutPanel>())
                    {
                        int available = Math.Max(100, tabs.ClientSize.Width - 20);
                        content = Math.Max(content, flow.GetPreferredSize(new Size(available, 0)).Height + 6);
                    }

                    foreach (Control child in tabs.SelectedTab.Controls)
                    {
                        if (child is FlowLayoutPanel || !child.Visible) continue;
                        if (child.Dock == DockStyle.Bottom || child.Dock == DockStyle.Top)
                            content += child.Height;
                    }

                    // Preserve usable scene space. Overflow remains scrollable
                    // within the tool panels.
                    int scaledLimit = (int)Math.Ceiling(156 * Math.Max(1, Font.Height / 13.0));
                    int sceneLimit  = Math.Max(156, ClientSize.Height - 300);

                    // Row 0 is 0px because document tools are hosted in the top MenuStrip.
                    // Row 3 is a compact 26px single-line status bar at the bottom.
                    layout.RowStyles[0].Height = 0;
                    layout.RowStyles[1].Height = Math.Min(Math.Min(scaledLimit, sceneLimit), header + content);
                    layout.RowStyles[3].Height = 26;
                }
                finally { updating = false; }
            };

            tabs.SelectedIndexChanged += (s, e) =>
            {
                resize();
                if (tabs.SelectedTab != null && tabs.SelectedTab.Text == "Routes")
                {
                    userForcedRouteCollapse = false;
                    SetWaypointPanelCollapsed(false);
                    if (sidebarTabs != null && sidebarTabs.TabPages.Count > 0)
                        sidebarTabs.SelectedIndex = 0;
                }
            };
            SizeChanged                += (s, e) => resize();
            FontChanged                += (s, e) => resize();
            Shown                      += (s, e) => resize();
        }
    }
}