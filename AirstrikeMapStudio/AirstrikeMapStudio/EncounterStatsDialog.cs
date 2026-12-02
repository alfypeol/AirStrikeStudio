using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public enum EncounterCategory
    {
        Air,
        Ground,
        Naval,
        Boss,
        Pickup,
        Scenery,
    }

    public sealed class EncounterSlice
    {
        public int SliceIndex;
        public int MinY;
        public int MaxY;
        public int CombatCount;
        public int PickupCount;
        public int TotalCount;
    }

    public sealed class EncounterStatsReport
    {
        public int MapWidth;
        public int MapHeight;
        public int TotalObjects;
        public int AirCount;
        public int GroundCount;
        public int NavalCount;
        public int BossCount;
        public int PickupCount;
        public int SceneryCount;
        public int RoutedCount;
        public int ScriptOverrideCount;
        public int DropCarrierCount;
        public int OutOfBoundsCount;
        public int EmptyCombatSlices;
        public int PeakCombatSliceCount;
        public List<EncounterSlice> Slices = new List<EncounterSlice>();
        public List<KeyValuePair<string, int>> TopTypes = new List<KeyValuePair<string, int>>();

        public int CombatTotal => AirCount + GroundCount + NavalCount + BossCount;
    }

    /// <summary>
    /// Pure level-design analyzer producing encounter breakdown and Y-corridor pacing density.
    /// </summary>
    public static class EncounterStatsAnalyzer
    {
        public static EncounterCategory Classify(string typeName, Assets assets)
        {
            string name = (typeName ?? "").ToLowerInvariant();
            string family = "";
            bool onWater = false;

            if (assets != null && assets.Definitions.TryGetValue(typeName ?? "", out var def))
            {
                family = string.IsNullOrEmpty(def.Source) ? "" : Path.GetFileName(def.Source).ToLowerInvariant();
                onWater = def.OnWater;
            }

            if (family == "bosses.obj" || name.Contains("boss"))
                return EncounterCategory.Boss;

            if (family == "items.obj" || family == "powerups.obj" || family == "bonuses.obj"
                || name.StartsWith("item_", StringComparison.Ordinal)
                || name.StartsWith("bonus_", StringComparison.Ordinal)
                || name.StartsWith("powerup_", StringComparison.Ordinal)
                || name.Contains("star"))
                return EncounterCategory.Pickup;

            if (family == "helics.obj" || family == "planes.obj"
                || name.Contains("helic") || name.Contains("plane") || name.Contains("zepp") || name.Contains("fighter"))
                return EncounterCategory.Air;

            if (family == "ships.obj" || family == "boats.obj" || family == "submarines.obj"
                || onWater || name.Contains("ship") || name.Contains("boat") || name.Contains("sub"))
                return EncounterCategory.Naval;

            if (family == "tanks.obj" || family == "cars.obj" || family == "turrets.obj"
                || family == "soldiers.obj" || family == "trains.obj" || family == "cannons.obj"
                || name.Contains("tank") || name.Contains("turret") || name.Contains("cannon")
                || name.Contains("truck") || name.Contains("jeep") || name.Contains("sam")
                || name.Contains("rocket") || name.Contains("gun") || name.Contains("bunker"))
                return EncounterCategory.Ground;

            return EncounterCategory.Scenery;
        }

        public static EncounterStatsReport Analyze(Map map, Assets assets, int sliceCount = 16)
        {
            var r = new EncounterStatsReport();
            if (map == null) return r;

            r.MapWidth = map.Width;
            r.MapHeight = map.Height;
            r.TotalObjects = map.Objects.Count;

            sliceCount = Math.Max(4, Math.Min(32, sliceCount));
            int h = Math.Max(1, map.Height);
            for (int i = 0; i < sliceCount; i++)
            {
                int y0 = (int)Math.Floor(i * (double)h / sliceCount);
                int y1 = (int)Math.Floor((i + 1) * (double)h / sliceCount) - 1;
                if (y1 < y0) y1 = y0;
                r.Slices.Add(new EncounterSlice { SliceIndex = i, MinY = y0, MaxY = y1 });
            }

            var typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in map.Objects)
            {
                string typeName = p.Type < map.Types.Count ? map.Types[p.Type] : $"#{p.Type}";
                typeCounts[typeName] = typeCounts.TryGetValue(typeName, out int c) ? c + 1 : 1;

                if (p.Route != null && p.Route.Count > 0) r.RoutedCount++;
                if (!string.IsNullOrWhiteSpace(p.Script)) r.ScriptOverrideCount++;
                if (p.Setting7 > 0) r.DropCarrierCount++;
                if (p.X < 0 || p.Y < 0 || p.X >= map.Width || p.Y >= map.Height) r.OutOfBoundsCount++;

                var cat = Classify(typeName, assets);
                bool isCombat = false;
                switch (cat)
                {
                    case EncounterCategory.Air: r.AirCount++; isCombat = true; break;
                    case EncounterCategory.Ground: r.GroundCount++; isCombat = true; break;
                    case EncounterCategory.Naval: r.NavalCount++; isCombat = true; break;
                    case EncounterCategory.Boss: r.BossCount++; isCombat = true; break;
                    case EncounterCategory.Pickup: r.PickupCount++; break;
                    default: r.SceneryCount++; break;
                }

                int sliceIdx = (int)Math.Floor((double)p.Y * sliceCount / h);
                sliceIdx = Math.Max(0, Math.Min(sliceCount - 1, sliceIdx));
                var sl = r.Slices[sliceIdx];
                sl.TotalCount++;
                if (isCombat) sl.CombatCount++;
                else if (cat == EncounterCategory.Pickup) sl.PickupCount++;
            }

            foreach (var sl in r.Slices)
            {
                if (sl.CombatCount == 0) r.EmptyCombatSlices++;
                if (sl.CombatCount > r.PeakCombatSliceCount) r.PeakCombatSliceCount = sl.CombatCount;
            }

            r.TopTypes = typeCounts
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();

            return r;
        }
    }

    public sealed class EncounterStatsDialog : Form
    {
        private readonly EncounterStatsReport report;
        private readonly Action<int> jumpToY;

        public EncounterStatsDialog(Map map, Assets assets, Action<int> jumpToY = null)
        {
            this.jumpToY = jumpToY;
            report = EncounterStatsAnalyzer.Analyze(map, assets, 16);

            Text = "Mission Encounter & Pacing Stats";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 520);
            MinimumSize = new Size(640, 440);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            Font = EditorTheme.UiRegular;

            var summary = new Label
            {
                Dock = DockStyle.Top,
                Height = 46,
                Padding = new Padding(12, 8, 12, 6),
                Font = EditorTheme.UiCaptionBold,
                Text =
                    $"Map: {report.MapWidth}×{report.MapHeight}   •   Total: {report.TotalObjects}   •   Combat: {report.CombatTotal}   •   " +
                    $"Pickups/Stars: {report.PickupCount}   •   Routed: {report.RoutedCount}   •   " +
                    $"Script Overrides: {report.ScriptOverrideCount}   •   Drop Carriers: {report.DropCarrierCount}" +
                    (report.OutOfBoundsCount > 0 ? $"   •   Out-of-bounds: {report.OutOfBoundsCount}" : ""),
            };

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 300,
                Padding = new Padding(8, 0, 8, 0),
            };

            // Left pane: Category breakdown + Top Types
            var leftSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 195,
            };

            var catList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            catList.Columns.Add("Category", 160);
            catList.Columns.Add("Count", 60, HorizontalAlignment.Right);
            catList.Columns.Add("Share", 60, HorizontalAlignment.Right);
            AddCatRow(catList, "Air (Helis / Planes)", report.AirCount);
            AddCatRow(catList, "Ground (Tanks / Turrets)", report.GroundCount);
            AddCatRow(catList, "Naval (Ships / Boats)", report.NavalCount);
            AddCatRow(catList, "Bosses", report.BossCount);
            AddCatRow(catList, "Pickups & Stars", report.PickupCount);
            AddCatRow(catList, "Buildings & Scenery", report.SceneryCount);

            var topList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            topList.Columns.Add("Top Object Types", 205);
            topList.Columns.Add("Count", 65, HorizontalAlignment.Right);
            foreach (var kv in report.TopTypes)
                topList.Items.Add(new ListViewItem(new[] { kv.Key, kv.Value.ToString() }));

            leftSplit.Panel1.Controls.Add(catList);
            leftSplit.Panel2.Controls.Add(topList);
            split.Panel1.Controls.Add(leftSplit);

            // Right pane: Y-corridor encounter density bar chart
            var chartHeader = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(4, 4, 4, 0),
                Font = EditorTheme.UiSmallBold,
                Text = $"Corridor Pacing (Y = 0 → {report.MapHeight})  —  Orange: Combat  •  Green: Pickups" +
                       (jumpToY != null ? "  (Click any bar to jump camera)" : ""),
            };

            var chartPanel = new DoubleBufferedPanel { Dock = DockStyle.Fill, Cursor = jumpToY != null ? Cursors.Hand : Cursors.Default };
            chartPanel.Paint += (s, e) => DrawDensityChart(e.Graphics, chartPanel.ClientRectangle);
            chartPanel.Resize += (s, e) => chartPanel.Invalidate();
            chartPanel.MouseClick += (s, e) =>
            {
                if (jumpToY == null || report.Slices.Count == 0) return;
                int topPad = 8, botPad = 24;
                int usableH = Math.Max(1, chartPanel.Height - topPad - botPad);
                int idx = (int)Math.Floor((e.Y - topPad) * (double)report.Slices.Count / usableH);
                if (idx >= 0 && idx < report.Slices.Count)
                {
                    var sl = report.Slices[idx];
                    jumpToY((sl.MinY + sl.MaxY) / 2);
                }
            };

            var chartNote = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Padding = new Padding(4, 2, 4, 0),
                Font = EditorTheme.UiSmall,
                Text = $"Peak wave: {report.PeakCombatSliceCount} combat units/band   •   Quiet bands (0 combat): {report.EmptyCombatSlices}/{report.Slices.Count}",
            };

            split.Panel2.Controls.Add(chartPanel);
            split.Panel2.Controls.Add(chartHeader);
            split.Panel2.Controls.Add(chartNote);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8, 6, 12, 6),
            };
            var closeBtn = new Button { Text = "Close", DialogResult = DialogResult.OK, Width = 84, Height = 26 };
            footer.Controls.Add(closeBtn);
            AcceptButton = closeBtn;
            CancelButton = closeBtn;

            Controls.Add(split);
            Controls.Add(summary);
            Controls.Add(footer);

            EditorTheme.ApplyToDialog(this);
        }

        private void AddCatRow(ListView lv, string label, int count)
        {
            string pct = report.TotalObjects > 0
                ? ((int)Math.Round(count * 100.0 / report.TotalObjects)) + "%"
                : "0%";
            lv.Items.Add(new ListViewItem(new[] { label, count.ToString(), pct }));
        }

        private void DrawDensityChart(Graphics g, Rectangle rect)
        {
            bool dark = EditorTheme.IsDarkMode;
            g.Clear(dark ? Color.FromArgb(15, 23, 42) : Color.White);
            if (report.Slices.Count == 0 || rect.Width < 60 || rect.Height < 60) return;

            int leftPad = 68, rightPad = 14, topPad = 8, botPad = 24;
            int barAreaW = Math.Max(10, rect.Width - leftPad - rightPad);
            int barAreaH = Math.Max(10, rect.Height - topPad - botPad);
            int n = report.Slices.Count;
            float rowH = (float)barAreaH / n;
            int maxVal = Math.Max(1, report.Slices.Max(sl => sl.CombatCount + sl.PickupCount));

            using (var axisPen = new Pen(dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(203, 213, 225)))
            using (var textBrush = new SolidBrush(dark ? Color.FromArgb(203, 213, 225) : Color.FromArgb(51, 65, 85)))
            using (var combatBrush = new SolidBrush(dark ? Color.FromArgb(249, 115, 22) : Color.FromArgb(234, 88, 12)))
            using (var spikeBrush = new SolidBrush(dark ? Color.FromArgb(239, 68, 68) : Color.FromArgb(220, 38, 38)))
            using (var pickupBrush = new SolidBrush(dark ? Color.FromArgb(34, 197, 94) : Color.FromArgb(22, 163, 74)))
            using (var quietBrush = new SolidBrush(dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(241, 245, 249)))
            {
                g.DrawLine(axisPen, leftPad, topPad, leftPad, topPad + barAreaH);

                for (int i = 0; i < n; i++)
                {
                    var sl = report.Slices[i];
                    float y = topPad + i * rowH;
                    float bh = Math.Max(4f, rowH - 3f);

                    string yLabel = $"Y {sl.MinY}–{sl.MaxY}";
                    g.DrawString(yLabel, EditorTheme.UiTiny, textBrush, 4, y + Math.Max(0, (bh - 12f) * 0.5f));

                    if (sl.CombatCount == 0 && sl.PickupCount == 0)
                    {
                        g.FillRectangle(quietBrush, leftPad + 1, y, barAreaW - 2, bh);
                        continue;
                    }

                    float combatW = (float)sl.CombatCount / maxVal * (barAreaW - 34);
                    float pickupW = (float)sl.PickupCount / maxVal * (barAreaW - 34);
                    bool isSpike = sl.CombatCount >= Math.Max(4, (int)Math.Ceiling(report.PeakCombatSliceCount * 0.85));

                    if (combatW > 0)
                        g.FillRectangle(isSpike ? spikeBrush : combatBrush, leftPad + 1, y, combatW, bh);
                    if (pickupW > 0)
                        g.FillRectangle(pickupBrush, leftPad + 1 + combatW, y, pickupW, bh);

                    string countStr = sl.PickupCount > 0 ? $"{sl.CombatCount}+{sl.PickupCount}" : sl.CombatCount.ToString();
                    g.DrawString(countStr, EditorTheme.UiTiny, textBrush, leftPad + 4 + combatW + pickupW, y + Math.Max(0, (bh - 12f) * 0.5f));
                }
            }
        }

        private sealed class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }
    }
}
