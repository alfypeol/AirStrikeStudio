using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace AirstrikeStudio
{
    /// <summary>
    /// Property-grid adapter for a <see cref="Placement"/>. Exposes the
    /// object's editable fields (script, facing, drop, route behavior) plus
    /// read-only diagnostic strings (script source, file check, route
    /// warnings) to the WinForms <see cref="System.Windows.Forms.PropertyGrid"/>.
    /// </summary>
    /// <remarks>
    /// All <c>Description</c> attributes on the public properties are
    /// user-facing help text shown in the PropertyGrid's description pane.
    /// They are preserved verbatim from the original tool; do not reword
    /// without re-verifying against the in-editor help expectations.
    /// </remarks>
    public class ObjectProperties
    {
        private readonly Placement p;
        private readonly Map map;
        private readonly Assets assets;

        public ObjectProperties(Placement obj, Map owner)
            : this(obj, owner, null) { }

        public ObjectProperties(Placement obj, Map owner, Assets loadedAssets)
        {
            p = obj;
            map = owner;
            assets = loadedAssets;
        }

        private Definition Definition
        {
            get
            {
                if (assets != null && assets.Definitions.TryGetValue(map.Types[p.Type], out var d))
                    return d;
                return null;
            }
        }

        // ═════════════════════════════════════════════════════════════════
        // Identity
        // ═════════════════════════════════════════════════════════════════

        [Category("Identity"), DisplayName("Object type"),
         Description("Object prototype name on this map. Use Replace object… to change.")]
        public string ObjectType => map.Types[p.Type];

        [Category("Identity"), DisplayName("Category"),
         Description("Editor category used for filtering in the Object list and Add object dialog.")]
        public string CategoryName => GlTerrainWindow.ObjectCategory(map.Types[p.Type]);

        [Category("Identity"), DisplayName("Definition file (.obj)"),
         Description("The .obj file in the game's objects folder where this definition was found.")]
        public string DefinitionFile =>
            Definition != null && !string.IsNullOrEmpty(Definition.Source)
                ? System.IO.Path.GetFileName(Definition.Source)
                : "Not found in .obj files";

        // ═════════════════════════════════════════════════════════════════
        // Script
        // ═════════════════════════════════════════════════════════════════

        [Category("Script"), DisplayName("Default script"),
         Description("Read from the loaded object definition. " +
                     "Attachments can run additional scripts of their own.")]
        public string DefaultScript
        {
            get
            {
                if (Definition == null) return "Unknown: load the game data folder";
                if (Definition.Script.Length == 0) return "No script in loaded definition";
                return Definition.Script;
            }
        }

        [Category("Script"), DisplayName("Effective script"),
         Description("The map override takes priority over the object's " +
                     "default script. This reports the selected path, not " +
                     "proof that the engine has loaded it.")]
        public string EffectiveScript =>
            p.Script.Length > 0 ? p.Script : DefaultScript;

        [Category("Script"), DisplayName("Script source"),
         Description("Confirmed map selection rule. Replacing an object " +
                     "preserves its override; clear that override to use the " +
                     "replacement object's default script.")]
        public string ScriptSource =>
            p.Script.Length > 0 ? "Map override (retained when replacing object)" : "Object definition";

        [Category("Script"), DisplayName("Script file check"),
         Description("Checks existence within the loaded data folder. It " +
                     "does not validate script behavior or attachment scripts.")]
        public string ScriptFileCheck
        {
            get
            {
                if (assets == null || (Definition == null && p.Script.Length == 0))
                    return "Unknown: load matching game data";

                string path = p.Script.Length > 0 ? p.Script : Definition.Script;
                if (path.Length == 0) return "No script selected";

                try
                {
                    string full = assets.Resolve(path);
                    if (!System.IO.File.Exists(full))
                        return "Missing file in loaded data folder";
                    var scr = ScrFile.Parse(System.IO.File.ReadAllBytes(full));
                    return "Valid RCSL (" + scr.Code.Count + " instructions, " + scr.ActiveEntryRoles() + ")";
                }
                catch (Exception logEx)
                {
                    AppLog.Warn(logEx);
                    return "Path outside data folder or invalid";
                }
            }
        }

        [Category("Script"), DisplayName("Script route support"),
         Description("Parses the RCSL .scr bytecode to check whether the script calls MoveToNextWP / lMoveToNextWP / GetWaypointDelay.")]
        public string ScriptRouteSupport
        {
            get
            {
                if (assets == null || (Definition == null && p.Script.Length == 0))
                    return "Unknown: load matching game data";

                string path = p.Script.Length > 0 ? p.Script : Definition.Script;
                if (path.Length == 0) return "No script selected";

                try
                {
                    string full = assets.Resolve(path);
                    if (!System.IO.File.Exists(full)) return "Missing .scr file";
                    var scr = ScrFile.Parse(System.IO.File.ReadAllBytes(full));
                    if (scr.CallsWaypointFunctions)
                        return "Yes (script calls MoveToNextWP / lMoveToNextWP)";
                    return p.Route.Count > 0
                        ? "Warning: script does NOT call MoveToNextWP (waypoints may be ignored!)"
                        : "No (stationary / non-waypoint script)";
                }
                catch (Exception ex)
                {
                    return "Parse error: " + ex.Message;
                }
            }
        }

        [Category("Script"), DisplayName("Engine functions called"),
         Description("Engine functions imported and invoked by the effective .scr script.")]
        public string ScriptFunctions
        {
            get
            {
                if (assets == null || (Definition == null && p.Script.Length == 0))
                    return "Unknown";

                string path = p.Script.Length > 0 ? p.Script : Definition.Script;
                if (path.Length == 0) return "None";

                try
                {
                    string full = assets.Resolve(path);
                    if (!System.IO.File.Exists(full)) return "Missing .scr file";
                    var scr = ScrFile.Parse(System.IO.File.ReadAllBytes(full));
                    return scr.Funcs.Count > 0 ? string.Join(", ", scr.Funcs) : "None";
                }
                catch (Exception logEx)
                {
                    AppLog.Warn(logEx);
                    return "Invalid .scr";
                }
            }
        }

        // ═════════════════════════════════════════════════════════════════
        // Route guidance
        // ═════════════════════════════════════════════════════════════════

        [Category("Route guidance"), DisplayName("Wait timing evidence"),
         Description("Gameplay traces verified seconds, initial waiting at " +
                     "spawn, and skipping the first wait on repeat wrap for " +
                     "the tested rocketlauncher_mobile_lgreen scripts. This " +
                     "inspector does not compare script hashes; modified " +
                     "scripts and other families need their own verification.")]
        public string WaitEvidence
        {
            get
            {
                if (p.Route.Count == 0) return "No map waypoints";
                if (p.Script.Length == 0 && map.Types[p.Type] == "rocketlauncher_mobile_lgreen")
                    return "Confirmed in launcher study; current script not verified";
                return "Unknown for this script / object family";
            }
        }

        [Category("Route guidance"), DisplayName("Initial wait value"),
         Description("First waypoint's stored wait. In the tested launcher, " +
                     "this counts down at spawn after activation, before " +
                     "movement. Other scripts may handle it differently.")]
        public string InitialWait =>
            p.Route.Count == 0
                ? "Not applicable"
                : p.Route[0].Value.ToString(CultureInfo.CurrentCulture);

        [Category("Route guidance"), DisplayName("Attack behavior"),
         Description("Waypoints and wait values do not enable attacks. " +
                     "Firing depends on the effective script, attachment " +
                     "scripts and engine activation. A turret tracking the " +
                     "player does not prove the firing script is active.")]
        public string AttackBehavior => "Controlled by scripts and encounter activation";

        // ═════════════════════════════════════════════════════════════════
        // Position
        // ═════════════════════════════════════════════════════════════════

        [Category("Position"),
         Description("Moving here changes spawn only. Use Translate to move " +
                     "the route with it.")]
        public short X
        {
            get => p.X;
            set => p.X = value;
        }

        [Category("Position")]
        public short Y
        {
            get => p.Y;
            set => p.Y = value;
        }

        // ═════════════════════════════════════════════════════════════════
        // Script override
        // ═════════════════════════════════════════════════════════════════

        internal string AssetsRoot => assets?.Root ?? "";

        [Category("Script"), DisplayName("Script override"),
         Editor(typeof(ScriptOverrideEditor), typeof(UITypeEditor)),
         RefreshProperties(RefreshProperties.All),
         Description("Empty uses the object's default script. Click '…' to open a full editor window where you can type freely, search all .scr files, or browse.")]
        public string ScriptOverride
        {
            get => p.Script;
            set => p.Script = (value == "(Use default script)" ? "" : value) ?? "";
        }

        // ═════════════════════════════════════════════════════════════════
        // Behavior
        // ═════════════════════════════════════════════════════════════════

        [Category("Behavior"), DisplayName("Initial facing (°)"),
         TypeConverter(typeof(FacingChoices)),
         Description("Spawn angle in 30-degree steps. Waypoints or scripts " +
                     "can override this angle. The OpenGL preview shows this " +
                     "initial facing; runtime scripts may change it.")]
        public int InitialFacing
        {
            get => p.Setting6 * 30;
            set
            {
                if (value < 0 || value > 7650 || value % 30 != 0)
                    throw new ArgumentException("Choose an angle in 30-degree steps.");
                p.Setting6 = (byte)(value / 30);
            }
        }

        [Category("Behavior"), DisplayName("Drop item"),
         TypeConverter(typeof(DropChoices)),
         Description("Object released when destroyed. Names come from this " +
                     "map's drop table. No map override retains the object's " +
                     "default behavior; it does not force all drops off.")]
        public string DropItem
        {
            get => DropLabel(p.Setting7);
            set
            {
                if (value == DropItem) return;

                for (int i = 0; i <= Math.Min(255, map.Drops.Count); i++)
                {
                    if (value == DropLabel(i))
                    {
                        p.Setting7 = (byte)i;
                        return;
                    }
                }

                throw new ArgumentException("Choose an entry from this map's drop list.");
            }
        }

        [Category("Behavior"), DisplayName("Loop route"),
         TypeConverter(typeof(RouteChoices)),
         Description("Once finishes the waypoint route; Repeat loops it. " +
                     "This setting does not add waypoints or start movement. " +
                     "With no waypoints it is inactive and the stored value " +
                     "is preserved.")]
        public string LoopRoute
        {
            get
            {
                if (p.Route.Count == 0) return "No waypoints (inactive)";
                return p.Link == 0 ? "Once" : "Repeat";
            }
            set
            {
                if (value == LoopRoute) return;
                if (p.Route.Count == 0)
                    throw new ArgumentException("Add waypoints before choosing route behavior.");

                if (value == "Once")
                {
                    p.Link = 0;
                }
                else if (value == "Repeat")
                {
                    // Only promote 0 → 1. A non-canonical Link (2, 3, ...)
                    // must be preserved, not silently coerced.
                    if (p.Link == 0) p.Link = 1;
                }
                else
                {
                    throw new ArgumentException("Choose Once or Repeat.");
                }
            }
        }

        [Category("Behavior"), DisplayName("Route caution"),
         Description("Enemies can permanently stop shooting after leaving " +
                     "the engine's active encounter area. A route ahead of " +
                     "its spawn Y can cause this immediately. This is a " +
                     "geometric warning, not a full simulation; scripts, " +
                     "speed and camera timing also matter. Existing routes " +
                     "are never changed automatically.")]
        public string RouteCaution =>
            p.Route.Count == 0
                ? "No waypoints"
                : RouteTools.AheadOfSpawn(p)
                    ? "Warning: waypoint/handle ahead of spawn Y"
                    : "OK (route does not exceed spawn Y)";

        // ═════════════════════════════════════════════════════════════════
        // Helpers used by the type converters
        // ═════════════════════════════════════════════════════════════════

        public string[] ScriptOptions()
        {
            var scripts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var obj in map.Objects)
                if (!string.IsNullOrEmpty(obj.Script))
                    scripts.Add(obj.Script);

            if (assets != null)
            {
                foreach (var def in assets.Definitions.Values)
                    if (!string.IsNullOrEmpty(def.Script))
                        scripts.Add(def.Script);

                try
                {
                    string scriptsDir = System.IO.Path.Combine(assets.Root, "scripts");
                    if (System.IO.Directory.Exists(scriptsDir))
                    {
                        foreach (string file in System.IO.Directory.GetFiles(scriptsDir, "*.*", System.IO.SearchOption.AllDirectories))
                        {
                            string rel = file.Substring(assets.Root.TrimEnd(System.IO.Path.DirectorySeparatorChar).Length + 1)
                                             .Replace(System.IO.Path.DirectorySeparatorChar, '/');
                            scripts.Add(rel);
                        }
                    }
                }
                catch (Exception logEx) { AppLog.Warn(logEx); }
            }

            var result = new List<string> { "(Use default script)" };
            result.AddRange(scripts);
            return result.ToArray();
        }

        private string DropLabel(int index)
        {
            if (index == 0) return "0 — No map override";
            return index <= map.Drops.Count
                ? index + " — " + map.Drops[index - 1]
                : index + " — Missing table entry (preserved)";
        }

        public string[] DropOptions()
        {
            var items = new List<string>();
            for (int i = 0; i <= Math.Min(255, map.Drops.Count); i++)
                items.Add(DropLabel(i));

            // If the current value is out of range, keep it visible in the
            // dropdown so the user can see and change it without losing it.
            if (p.Setting7 > map.Drops.Count)
                items.Add(DropItem);

            return items.ToArray();
        }

        public string[] RouteOptions()
        {
            return p.Route.Count == 0
                ? new[] { LoopRoute }
                : new[] { "Once", "Repeat" };
        }
    }

    /// <summary>
    /// Type converter that offers the twelve 30° facing steps plus the
    /// current value if it isn't a standard step. Exclusive: the dropdown
    /// doesn't allow free text entry.
    /// </summary>
    public class FacingChoices : Int32Converter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            var choices = new List<int>();
            for (int i = 0; i < 12; i++)
                choices.Add(i * 30);

            var p = c?.Instance as ObjectProperties;
            if (p != null && !choices.Contains(p.InitialFacing))
                choices.Add(p.InitialFacing);

            return new StandardValuesCollection(choices);
        }
    }

    /// <summary>
    /// Type converter that offers the map's drop-table entries plus a
    /// "No map override" option. Exclusive.
    /// </summary>
    public class DropChoices : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            var p = c?.Instance as ObjectProperties;
            return new StandardValuesCollection(p == null ? new string[0] : p.DropOptions());
        }
    }

    /// <summary>
    /// Type converter that offers "Once" / "Repeat" (or the inactive text
    /// when there are no waypoints). Exclusive.
    /// </summary>
    public class RouteChoices : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            var p = c?.Instance as ObjectProperties;
            return new StandardValuesCollection(p == null ? new string[0] : p.RouteOptions());
        }
    }

    /// <summary>
    /// Type converter that offers all known script paths from definitions,
    /// the map, and the game's scripts folder, while still allowing custom text.
    /// </summary>
    public class ScriptChoices : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext c) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext c) => false;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext c)
        {
            var p = c?.Instance as ObjectProperties;
            return new StandardValuesCollection(p == null ? new string[0] : p.ScriptOptions());
        }
    }

    /// <summary>
    /// Modal <see cref="UITypeEditor"/> for <see cref="ObjectProperties.ScriptOverride"/>:
    /// opens a roomy, searchable window where the user can freely type, browse, or pick a script path.
    /// </summary>
    public sealed class ScriptOverrideEditor : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext context) => UITypeEditorEditStyle.Modal;

        public override object EditValue(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {
            var props = context?.Instance as ObjectProperties;
            string current = value as string ?? "";
            string defaultScript = props?.DefaultScript ?? "(none)";
            string assetsRoot = props?.AssetsRoot ?? "";
            string[] options = props != null ? props.ScriptOptions() : new string[0];

            var svc = provider?.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService;
            using (var dlg = new ScriptOverrideDialog(current, defaultScript, assetsRoot, options))
            {
                DialogResult res = svc != null ? svc.ShowDialog(dlg) : dlg.ShowDialog();
                if (res == DialogResult.OK)
                    return dlg.ScriptPath;
            }
            return value;
        }
    }

    /// <summary>
    /// Roomy Dark-Mode-aware dialog for editing an object's Script Override freely,
    /// with instant search across all known .scr files, file existence verification, and Browse.
    /// </summary>
    public sealed class ScriptOverrideDialog : Form
    {
        private readonly string assetsRoot;
        private readonly string[] allScripts;
        private readonly TextBox txtPath;
        private readonly Label lblExists;
        private readonly TextBox txtSearch;
        private readonly ListBox listScripts;
        private bool syncing;

        public string ScriptPath => (txtPath.Text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();

        public ScriptOverrideDialog(string currentPath, string defaultScript, string dataRoot, string[] scriptChoices)
        {
            assetsRoot = dataRoot ?? "";
            allScripts = (scriptChoices ?? new string[0])
                .Where(s => !string.IsNullOrWhiteSpace(s) && s != "(Use default script)")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Text = "Edit Script Override";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(580, 480);
            ClientSize = new Size(680, 520);
            Font = EditorTheme.UiRegular;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(12, 10, 12, 10),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 0: default script label
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 1: override header + Browse button
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76f)); // 2: multiline wrapped editor box
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 3: status badge + filter box
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // 4: script list
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 5: bottom action buttons

            var lblDef = new Label
            {
                Text = "Default object script: " + (string.IsNullOrWhiteSpace(defaultScript) ? "(none)" : defaultScript),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6),
                Font = EditorTheme.UiCaption,
            };
            root.Controls.Add(lblDef, 0, 0);

            var headerRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 4) };
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var lblPath = new Label
            {
                Text = "Script override or @directive (wraps automatically — leave empty for default):",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = EditorTheme.UiBold,
                Margin = new Padding(0, 4, 8, 0),
            };
            var btnBrowse = new Button { Text = "Browse .scr…", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            btnBrowse.Click += (s, e) => BrowseScriptFile();
            headerRow.Controls.Add(lblPath, 0, 0);
            headerRow.Controls.Add(btnBrowse, 1, 0);
            root.Controls.Add(headerRow, 0, 1);

            txtPath = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = false,
                Font = EditorTheme.MonoSmall,
                Text = currentPath ?? "",
                Margin = new Padding(0, 0, 0, 4),
            };
            txtPath.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };
            root.Controls.Add(txtPath, 0, 2);

            var filterBlock = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 0, 4) };
            filterBlock.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            lblExists = new Label { AutoSize = true, Font = EditorTheme.UiCaption, Margin = new Padding(0, 0, 0, 6) };
            var lblFilter = new Label { Text = "Quick pick from game scripts & directives (filter):", AutoSize = true, Font = EditorTheme.UiCaption, Margin = new Padding(0, 0, 0, 3) };
            txtSearch = new TextBox { Dock = DockStyle.Fill, Font = EditorTheme.UiRegular, Margin = new Padding(0, 0, 0, 2) };
            filterBlock.Controls.Add(lblExists, 0, 0);
            filterBlock.Controls.Add(lblFilter, 0, 1);
            filterBlock.Controls.Add(txtSearch, 0, 2);
            root.Controls.Add(filterBlock, 0, 3);

            listScripts = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                HorizontalScrollbar = true,
                Font = EditorTheme.MonoSmall,
                Margin = new Padding(0, 0, 0, 8),
            };
            root.Controls.Add(listScripts, 0, 4);

            var bottomRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var btnClear = new Button { Text = "Use Default (Clear)", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
            btnClear.Click += (s, e) => { txtPath.Text = ""; UpdateExistsBadge(); };

            var btnApply = new Button
            {
                Text = "Apply Override",
                Font = EditorTheme.UiBold,
                AutoSize = true,
                Padding = new Padding(12, 4, 12, 4),
                Margin = new Padding(0, 0, 8, 0),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
            };
            btnApply.FlatAppearance.BorderSize = 0;

            var btnCancel = new Button
            {
                Text = "Cancel",
                AutoSize = true,
                Padding = new Padding(10, 4, 10, 4),
                DialogResult = DialogResult.Cancel,
            };
            bottomRow.Controls.Add(btnClear, 0, 0);
            bottomRow.Controls.Add(new Panel { Width = 1, Height = 1 }, 1, 0);
            bottomRow.Controls.Add(btnApply, 2, 0);
            bottomRow.Controls.Add(btnCancel, 3, 0);
            root.Controls.Add(bottomRow, 0, 5);

            txtPath.TextChanged += (s, e) => { if (!syncing) UpdateExistsBadge(); };
            txtSearch.TextChanged += (s, e) => PopulateList();
            listScripts.SelectedIndexChanged += (s, e) =>
            {
                if (syncing || listScripts.SelectedItem == null) return;
                syncing = true;
                txtPath.Text = listScripts.SelectedItem.ToString();
                syncing = false;
                UpdateExistsBadge();
            };
            listScripts.DoubleClick += (s, e) =>
            {
                if (listScripts.SelectedItem == null) return;
                txtPath.Text = listScripts.SelectedItem.ToString();
                DialogResult = DialogResult.OK;
                Close();
            };

            Controls.Add(root);

            AcceptButton = btnApply;
            CancelButton = btnCancel;

            PopulateList();
            UpdateExistsBadge();
            EditorTheme.ApplyToDialog(this);
            Shown += (s, e) => { txtPath.Focus(); txtPath.SelectionStart = txtPath.Text.Length; txtPath.ScrollToCaret(); };
        }

        private void PopulateList()
        {
            string q = txtSearch.Text.Trim();
            listScripts.BeginUpdate();
            listScripts.Items.Clear();
            foreach (string s in allScripts)
            {
                if (q.Length == 0 || s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    listScripts.Items.Add(s);
            }
            listScripts.EndUpdate();
        }

        private void UpdateExistsBadge()
        {
            string rel = ScriptPath;
            if (string.IsNullOrEmpty(rel))
            {
                lblExists.Text = "Empty — object will use its default script.";
                lblExists.ForeColor = Color.FromArgb(148, 163, 184);
                return;
            }
            if (rel.StartsWith("@", StringComparison.Ordinal))
            {
                lblExists.Text = "✦ Inline engine directive (@portal / @warp) — saved verbatim.";
                lblExists.ForeColor = Color.FromArgb(56, 189, 248);
                return;
            }
            if (string.IsNullOrEmpty(assetsRoot))
            {
                lblExists.Text = "Custom script override path.";
                lblExists.ForeColor = Color.FromArgb(148, 163, 184);
                return;
            }
            string clean = rel.Replace('/', '\\').TrimStart('\\');
            bool exists = File.Exists(Path.Combine(assetsRoot, clean))
                || File.Exists(Path.Combine(assetsRoot, "scripts", clean));
            lblExists.Text = exists
                ? "✓ Script file found in game data folder"
                : "✗ Script file not found at data\\" + clean;
            lblExists.ForeColor = exists ? Color.FromArgb(34, 197, 94) : Color.FromArgb(248, 113, 113);
        }

        private void BrowseScriptFile()
        {
            string initial = !string.IsNullOrEmpty(assetsRoot) && Directory.Exists(Path.Combine(assetsRoot, "scripts"))
                ? Path.Combine(assetsRoot, "scripts")
                : assetsRoot;
            using (var ofd = new OpenFileDialog
            {
                Title = "Select Script (.scr)",
                Filter = "AirStrike Scripts (*.scr)|*.scr|All Files (*.*)|*.*",
                InitialDirectory = initial,
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string chosen = ofd.FileName;
                if (!string.IsNullOrEmpty(assetsRoot))
                {
                    try { chosen = MissionSettings.RelativePath(assetsRoot, chosen); }
                    catch (Exception ex) { AppLog.Warn(ex); }
                }
                txtPath.Text = chosen;
                UpdateExistsBadge();
            }
        }
    }
}