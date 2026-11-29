using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// One issue found by <see cref="MapChecks.Run"/>.
    /// </summary>
    public sealed class MapIssue
    {
        public string Severity;
        public string Message;
        public int ObjectIndex = -1;
        public int WaypointIndex = -1;

        public MapIssue(string severity, string message, int obj = -1, int waypoint = -1)
        {
            Severity = severity;
            Message = message;
            ObjectIndex = obj;
            WaypointIndex = waypoint;
        }
    }

    /// <summary>
    /// The "Check map" validator. Runs structural, asset, and mission
    /// consistency checks against a loaded map, without modifying it.
    /// </summary>
    public static class MapChecks
    {
        public static List<MapIssue> Run(Map map, string dataFolder, string mapPath, string environmentProfile)
        {
            var result = new List<MapIssue>();

            if (map == null)
            {
                result.Add(new MapIssue("Error", "No map is open."));
                return result;
            }

            // First: does the map itself round-trip?
            try
            {
                Map.Load(map.Bytes());
            }
            catch (Exception ex)
            {
                result.Add(new MapIssue("Error", "Map cannot be reopened safely: " + ex.Message));
            }

            using (var assets = new Assets())
            {
                try
                {
                    assets.Open(dataFolder);
                }
                catch (Exception ex)
                {
                    result.Add(new MapIssue("Error", "Cannot check game assets: " + ex.Message));
                    return result;
                }

                var particleTextures = LoadParticleTextures(dataFolder);

                for (int i = 0; i < map.Objects.Count; i++)
                    CheckObject(map, assets, particleTextures, result, i);

                CheckMissionReferences(assets, dataFolder, mapPath, environmentProfile, result);
            }

            return result
                .OrderBy(i => i.Severity == "Error"   ? 0
                            : i.Severity == "Warning" ? 1
                            : i.Severity == "Caution" ? 2
                            : 3)
                .ToList();
        }

        private static Dictionary<string, string> LoadParticleTextures(string dataFolder)
        {
            // Load particle-system textures by scanning particles/**.ps.
            // These names (PS_GUNSMOKE, PS_MISIL, ...) are referenced by
            // .obj files' attach lines but aren't in the object definition
            // table; they need their own lookup.
            var particleTextures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string particleFolder = Path.Combine(dataFolder, "particles");
            if (!Directory.Exists(particleFolder))
                return particleTextures;

            foreach (string ps in Directory.GetFiles(particleFolder, "*.ps", SearchOption.AllDirectories))
            {
                string text = Regex.Replace(File.ReadAllText(ps), @"//[^\r\n]*", "");
                foreach (Match part in Regex.Matches(text, @"(?m)^\s*([\w#.-]+)\s*\{([^{}]*)\}"))
                {
                    particleTextures[part.Groups[1].Value] =
                        MissionPreset.Quoted(part.Groups[2].Value, "texture");
                }
            }

            return particleTextures;
        }

        private static void CheckFileExists(
            Assets assets, List<MapIssue> result, string relative, string label, int obj)
        {
            if (string.IsNullOrEmpty(relative)) return;
            try
            {
                if (!File.Exists(assets.Resolve(relative)))
                    result.Add(new MapIssue("Error", label + " was not found: " + relative, obj));
            }
            catch (Exception ex)
            {
                result.Add(new MapIssue("Error", label + ": " + ex.Message, obj));
            }
        }

        private static void CheckObject(
            Map map,
            Assets assets,
            Dictionary<string, string> particleTextures,
            List<MapIssue> result,
            int index)
        {
            var p = map.Objects[index];

            // ── Structure ────────────────────────────────────────
            if (p.X >= map.Width || p.Y >= map.Height)
                result.Add(new MapIssue("Warning", "Spawn is outside the map grid.", index));

            // ── Drop entry ───────────────────────────────────────
            if (p.Setting7 > map.Drops.Count)
            {
                result.Add(new MapIssue("Error", "Drop-item number refers to a missing table entry.", index));
            }
            else if (p.Setting7 > 0 && !assets.Definitions.ContainsKey(map.Drops[p.Setting7 - 1]))
            {
                result.Add(new MapIssue(
                    "Warning", "Drop-item definition was not found: " + map.Drops[p.Setting7 - 1], index));
            }

            // ── Per-object script override ───────────────────────
            CheckFileExists(assets, result, p.Script, "Override script", index);

            if (p.Type >= map.Types.Count)
            {
                result.Add(new MapIssue("Error", "Object type refers to a missing table entry.", index));
                return;
            }

            string name = map.Types[p.Type];
            CheckObjectAssembly(assets, particleTextures, result, index, p, name);
            CheckWaypointsAndRoute(map, result, index, p, name);
        }

        private static void CheckObjectAssembly(
            Assets assets,
            Dictionary<string, string> particleTextures,
            List<MapIssue> result,
            int index,
            Placement p,
            string name)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool anyWaypointScript = false;

            void checkScr(string scrPath, string label)
            {
                if (string.IsNullOrEmpty(scrPath)) return;
                CheckFileExists(assets, result, scrPath, label, index);
                try
                {
                    string full = assets.Resolve(scrPath);
                    if (File.Exists(full))
                    {
                        var scr = ScrFile.Parse(File.ReadAllBytes(full));
                        if (scr.CallsWaypointFunctions)
                            anyWaypointScript = true;
                    }
                }
                catch (Exception ex)
                {
                    result.Add(new MapIssue(
                        "Error", label + " is not a valid RCSL .scr file (" + scrPath + "): " + ex.Message, index));
                }
            }

            if (p.Script.Length > 0)
                checkScr(p.Script, "Override script");

            void inspect(string type, bool root)
            {
                if (!seen.Add(type)) return;

                if (!assets.Definitions.TryGetValue(type, out var def))
                {
                    if (particleTextures.TryGetValue(type, out string texture))
                    {
                        CheckFileExists(assets, result, texture, type + " particle texture", index);
                        return;
                    }

                    result.Add(new MapIssue(
                        root ? "Warning" : "Caution",
                        "Definition was not found by the object/particle readers: " + type,
                        index));
                    return;
                }

                CheckFileExists(assets, result, def.Model, type + " model", index);
                CheckFileExists(assets, result, def.Skin,  type + " skin",  index);

                // The root object's definition script is only used if
                // there's no map override; attachments' scripts are
                // always loaded.
                if (!root || p.Script.Length == 0)
                    checkScr(def.Script, type + " script");

                foreach (var attachment in def.Attachments)
                    inspect(attachment.ObjectName, false);
            }

            inspect(name, true);

            if (p.Route.Count > 0 && !anyWaypointScript)
            {
                result.Add(new MapIssue(
                    "Caution",
                    "Object has " + p.Route.Count + " waypoint(s), but its .scr script does not call MoveToNextWP / lMoveToNextWP.",
                    index));
            }
        }

        private static void CheckWaypointsAndRoute(
            Map map, List<MapIssue> result, int index, Placement p, string name)
        {
            for (int j = 0; j < p.Route.Count; j++)
            {
                var w = p.Route[j];

                if (w.X < 0 || w.Y < 0 || w.X >= map.Width || w.Y >= map.Height)
                    result.Add(new MapIssue("Warning", "Waypoint " + (j + 1) + " is outside the map grid.", index, j));

                if (float.IsNaN(w.AX) || float.IsInfinity(w.AX)
                    || float.IsNaN(w.AY) || float.IsInfinity(w.AY)
                    || float.IsNaN(w.BX) || float.IsInfinity(w.BX)
                    || float.IsNaN(w.BY) || float.IsInfinity(w.BY)
                    || float.IsNaN(w.Value) || float.IsInfinity(w.Value))
                {
                    result.Add(new MapIssue("Error", "Waypoint " + (j + 1) + " contains a non-finite number.", index, j));
                }
                else if (w.Value < 0)
                {
                    result.Add(new MapIssue("Caution", "Negative waypoint wait value; behavior depends on the script.", index, j));
                }
            }

            if (RouteTools.AheadOfSpawn(p))
            {
                result.Add(new MapIssue(
                    "Caution",
                    "Route extends ahead of spawn Y. Check encounter activation " +
                    "in-game; this is not a proven error.",
                    index));
            }

            if (name == "rocketlauncher_mobile_lgreen"
                && p.Script.Length == 0
                && p.Route.Count > 0
                && p.Link == 0)
            {
                result.Add(new MapIssue(
                    "Caution",
                    "This tested launcher disables its weapons after finishing " +
                    "a non-looping route and final wait.",
                    index, p.Route.Count - 1));
            }
        }

        private static void CheckMissionReferences(
            Assets assets,
            string dataFolder,
            string mapPath,
            string environmentProfile,
            List<MapIssue> result)
        {
            try
            {
                string levelsPath = Path.Combine(dataFolder, "maps", "levels.txt");
                if (!File.Exists(levelsPath))
                {
                    result.Add(new MapIssue("Warning", "levels.txt is missing; mission assignment could not be checked."));
                    return;
                }

                var doc = new MissionDocument(levelsPath);
                var matches = doc.Entries.Where(e =>
                {
                    try
                    {
                        return mapPath.Length > 0
                            && string.Equals(
                                MissionSettings.FullPath(dataFolder, MissionPreset.Quoted(e.Block, "map")),
                                Path.GetFullPath(mapPath),
                                StringComparison.OrdinalIgnoreCase);
                    }
                    catch (Exception logEx)
                    {
                        AppLog.Warn(logEx);
                        return false;
                    }
                }).ToList();

                if (matches.Count == 0)
                {
                    result.Add(new MapIssue(
                        "Info",
                        "No mission currently points to this map. " +
                        "Assign it in Mission settings before playing."));
                }

                if (matches.Count > 1)
                {
                    result.Add(new MapIssue(
                        "Warning",
                        "Multiple missions use this map; their environments " +
                        "may differ. Select the intended mission in-game."));
                }

                foreach (var entry in matches)
                    CheckMissionEntry(assets, mapPath, environmentProfile, entry, result);
            }
            catch (Exception ex)
            {
                result.Add(new MapIssue("Warning", "Mission settings could not be fully checked: " + ex.Message));
            }
        }

        private static void CheckMissionEntry(
            Assets assets,
            string mapPath,
            string environmentProfile,
            MissionEntry entry,
            List<MapIssue> result)
        {
            var settings = MissionSettings.Read(entry.Block);

            CheckFileExists(assets, result, settings.WaterEnabled ? settings.WaterTexture : "", "Mission water texture", -1);

            for (int n = 1; n <= 4; n++)
            {
                CheckFileExists(
                    assets, result,
                    Path.Combine(settings.TextureFolder, "texture" + n + ".tga"),
                    "Mission ground texture", -1);
            }

            if (settings.MaximumHeight <= settings.MinimumHeight)
                result.Add(new MapIssue("Error", "Mission height maximum must exceed its minimum."));

            if (settings.FogEnabled && settings.FogEnd <= settings.FogStart)
                result.Add(new MapIssue("Error", "Mission fog end must exceed its start."));

            // Compare the map's stored environment profile to the mission's. The game uses the mission's.
            string stored = environmentProfile ?? MissionPreset.ReadProfile(mapPath);
            if (stored == null) return;

            var saved = MissionSettings.Read(stored);
            saved.MapFile = settings.MapFile;

            var expected = settings.Fields();
            var differences = saved.Fields()
                .Where(kv => kv.Key != "map" && kv.Value != expected[kv.Key])
                .Select(kv => kv.Key)
                .ToArray();

            if (differences.Length > 0)
            {
                result.Add(new MapIssue(
                    "Warning",
                    "Saved environment profile differs from " + entry + ": " +
                    string.Join(", ", differences) +
                    ". The game uses the mission settings."));
            }
        }
    }

    /// <summary>
    /// The "Check map" results dialog.
    /// </summary>
    public sealed class MapCheckDialog : Form
    {
        public MapIssue SelectedIssue;

        private readonly ListView list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
        };

        public MapCheckDialog(List<MapIssue> issues, bool saving)
        {
            Text = saving ? "Check map before saving" : "Map checks";
            Width = 920;
            Height = 540;
            MinimumSize = new Size(700, 360);
            StartPosition = FormStartPosition.CenterParent;

            list.Columns.Add("Level", 85);
            list.Columns.Add("Object / waypoint", 135);
            list.Columns.Add("Finding", 650);

            foreach (var issue in issues)
            {
                var row = new ListViewItem(issue.Severity) { Tag = issue };
                row.SubItems.Add(issue.ObjectIndex < 0
                    ? "Map / mission"
                    : "#" + issue.ObjectIndex + (issue.WaypointIndex < 0 ? "" : " / WP " + (issue.WaypointIndex + 1)));
                row.SubItems.Add(issue.Message);
                list.Items.Add(row);
            }

            var summary = new Label
            {
                Dock = DockStyle.Top,
                Height = 55,
                Padding = new Padding(7),
                Text = issues.Count == 0
                    ? "No issues found by these checks. This does not verify gameplay behavior."
                    : string.Join("   ", issues
                        .GroupBy(i => i.Severity)
                        .Select(g => g.Key + ": " + g.Count())
                        .ToArray()) +
                      "\r\nSelect a finding to read it below. Cautions need in-game testing; " +
                      "no automatic changes are made.",
            };

            var detail = new TextBox
            {
                Dock = DockStyle.Bottom,
                Height = 68,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
            };

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40 };
            var select = new Button { Text = "Select object", AutoSize = true, Enabled = false };
            var close  = new Button
            {
                Text = saving ? "Cancel save" : "Close",
                AutoSize = true,
                DialogResult = DialogResult.Cancel,
            };

            Action jump = () =>
            {
                if (list.SelectedItems.Count == 0) return;
                var issue = (MapIssue)list.SelectedItems[0].Tag;
                if (issue.ObjectIndex < 0) return;
                SelectedIssue = issue;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            select.Click         += (s, e) => jump();
            list.DoubleClick     += (s, e) => jump();
            list.SelectedIndexChanged += (s, e) =>
            {
                var issue = list.SelectedItems.Count == 0
                    ? null
                    : (MapIssue)list.SelectedItems[0].Tag;
                select.Enabled = issue != null && issue.ObjectIndex >= 0;
                detail.Text    = issue == null ? "" : issue.Message;
            };

            buttons.Controls.Add(select);
            if (saving)
            {
                var save = new Button { Text = "Save anyway", AutoSize = true, DialogResult = DialogResult.OK };
                buttons.Controls.Add(save);
            }
            buttons.Controls.Add(close);

            CancelButton = close;

            Controls.Add(list);
            Controls.Add(detail);
            Controls.Add(buttons);
            Controls.Add(summary);
        }
    }

    public partial class Studio
    {
        private Action<int, int> checkFocus;

        private bool ShowMapChecks(IWin32Window owner, string path, bool saving)
        {
            var issues = MapChecks.Run(map, assets.Root, path, environmentOverride);

            if (saving && !issues.Any(i => i.Severity == "Error" || i.Severity == "Warning"))
                return true;

            using (var dialog = new MapCheckDialog(issues, saving))
            {
                var answer = dialog.ShowDialog(owner);

                if (dialog.SelectedIssue != null)
                {
                    var issue = dialog.SelectedIssue;
                    if (checkFocus != null)
                    {
                        checkFocus(issue.ObjectIndex, issue.WaypointIndex);
                    }
                    else
                    {
                        SelectObject(issue.ObjectIndex, issue.WaypointIndex, false);
                    }
                }

                return answer == DialogResult.OK;
            }
        }
    }

    public sealed partial class GlTerrainControl
    {
        public void FocusCheckIssue(int index, int waypoint)
        {
            if (index < 0 || index >= map.Objects.Count) return;

            CancelPlacement();
            selectionState.SetSelection(new[] { index }, map.Objects.Count);
            RouteRows();
            RouteWaypoint = waypoint >= 0 && waypoint < map.Objects[index].Route.Count ? waypoint : -1;

            var p = map.Objects[index];
            CenterX = Math.Max(0, Math.Min(map.Width,  p.X));
            CenterY = Math.Max(0, Math.Min(map.Height, p.Y));
            ShowRoute = true;
            NotifySelection();
            Changed();
        }
    }

    public sealed partial class GlTerrainWindow
    {
        public void ConnectMapChecks(Action check)
        {
            runMapChecks = check;
            Action trigger = () => { Validate(); check(); };
            if (menuMapChecks != null) menuMapChecks.Click += (s, e) => trigger();

            var b = new Button { Text = "Check map…", AutoSize = true };
            b.Click += (s, e) => trigger();
            AddDocumentTool(b);
        }
    }
}