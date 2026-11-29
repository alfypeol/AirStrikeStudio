using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Persisted workspace state: window size/maximized, sidebar width,
    /// route-display preferences, recent-object history, and camera
    /// bookmarks. Stored in a simple <c>Key=Value</c> text file.
    /// </summary>
    /// <remarks>
    /// Format (one per line, unknown keys ignored, malformed values fall
    /// back to defaults so a hand-edited file cannot break startup):
    ///
    ///   Width=1100
    ///   Height=820
    ///   Sidebar=380
    ///   RouteScope=0
    ///   Maximized=0
    ///   Routes=1
    ///   Recent0=rocketlauncher_mobile_lgreen
    ///   Recent1=tank_flame
    ///   Bookmark0=16.0,52.0,-90.0,45.0,381.8376618
    ///   Bookmark1=empty
    ///
    /// Bookmark values are five invariant-culture doubles; "empty" is a
    /// cleared slot. Recent entries are ordered newest-first.
    /// </remarks>
    public sealed class WorkspacePreferences
    {
        public int Width = 1100;
        public int Height = 820;
        public int Sidebar = 380;
        public int RouteScope;
        public bool Maximized;
        public bool Routes = true;
        public bool IndependentHandles = true;
        public bool DarkMode;

        // Persisted Test Mission preferences (replaces process-local static fields)
        public int TestMissionSlot = -1;
        public Dictionary<string, string> TestGameExes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool TestTeleportEnabled;
        public double TestTeleportX = 16.0;
        public double TestTeleportY = 0.0;

        private static string NormalizeFolderKey(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder)) return "";
            try { return Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch { return dataFolder.Trim(); }
        }

        public string GetTestGameExe(string dataFolder)
        {
            string key = NormalizeFolderKey(dataFolder);
            if (key.Length > 0 && TestGameExes != null && TestGameExes.TryGetValue(key, out string exe))
                return exe;
            return "";
        }

        public void SetTestGameExe(string dataFolder, string exePath)
        {
            string key = NormalizeFolderKey(dataFolder);
            if (key.Length == 0) return;
            if (TestGameExes == null)
                TestGameExes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(exePath)) TestGameExes.Remove(key);
            else TestGameExes[key] = exePath.Trim();
        }

        /// <summary>Default path of editor-preferences.txt beside the Map Studio binary.</summary>
        public static string DefaultPath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "editor-preferences.txt");

        /// <summary>Reads, mutates, and atomically writes the default preferences file.</summary>
        public static void Update(Action<WorkspacePreferences> mutate, string path = null)
        {
            if (mutate == null) return;
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            try
            {
                var prefs = Read(target);
                mutate(prefs);
                prefs.Write(target);
            }
            catch (Exception logEx) { AppLog.Warn(logEx); }
        }

        /// <summary>Up to five most-recently-used object names, newest first.</summary>
        public List<string> Recent = new List<string>();

        /// <summary>Up to eight most-recently-opened .hsc map file paths, newest first.</summary>
        public List<string> RecentMaps = new List<string>();

        /// <summary>Five camera bookmarks; each entry is null or {CX,CY,Heading,Pitch,Distance}.</summary>
        public double[][] Bookmarks = new double[5][];

        public static WorkspacePreferences Read(string path)
        {
            var result = new WorkspacePreferences();
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq);
                    string raw = line.Substring(eq + 1);

                    switch (key)
                    {
                        case "Width": if (Int(raw, 800, 10000, out int w)) result.Width = w; break;
                        case "Height": if (Int(raw, 600, 10000, out int h)) result.Height = h; break;
                        case "Sidebar": if (Int(raw, 270, 4000, out int s)) result.Sidebar = s; break;
                        case "RouteScope": if (Int(raw, 0, 2, out int sc)) result.RouteScope = sc; break;
                        case "Maximized": result.Maximized = raw.Trim() == "1"; break;
                        case "Routes": result.Routes = raw.Trim() != "0"; break;
                        case "IndependentHandles": result.IndependentHandles = raw.Trim() != "0"; break;
                        case "DarkMode": result.DarkMode = raw.Trim() == "1"; break;
                        case "TestMissionSlot": if (Int(raw, -1, 500, out int tms)) result.TestMissionSlot = tms; break;
                        case "TestTeleportEnabled": result.TestTeleportEnabled = raw.Trim() == "1"; break;
                        case "TestTeleportX":
                            if (double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double tx) && tx >= 0 && tx <= 500)
                                result.TestTeleportX = tx;
                            break;
                        case "TestTeleportY":
                            if (double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ty) && ty >= 0 && ty <= 4000)
                                result.TestTeleportY = ty;
                            break;

                        default:
                            if (key.StartsWith("TestGameExe|", StringComparison.Ordinal))
                            {
                                string folderKey = key.Substring("TestGameExe|".Length).Trim();
                                if (folderKey.Length > 0 && !string.IsNullOrWhiteSpace(raw))
                                    result.TestGameExes[folderKey] = raw.Trim();
                            }
                            else if (key.StartsWith("RecentMap", StringComparison.Ordinal)
                                && int.TryParse(key.Substring(9), NumberStyles.Integer,
                                                CultureInfo.InvariantCulture, out int rmi)
                                && rmi >= 0 && rmi < 8
                                && !string.IsNullOrWhiteSpace(raw))
                            {
                                result.RecentMaps.Add(raw.Trim());
                            }
                            else if (key.StartsWith("Recent", StringComparison.Ordinal)
                                && int.TryParse(key.Substring(6), NumberStyles.Integer,
                                                CultureInfo.InvariantCulture, out int ri)
                                && ri >= 0 && ri < 5
                                && !string.IsNullOrWhiteSpace(raw))
                            {
                                result.Recent.Add(raw);
                            }
                            else if (key.StartsWith("Bookmark", StringComparison.Ordinal)
                                && int.TryParse(key.Substring(8), NumberStyles.Integer,
                                                CultureInfo.InvariantCulture, out int bi)
                                && bi >= 0 && bi < 5)
                            {
                                result.Bookmarks[bi] = ParseBookmark(raw);
                            }
                            break;
                    }
                }
            }
            catch (IOException logEx) { AppLog.Warn(logEx); }
            catch (UnauthorizedAccessException logEx) { AppLog.Warn(logEx); }
            return result;
        }

        private static bool Int(string raw, int min, int max, out int value) =>
            int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            && value >= min && value <= max;

        private static double[] ParseBookmark(string raw)
        {
            if (raw.Trim() == "empty") return null;

            var parts = raw.Split(',');
            if (parts.Length != 5) return null;

            var values = new double[5];
            for (int i = 0; i < 5; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Float,
                                     CultureInfo.InvariantCulture, out values[i])
                    || double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    return null;
            }
            return values;
        }

        public void Write(string path)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var lines = new List<string>
                {
                    "Width="      + Width,
                    "Height="     + Height,
                    "Sidebar="    + Sidebar,
                    "RouteScope=" + RouteScope,
                    "Maximized="  + (Maximized ? 1 : 0),
                    "Routes="     + (Routes    ? 1 : 0),
                    "IndependentHandles=" + (IndependentHandles ? 1 : 0),
                    "DarkMode="   + (DarkMode  ? 1 : 0),
                    "TestMissionSlot=" + TestMissionSlot,
                    "TestTeleportEnabled=" + (TestTeleportEnabled ? 1 : 0),
                    "TestTeleportX=" + TestTeleportX.ToString("0.##", CultureInfo.InvariantCulture),
                    "TestTeleportY=" + TestTeleportY.ToString("0.##", CultureInfo.InvariantCulture),
                };

                if (TestGameExes != null)
                {
                    foreach (var kv in TestGameExes)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            lines.Add("TestGameExe|" + kv.Key + "=" + kv.Value);
                    }
                }

                for (int i = 0; i < Recent.Count && i < 5; i++)
                    lines.Add("Recent" + i + "=" + Recent[i]);

                for (int i = 0; i < RecentMaps.Count && i < 8; i++)
                    lines.Add("RecentMap" + i + "=" + RecentMaps[i]);

                for (int i = 0; i < 5; i++)
                {
                    var b = Bookmarks != null && i < Bookmarks.Length ? Bookmarks[i] : null;
                    if (b == null || b.Length != 5)
                    {
                        lines.Add("Bookmark" + i + "=empty");
                        continue;
                    }
                    lines.Add("Bookmark" + i + "=" + string.Join(",", new[]
                    {
                        b[0].ToString("R", CultureInfo.InvariantCulture),
                        b[1].ToString("R", CultureInfo.InvariantCulture),
                        b[2].ToString("R", CultureInfo.InvariantCulture),
                        b[3].ToString("R", CultureInfo.InvariantCulture),
                        b[4].ToString("R", CultureInfo.InvariantCulture),
                    }));
                }

                File.WriteAllLines(temp, lines);

                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException logEx) { AppLog.Warn(logEx); }
                catch (UnauthorizedAccessException logEx) { AppLog.Warn(logEx); }
            }
        }
    }

    public sealed partial class GlTerrainWindow
    {
        /// <summary>Depth-first enumeration of every control, including nested ones.</summary>
        private static IEnumerable<Control> PreferenceControls(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                yield return control;
                foreach (var child in PreferenceControls(control))
                    yield return child;
            }
        }

        public void ConnectWorkspacePreferences(string path)
        {
            var preferences = WorkspacePreferences.Read(path);

            var split = PreferenceControls(this).OfType<SplitContainer>().First(c => c.Orientation == Orientation.Vertical);
            var route = PreferenceControls(this).OfType<CheckBox>().Single(c => c.Text == "Route");
            var scope = PreferenceControls(this).OfType<ComboBox>().Single(
                c => c.Items.Count == 3 && Convert.ToString(c.Items[0]) == "Active object");

            Action<WorkspacePreferences> apply = value =>
            {
                WindowState = FormWindowState.Normal;

                Rectangle area = Screen.FromControl(this).WorkingArea;
                Size = new Size(
                    Math.Max(MinimumSize.Width, Math.Min(value.Width, area.Width)),
                    Math.Max(MinimumSize.Height, Math.Min(value.Height, area.Height)));

                route.Checked = value.Routes;
                scope.SelectedIndex = value.RouteScope;
                Preview.IndependentHandles = value.IndependentHandles;
                ApplyTheme(value.DarkMode);

                // Restore bookmarks and recent objects before the visible
                // layout settles, so the toolbar dropdown and the 1..5 jump
                // shortcuts work on the first interaction.
                for (int i = 0; i < 5; i++)
                    Preview.SetBookmark(i,
                        value.Bookmarks != null && i < value.Bookmarks.Length
                            ? value.Bookmarks[i] : null);

                if (value.Recent != null)
                {
                    RecentObjects.Clear();
                    RecentObjects.AddRange(value.Recent);
                }

                if (value.RecentMaps != null)
                {
                    RecentMaps.Clear();
                    RecentMaps.AddRange(value.RecentMaps);
                }
                if (!string.IsNullOrEmpty(currentDocumentPath) && File.Exists(currentDocumentPath))
                    RecordRecentMap(currentDocumentPath);

                if (value.Maximized) WindowState = FormWindowState.Maximized;
                PerformLayout();

                int maximum = split.Width - split.SplitterWidth - split.Panel2MinSize;
                if (maximum >= split.Panel1MinSize)
                    split.SplitterDistance = Math.Max(split.Panel1MinSize,
                        Math.Min(maximum, split.Width - split.SplitterWidth - value.Sidebar));
            };

            Shown += (s, e) => apply(preferences);

            FormClosed += (s, e) =>
            {
                Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                var latest = WorkspacePreferences.Read(path);
                var value = new WorkspacePreferences
                {
                    Width = bounds.Width,
                    Height = bounds.Height,
                    Maximized = WindowState == FormWindowState.Maximized,
                    Sidebar = split.Panel2.Width,
                    Routes = Preview.ShowRoute,
                    RouteScope = Preview.RouteDisplayScope,
                    IndependentHandles = Preview.IndependentHandles,
                    DarkMode = DarkModeEnabled,
                    TestMissionSlot = latest.TestMissionSlot,
                    TestGameExes = new Dictionary<string, string>(latest.TestGameExes, StringComparer.OrdinalIgnoreCase),
                    TestTeleportEnabled = latest.TestTeleportEnabled,
                    TestTeleportX = latest.TestTeleportX,
                    TestTeleportY = latest.TestTeleportY,
                    Recent = new List<string>(RecentObjects),
                    RecentMaps = new List<string>(RecentMaps),
                    Bookmarks = new double[5][],
                };

                // Preview is still alive here; GlTerrainControl is disposed
                // with the parent form, which happens after FormClosed.
                for (int i = 0; i < 5; i++)
                    value.Bookmarks[i] = Preview.GetBookmark(i);

                try { value.Write(path); }
                catch (Exception error)
                {
                    MessageBox.Show(this,
                        "View preferences could not be saved. Your map is unaffected.\r\n" + error.Message,
                        "Editor preferences");
                }
            };

            var reset = new Button { Text = "Reset view preferences", AutoSize = true };
            reset.Click += (s, e) => apply(new WorkspacePreferences());
            documentTabs.TabPages.Cast<TabPage>().Single(t => t.Text == "View & camera")
                .Controls.OfType<FlowLayoutPanel>().Single().Controls.Add(reset);
        }
    }
}