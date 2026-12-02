using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public enum PlacedObjectFilterMode
    {
        All = 0,
        WithRoute = 1,
        WithScriptOverride = 2,
        WithDropItem = 3,
        OutOfBounds = 4,
    }

    public sealed class PlacedObjectMatch
    {
        public int Index { get; set; }
        public string TypeName { get; set; } = "";
        public short X { get; set; }
        public short Y { get; set; }
        public int FacingDegrees { get; set; }
        public int WaypointCount { get; set; }
        public string ScriptOverride { get; set; } = "";
        public string DropItemName { get; set; } = "";
    }

    /// <summary>
    /// Pure search &amp; filter engine for placed map objects (used by Quick Find Ctrl+F).
    /// </summary>
    public static class PlacedObjectSearch
    {
        public static List<PlacedObjectMatch> Filter(Map map, string query, PlacedObjectFilterMode mode)
        {
            var results = new List<PlacedObjectMatch>();
            if (map == null || map.Objects == null) return results;

            string q = (query ?? "").Trim();
            for (int i = 0; i < map.Objects.Count; i++)
            {
                var p = map.Objects[i];
                string typeName = (p.Type < map.Types.Count) ? map.Types[p.Type] : ("(invalid #" + p.Type + ")");
                string script = p.Script ?? "";
                string dropName = (p.Setting7 > 0 && p.Setting7 <= map.Drops.Count)
                    ? map.Drops[p.Setting7 - 1]
                    : (p.Setting7 > 0 ? ("(missing drop #" + p.Setting7 + ")") : "");
                int wpCount = p.Route != null ? p.Route.Count : 0;

                if (mode == PlacedObjectFilterMode.WithRoute && wpCount == 0) continue;
                if (mode == PlacedObjectFilterMode.WithScriptOverride && script.Length == 0) continue;
                if (mode == PlacedObjectFilterMode.WithDropItem && p.Setting7 == 0) continue;
                if (mode == PlacedObjectFilterMode.OutOfBounds
                    && p.X >= 0 && p.Y >= 0 && p.X < map.Width && p.Y < map.Height) continue;

                if (q.Length > 0 && !MatchesQuery(q, i, typeName, p.X, p.Y, script, dropName))
                    continue;

                results.Add(new PlacedObjectMatch
                {
                    Index = i,
                    TypeName = typeName,
                    X = p.X,
                    Y = p.Y,
                    FacingDegrees = p.Setting6 * 30,
                    WaypointCount = wpCount,
                    ScriptOverride = script,
                    DropItemName = dropName,
                });
            }
            return results;
        }

        private static bool MatchesQuery(string q, int index, string typeName, short x, short y, string script, string dropName)
        {
            if (typeName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (script.Length > 0 && script.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (dropName.Length > 0 && dropName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            string idTag = "#" + index.ToString(CultureInfo.InvariantCulture);
            if (idTag.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            string posTag = x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture);
            if (posTag.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            return false;
        }
    }

    /// <summary>
    /// Quick Find dialog (Ctrl+F) for filtering, focusing, and bulk-selecting placed objects on the current map.
    /// </summary>
    public sealed class FindPlacedObjectsDialog : Form
    {
        private readonly Map map;
        private readonly TextBox searchBox;
        private readonly ComboBox modeCombo;
        private readonly ListView resultsList;
        private readonly Label countLabel;
        private readonly Button focusBtn;
        private readonly Button selectAllBtn;
        private List<PlacedObjectMatch> currentMatches = new List<PlacedObjectMatch>();

        public int[] SelectedObjectIndices { get; private set; }
        public bool ShouldFocusFirst { get; private set; }

        public FindPlacedObjectsDialog(Map map)
        {
            this.map = map;
            Text = "Find Placed Objects (Ctrl+F)";
            Width = 780;
            Height = 520;
            MinimumSize = new Size(600, 380);
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;

            var topBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(8, 8, 8, 4),
            };
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            searchBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = EditorTheme.UiRegular,
            };
            modeCombo = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = EditorTheme.UiRegular,
            };
            modeCombo.Items.AddRange(new object[]
            {
                "All placed objects",
                "Has waypoint route",
                "Has script override",
                "Has drop item",
                "Outside map grid",
            });
            modeCombo.SelectedIndex = 0;

            countLabel = new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Padding = new Padding(6, 4, 0, 0),
                Font = EditorTheme.UiBold,
                ForeColor = SystemColors.ControlDarkDark,
            };

            topBar.Controls.Add(new Label { Text = "Filter:", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 4, 0) }, 0, 0);
            topBar.Controls.Add(searchBox, 1, 0);
            topBar.Controls.Add(modeCombo, 2, 0);
            topBar.Controls.Add(countLabel, 3, 0);

            resultsList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = true,
                Font = EditorTheme.UiRegular,
            };
            resultsList.Columns.Add("#", 52);
            resultsList.Columns.Add("Object Type", 210);
            resultsList.Columns.Add("Pos (X, Y)", 92);
            resultsList.Columns.Add("WPs", 46);
            resultsList.Columns.Add("Drop Item", 130);
            resultsList.Columns.Add("Script Override", 210);

            var bottomBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8, 6, 8, 6),
            };
            var closeBtn = new Button { Text = "Close", Width = 78, Height = 28, DialogResult = DialogResult.Cancel };
            focusBtn = new Button { Text = "Focus Selected (Enter)", AutoSize = true, Height = 28, Enabled = false };
            selectAllBtn = new Button { Text = "Select All Matches", AutoSize = true, Height = 28, Enabled = false };

            bottomBar.Controls.Add(closeBtn);
            bottomBar.Controls.Add(focusBtn);
            bottomBar.Controls.Add(selectAllBtn);

            Controls.Add(resultsList);
            Controls.Add(topBar);
            Controls.Add(bottomBar);

            CancelButton = closeBtn;

            searchBox.TextChanged += (s, e) => RefreshResults();
            modeCombo.SelectedIndexChanged += (s, e) => RefreshResults();
            resultsList.SelectedIndexChanged += (s, e) => UpdateButtons();
            resultsList.DoubleClick += (s, e) => CommitSelected(focus: true);
            focusBtn.Click += (s, e) => CommitSelected(focus: true);
            selectAllBtn.Click += (s, e) => CommitAllMatches();

            searchBox.KeyDown += (s, e) => HandleSearchKeyDown(e);
            resultsList.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    CommitSelected(focus: true);
                    e.Handled = true;
                }
            };

            Shown += (s, e) =>
            {
                RefreshResults();
                searchBox.Focus();
            };

            EditorTheme.ApplyToDialog(this);
        }

        private void HandleSearchKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                CommitSelected(focus: true);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down && resultsList.Items.Count > 0)
            {
                int next = resultsList.SelectedIndices.Count > 0
                    ? Math.Min(resultsList.Items.Count - 1, resultsList.SelectedIndices[0] + 1)
                    : 0;
                SelectSingleRow(next);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Up && resultsList.Items.Count > 0)
            {
                int prev = resultsList.SelectedIndices.Count > 0
                    ? Math.Max(0, resultsList.SelectedIndices[0] - 1)
                    : 0;
                SelectSingleRow(prev);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void SelectSingleRow(int rowIdx)
        {
            resultsList.SelectedIndices.Clear();
            resultsList.Items[rowIdx].Selected = true;
            resultsList.Items[rowIdx].Focused = true;
            resultsList.Items[rowIdx].EnsureVisible();
        }

        private void RefreshResults()
        {
            var mode = (PlacedObjectFilterMode)Math.Max(0, modeCombo.SelectedIndex);
            currentMatches = PlacedObjectSearch.Filter(map, searchBox.Text, mode);

            resultsList.BeginUpdate();
            try
            {
                resultsList.Items.Clear();
                foreach (var m in currentMatches)
                {
                    var item = new ListViewItem("#" + m.Index) { Tag = m.Index };
                    item.SubItems.Add(m.TypeName);
                    item.SubItems.Add(m.X + ", " + m.Y);
                    item.SubItems.Add(m.WaypointCount > 0 ? m.WaypointCount.ToString(CultureInfo.InvariantCulture) : "—");
                    item.SubItems.Add(m.DropItemName.Length > 0 ? m.DropItemName : "—");
                    item.SubItems.Add(m.ScriptOverride.Length > 0 ? m.ScriptOverride : "—");
                    resultsList.Items.Add(item);
                }

                if (resultsList.Items.Count > 0)
                    resultsList.Items[0].Selected = true;
            }
            finally
            {
                resultsList.EndUpdate();
            }

            int total = map?.Objects?.Count ?? 0;
            countLabel.Text = currentMatches.Count + " / " + total;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            focusBtn.Enabled = resultsList.SelectedItems.Count > 0;
            selectAllBtn.Enabled = currentMatches.Count > 0;
            selectAllBtn.Text = currentMatches.Count > 0
                ? "Select All Matches (" + currentMatches.Count + ")"
                : "Select All Matches";
        }

        private void CommitSelected(bool focus)
        {
            if (resultsList.SelectedItems.Count == 0) return;
            var ids = new List<int>(resultsList.SelectedItems.Count);
            foreach (ListViewItem item in resultsList.SelectedItems)
                ids.Add((int)item.Tag);
            SelectedObjectIndices = ids.ToArray();
            ShouldFocusFirst = focus;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void CommitAllMatches()
        {
            if (currentMatches.Count == 0) return;
            SelectedObjectIndices = currentMatches.Select(m => m.Index).ToArray();
            ShouldFocusFirst = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public sealed partial class GlTerrainWindow
    {
        public void OpenFindPlacedObjects()
        {
            if (Preview == null || Preview.CurrentMap == null) return;
            using (var dlg = new FindPlacedObjectsDialog(Preview.CurrentMap))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.SelectedObjectIndices == null || dlg.SelectedObjectIndices.Length == 0) return;

                Preview.CancelPlacement();
                Preview.SetObjectSelection(dlg.SelectedObjectIndices);
                if (dlg.ShouldFocusFirst)
                    Preview.FocusSelected();

                if (dlg.SelectedObjectIndices.Length == 1)
                {
                    int idx = dlg.SelectedObjectIndices[0];
                    string name = Preview.PlacedObjectNames()[idx];
                    ShowToast("Focused #" + idx + " " + name + ".");
                }
                else
                {
                    ShowToast("✔ Selected " + dlg.SelectedObjectIndices.Length + " matching objects.");
                }
            }
        }
    }
}
