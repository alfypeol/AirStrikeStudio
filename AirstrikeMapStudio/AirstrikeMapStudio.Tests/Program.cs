using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using AirstrikeStudio;

namespace AirstrikeMapStudio.Tests
{
    internal static class Program
    {
        private static int passed;
        private static int failed;

        private static void Check(bool cond, string name)
        {
            if (cond)
            {
                passed++;
            }
            else
            {
                failed++;
                Console.Error.WriteLine("FAIL: " + name);
            }
        }

        private static void RunSelectionTests()
        {
            var s = new SelectionState();
            Check(s.SelectedIndex == -1 && s.SelectedObjects.Length == 0, "SelectionState initial empty");

            s.Pick(2, false, 5);
            Check(s.SelectedIndex == 2 && s.SelectedObjects.SequenceEqual(new[] { 2 }), "SelectionState single pick");

            s.Pick(4, true, 5);
            Check(s.SelectedIndex == 4 && s.SelectedObjects.SequenceEqual(new[] { 2, 4 }), "SelectionState toggle add");

            s.Pick(2, true, 5);
            Check(s.SelectedIndex == 4 && s.SelectedObjects.SequenceEqual(new[] { 4 }), "SelectionState toggle remove");

            s.Pick(-1, false, 5);
            Check(s.SelectedIndex == -1 && s.SelectedObjects.Length == 0, "SelectionState clear");

            s.SetSelection(new[] { -1, 1, 99, 3 }, 5);
            Check(s.SelectedObjects.SequenceEqual(new[] { 1, 3 }), "SelectionState clamps out-of-range");

            var placements = new List<Placement>
            {
                new Placement { X = 32760, Y = -32760 },
                new Placement { X = 100, Y = 100 }
            };
            Check(SelectionState.CanShiftGroup(placements, new[] { 0, 1 }, 7, -8), "CanShiftGroup within int16");
            Check(!SelectionState.CanShiftGroup(placements, new[] { 0, 1 }, 8, 0), "CanShiftGroup rejects > MaxValue");
            Check(!SelectionState.CanShiftGroup(placements, new[] { 0, 1 }, 0, -9), "CanShiftGroup rejects < MinValue");
        }

        private static MeshGeometry3D MakeBoxMesh(double cx, double cy, double cz, double half)
        {
            var mesh = new MeshGeometry3D();
            double x0 = cx - half, x1 = cx + half;
            double y0 = cy - half, y1 = cy + half;
            double z0 = cz - half, z1 = cz + half;

            mesh.Positions.Add(new Point3D(x0, y0, z0));
            mesh.Positions.Add(new Point3D(x1, y0, z0));
            mesh.Positions.Add(new Point3D(x1, y1, z0));
            mesh.Positions.Add(new Point3D(x0, y1, z0));
            mesh.Positions.Add(new Point3D(x0, y0, z1));
            mesh.Positions.Add(new Point3D(x1, y0, z1));
            mesh.Positions.Add(new Point3D(x1, y1, z1));
            mesh.Positions.Add(new Point3D(x0, y1, z1));

            int[] tris =
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                2, 3, 7, 2, 7, 6,
                1, 2, 6, 1, 6, 5,
                3, 0, 4, 3, 4, 7
            };
            foreach (int t in tris) mesh.TriangleIndices.Add(t);
            return mesh;
        }

        private static int BrutePickClosest(Model3DGroup scene, Dictionary<GeometryModel3D, int> ids, Point3D o, Vector3D d)
        {
            double closest = double.MaxValue;
            int selected = -1;
            foreach (var child in scene.Children)
            {
                if (child is not GeometryModel3D g) continue;
                if (g.Geometry is not MeshGeometry3D mesh) continue;
                for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
                {
                    double hit = GlTerrainControl.RayTriangle(
                        o, d,
                        mesh.Positions[mesh.TriangleIndices[i]],
                        mesh.Positions[mesh.TriangleIndices[i + 1]],
                        mesh.Positions[mesh.TriangleIndices[i + 2]]);
                    if (hit > 1 && hit < closest)
                    {
                        closest = hit;
                        selected = ids.TryGetValue(g, out int id) ? id : -1;
                    }
                }
            }
            return selected;
        }

        private static void RunSpatialIndexTests()
        {
            var scene = new Model3DGroup();
            var ids = new Dictionary<GeometryModel3D, int>();
            var mat = new DiffuseMaterial(Brushes.Gray);
            var rng = new Random(12345);

            for (int i = 0; i < 150; i++)
            {
                double x = (rng.NextDouble() - 0.5) * 4000.0;
                double y = (rng.NextDouble() - 0.5) * 4000.0;
                double z = rng.NextDouble() * 400.0;
                var model = new GeometryModel3D(MakeBoxMesh(x, y, z, 30.0), mat);
                scene.Children.Add(model);
                ids[model] = i;
            }

            var index = new ScenePickIndex();
            bool allMatch = true;
            for (int r = 0; r < 100; r++)
            {
                var origin = new Point3D((rng.NextDouble() - 0.5) * 3000.0, (rng.NextDouble() - 0.5) * 3000.0, 1200.0);
                var dir = new Vector3D(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5, -1.0);
                dir.Normalize();

                int expected = BrutePickClosest(scene, ids, origin, dir);
                int actual = index.PickClosest(scene, ids, origin, dir);
                if (expected != actual)
                {
                    allMatch = false;
                    Console.Error.WriteLine($"Ray {r} mismatch: expected={expected}, actual={actual}");
                    break;
                }
            }
            Check(allMatch, "ScenePickIndex matches brute-force RayTriangle on 100 rays");
        }

        private static void RunMapRoundTripTests()
        {
            string[] mapDirs =
            {
                @"E:\AirStrike3D_Modded_Native_Win64\data\maps",
                @"E:\AirStrike3D\data\maps"
            };
            string dir = mapDirs.FirstOrDefault(Directory.Exists);
            if (dir == null)
            {
                Console.WriteLine("SKIP: No stock maps directory found for .hsc round-trip.");
                return;
            }

            var files = Directory.GetFiles(dir, "*.hsc");
            int exact = 0;
            foreach (string f in files)
            {
                byte[] orig = File.ReadAllBytes(f);
                var map = Map.Load(orig);
                byte[] saved = map.Bytes();
                byte[] cloned = map.Clone().Bytes();
                if (orig.SequenceEqual(saved) && orig.SequenceEqual(cloned)) exact++;
                else Console.Error.WriteLine("Map round-trip mismatch: " + Path.GetFileName(f));
            }
            Check(files.Length > 0 && exact == files.Length, $"Map .hsc byte-exact round-trip ({exact}/{files.Length})");
        }

        private static void RunScriptRoundTripTests()
        {
            string[] scriptDirs =
            {
                @"E:\AirStrike3D_Modded_Native_Win64\data\scripts",
                @"E:\AirStrike3D\data\scripts"
            };
            string dir = scriptDirs.FirstOrDefault(Directory.Exists);
            if (dir == null)
            {
                Console.WriteLine("SKIP: No scripts directory found for ScrFile round-trip.");
                return;
            }

            var files = Directory.GetFiles(dir, "*.scr", SearchOption.AllDirectories)
                .Where(f => f.IndexOf("vm_lab_", StringComparison.OrdinalIgnoreCase) < 0)
                .ToArray();
            int exact = 0;
            foreach (string f in files)
            {
                byte[] orig = File.ReadAllBytes(f);
                var scr = ScrFile.Parse(orig);
                string asm = scr.Disassemble();
                byte[] rebuilt = ScrFile.Assemble(asm).Build();
                if (orig.SequenceEqual(rebuilt)) exact++;
                else Console.Error.WriteLine("Script round-trip mismatch: " + f);
            }
            Check(files.Length > 0 && exact == files.Length, $"ScrFile disasm->asm byte-exact round-trip ({exact}/{files.Length})");
        }

        private static void RunSculptMathTests()
        {
            Check(TerrainSculptMath.BrushWeight(0, 4, 1) == 1.0, "BrushWeight center is 1");
            Check(TerrainSculptMath.BrushWeight(4, 4, 1) == 0.0, "BrushWeight rim is 0");
            Check(TerrainSculptMath.BrushWeight(2, 4, 0) == 1.0, "BrushWeight hard brush inside radius is 1");

            const int w = 5, h = 5;
            var orig = new uint[w * h];
            for (int i = 0; i < orig.Length; i++) orig[i] = 0x12340050u; // preserves high 24 tile bits
            var draft = (uint[])orig.Clone();
            var weights = new double[w * h];

            TerrainSculptMath.SculptSample(orig, draft, weights, w, h, 2.5, 2.5, 2.0, 20);
            int centerIdx = 2 * w + 2;
            Check((draft[centerIdx] & 0xFFFFFF00u) == 0x12340000u, "Sculpt preserves high 24 tile bits");
            Check((draft[centerIdx] & 0xFFu) > 0x50u, "Sculpt raises center height");

            // Monotone within stroke: re-applying at same spot does not double-apply.
            uint before = draft[centerIdx];
            TerrainSculptMath.SculptSample(orig, draft, weights, w, h, 2.5, 2.5, 2.0, 20);
            Check(draft[centerIdx] == before, "Sculpt is monotone within stroke");

            // Flatten toward target 0x20 clamped to |amount|=10.
            draft = (uint[])orig.Clone();
            weights = new double[w * h];
            TerrainSculptMath.SculptToolSample(orig, draft, weights, w, h, 2.5, 2.5, 2.0, 10, 1, 0x20, 0.0);
            Check((draft[centerIdx] & 0xFFu) == 0x46u, "Sculpt flatten clamps delta to -10");
        }

        private static void RunRouteAndTileMathTests()
        {
            var a = new Waypoint { X = 0, Y = 0, BX = 10, BY = 0 };
            var b = new Waypoint { X = 20, Y = 10, AX = 10, AY = 10 };
            RouteMath.EvaluateBezier(a, b, 0.0, out double x0, out double y0);
            RouteMath.EvaluateBezier(a, b, 1.0, out double x1, out double y1);
            Check(Math.Abs(x0 - 0.0) < 1e-9 && Math.Abs(y0 - 0.0) < 1e-9, "RouteMath Bezier t=0");
            Check(Math.Abs(x1 - 20.0) < 1e-9 && Math.Abs(y1 - 10.0) < 1e-9, "RouteMath Bezier t=1");
            Check(RouteMath.SegmentSampleCount(a, b) >= 32, "RouteMath SegmentSampleCount >= 32");
            Check(Math.Abs(RouteMath.InterpolateSurfaceZ(10, 20, 30, 40, 0.5, 0.0) - 15.0) < 1e-9, "RouteMath InterpolateSurfaceZ");

            uint packed = TilePaintMath.TileValue(0x0000007Au, 3, 12, 2, false);
            Check((packed & 0xFFu) == 0x7Au, "TilePaintMath preserves height byte");
            Check(((packed >> 8) & 0xFFu) == 3u, "TilePaintMath packs sheet");
            Check(((packed >> 16) & 0xFFu) == 12u, "TilePaintMath packs index");
            Check(((packed >> 24) & 0xFFu) == 6u, "TilePaintMath packs turn*3");
            Check(TilePaintMath.TileValue(packed, 3, 12, 2, true) == 0x7Au, "TilePaintMath erase keeps height");

            var grid = new uint[4 * 4];
            for (int i = 0; i < grid.Length; i++) grid[i] = 0x55u;
            var touched = new HashSet<int>();
            TilePaintMath.StampFootprint(grid, 4, 4, 0, 0, 3, 2, 5, 1, false, touched);
            Check(touched.Count == 4, "TilePaintMath StampFootprint clips to map edges");
        }

        private static void RunUndoManagerTests()
        {
            using (var box = new TextBox { Multiline = true, Text = "" })
            {
                var undo = new ScriptStudioDialog.TextUndoManager(box);
                Check(!undo.CanUndo && !undo.CanRedo, "TextUndoManager initial CanUndo/CanRedo false");

                // First burst (rapid typing < 500ms)
                box.Text = "a";
                box.Text = "ab";
                box.Text = "abc";
                Check(undo.CanUndo && !undo.CanRedo, "TextUndoManager CanUndo true after first burst");

                // Pause > 500ms, then second burst
                Thread.Sleep(550);
                box.Text = "abcd";

                // Undo should step back to "abc", NOT skip it
                undo.Undo();
                Check(box.Text == "abc", "TextUndoManager Undo preserves previous burst ('abc')");
                Check(undo.CanUndo && undo.CanRedo, "TextUndoManager CanUndo & CanRedo both true mid-stack");

                undo.Undo();
                Check(box.Text == "", "TextUndoManager second Undo restores initial empty text");
                Check(!undo.CanUndo && undo.CanRedo, "TextUndoManager at bottom of undo stack");

                undo.Redo();
                Check(box.Text == "abc", "TextUndoManager first Redo restores 'abc'");

                undo.Redo();
                Check(box.Text == "abcd", "TextUndoManager second Redo restores 'abcd'");
                Check(!undo.CanRedo, "TextUndoManager Redo stack empty after full redo");

                // Explicit PushSnapshot before bulk replace
                undo.PushSnapshot();
                box.Text = "REPLACED";
                undo.Undo();
                Check(box.Text == "abcd", "TextUndoManager Undo restores pre-replace snapshot");

                undo.ResetHistory();
                Check(!undo.CanUndo && !undo.CanRedo, "TextUndoManager ResetHistory clears stacks");
            }
        }

        private static void RunPickRayViewportTests()
        {
            var vp = GlPickRay.ComputeViewport(1920, 1080);
            Check(vp.Left == 0 && vp.Top == 0 && vp.Width == 1920 && vp.Height == 1080,
                "GlPickRay ComputeViewport uses full client rect");

            Check(Math.Abs(GlPickRay.ComputeAspect(1920, 1080) - (16.0 / 9.0)) < 1e-9,
                "GlPickRay ComputeAspect matches widescreen 16:9");
            Check(Math.Abs(GlPickRay.ComputeAspect(0, 0) - (4.0 / 3.0)) < 1e-9,
                "GlPickRay ComputeAspect falls back to 4:3 on zero size");

            // Target point at camera center should project to viewport center for both widescreen and portrait
            double cx = 10.0, cy = 20.0, heading = 45.0, pitch = 35.0, dist = 800.0;
            var target = new Point3D(cx * 40.0, cy * 40.0, 0.0);

            bool okWide = GlPickRay.TryProject(target, 1600, 900, cx, cy, heading, pitch, dist, out System.Drawing.PointF sWide);
            Check(okWide && Math.Abs(sWide.X - 800.0) < 0.5 && Math.Abs(sWide.Y - 450.0) < 0.5,
                "GlPickRay TryProject centers camera target on 1600x900");

            bool okTall = GlPickRay.TryProject(target, 600, 1000, cx, cy, heading, pitch, dist, out System.Drawing.PointF sTall);
            Check(okTall && Math.Abs(sTall.X - 300.0) < 0.5 && Math.Abs(sTall.Y - 500.0) < 0.5,
                "GlPickRay TryProject centers camera target on 600x1000");

            bool rayOk = GlPickRay.TryBuildRay(800, 450, 1600, 900, cx, cy, heading, pitch, dist, out Point3D origin, out Vector3D dir);
            double tToTarget = Vector3D.DotProduct(target - origin, dir) / dir.LengthSquared;
            var closestOnRay = origin + dir * tToTarget;
            Check(rayOk && (closestOnRay - target).Length < 1e-6,
                "GlPickRay TryBuildRay at screen center hits camera target");
        }

        private static void RunScrCompilerAndEdgeCaseTests()
        {
            const string minimalSrc =
                "slots 16;\r\n" +
                "entry main = r0;\r\n" +
                "routine r0 {\r\n" +
                "    return;\r\n" +
                "}\r\n";

            var compiled = ScrFile.CompileSource(minimalSrc);
            byte[] bin = compiled.Build();
            var reparsed = ScrFile.Parse(bin);
            byte[] reasm = ScrFile.Assemble(reparsed.Disassemble()).Build();
            Check(bin.SequenceEqual(reasm), "ScrFile minimal C-source compile -> parse -> disasm -> asm round-trip");

            bool parseThrew = false;
            try { ScrFile.Parse(new byte[] { 0x00, 0x01, 0x02, 0x03 }); }
            catch { parseThrew = true; }
            Check(parseThrew, "ScrFile.Parse rejects invalid/truncated header");

            bool compileThrew = false;
            try { ScrFile.CompileSource("routine r0 { invalid_syntax( }"); }
            catch { compileThrew = true; }
            Check(compileThrew, "ScrFile.CompileSource throws on syntax error");

            // Case-insensitive Replace All backslash + dollar escaping regression check
            string replaced = Regex.Replace("load \"FOO\" here", Regex.Escape("foo"), @"C:\dir\$1\bar".Replace("$", "$$"), RegexOptions.IgnoreCase);
            Check(replaced == @"load ""C:\dir\$1\bar"" here", "Case-insensitive Replace All preserves backslashes and dollar signs");
        }

        private static void RunWorkspacePreferencesTests()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "as3d_prefs_test_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                var p = new WorkspacePreferences
                {
                    Width = 1440,
                    Height = 900,
                    DarkMode = true,
                    TestMissionSlot = 3,
                    TestTeleportEnabled = true,
                    TestTeleportX = 18.5,
                    TestTeleportY = 142.0,
                    Recent = new List<string> { "tank_flame", "jeep1" },
                    RecentMaps = new List<string> { @"E:\AirStrike3D\data\maps\level1.hsc", @"E:\AirStrike3D\data\maps\level2.hsc" }
                };
                p.SetTestGameExe(@"C:\Games\AirStrike3D\data", @"C:\Games\AirStrike3D\as3d_game.exe");
                p.SetTestGameExe(@"C:\Games\GulfThunder\data", @"C:\Games\GulfThunder\as3d_game.exe");
                p.Write(tmp);

                var loaded = WorkspacePreferences.Read(tmp);
                Check(loaded.DarkMode, "WorkspacePreferences DarkMode round-trip");
                Check(loaded.TestMissionSlot == 3, "WorkspacePreferences TestMissionSlot round-trip");
                Check(loaded.GetTestGameExe(@"C:\Games\AirStrike3D\data") == @"C:\Games\AirStrike3D\as3d_game.exe",
                    "WorkspacePreferences per-folder TestGameExe AS3D round-trip");
                Check(loaded.GetTestGameExe(@"C:\Games\GulfThunder\data") == @"C:\Games\GulfThunder\as3d_game.exe",
                    "WorkspacePreferences per-folder TestGameExe Gulf Thunder isolated");
                Check(loaded.GetTestGameExe(@"C:\Games\OtherGame\data") == "",
                    "WorkspacePreferences unknown folder does not inherit another game's exe");
                Check(loaded.TestTeleportEnabled && Math.Abs(loaded.TestTeleportX - 18.5) < 0.01 && Math.Abs(loaded.TestTeleportY - 142.0) < 0.01,
                    "WorkspacePreferences TestTeleport round-trip");
                Check(loaded.Recent.SequenceEqual(new[] { "tank_flame", "jeep1" }), "WorkspacePreferences Recent objects round-trip");
                Check(loaded.RecentMaps.SequenceEqual(new[] { @"E:\AirStrike3D\data\maps\level1.hsc", @"E:\AirStrike3D\data\maps\level2.hsc" }),
                    "WorkspacePreferences RecentMaps round-trip");
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static void RunThemeAndMapWorldTests()
        {
            var f1 = EditorTheme.Font("Segoe UI", 9f);
            var f2 = EditorTheme.Font("segoe ui", 9.0f, System.Drawing.FontStyle.Regular);
            var fBold = EditorTheme.Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold);
            Check(ReferenceEquals(f1, f2), "EditorTheme.Font caches identical family/size/style");
            Check(!ReferenceEquals(f1, fBold), "EditorTheme.Font distinguishes bold vs regular");
            Check(ReferenceEquals(EditorTheme.UiRegular, f1), "EditorTheme.UiRegular uses shared cache");

            Check(Math.Abs(MapWorld.GridToWorld(16.0) - 640.0) < 1e-9, "MapWorld.GridToWorld(16) == 640");
            Check(Math.Abs(MapWorld.WorldToGrid(640.0) - 16.0) < 1e-9, "MapWorld.WorldToGrid(640) == 16");
            Check(Math.Abs(MapWorld.GridToWorldF(12f) - 480f) < 1e-5f, "MapWorld.GridToWorldF(12) == 480f");
            Check(MapWorld.SpawnGridX(MapWorld.SpawnX(14)) == 14, "MapWorld SpawnX/SpawnGridX round-trip");
            Check(MapWorld.SpawnGridY(MapWorld.SpawnY(95)) == 95, "MapWorld SpawnY/SpawnGridY round-trip");
            Check(MapWorld.RouteGridY(MapWorld.RouteY(95)) == 95, "MapWorld RouteY/RouteGridY round-trip");

            string tmpDir = Path.Combine(Path.GetTempPath(), "as3d_launch_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(tmpDir, "data"));
            string fakeOas = Path.Combine(tmpDir, "as3d_game.exe");
            string fakeLegacy = Path.Combine(tmpDir, "AirStrike3D.exe");
            File.WriteAllBytes(fakeOas, new byte[] { 0 });
            File.WriteAllBytes(fakeLegacy, new byte[] { 0 });
            try
            {
                var oasPsi = TestGameLauncher.StartInfo(Path.Combine(tmpDir, "data"), fakeOas, missionSlot: 2, godMode: true,
                    startGrid: new System.Drawing.PointF(16.5f, 120f), testMissionMode: true);
                Check(oasPsi.Arguments.Contains("--level 3")
                      && oasPsi.Arguments.Contains("--test-mission")
                      && oasPsi.Arguments.Contains("--god")
                      && oasPsi.Arguments.Contains("--start-grid 16.5,120"),
                    "TestGameLauncher.StartInfo builds OpenAirStrike CLI flags with teleport & test-mission");

                var legacyPsi = TestGameLauncher.StartInfo(Path.Combine(tmpDir, "data"), fakeLegacy, missionSlot: 2, godMode: true,
                    startGrid: new System.Drawing.PointF(16.5f, 120f), testMissionMode: true);
                Check(string.IsNullOrEmpty(legacyPsi.Arguments),
                    "TestGameLauncher.StartInfo passes no OpenAirStrike CLI flags to legacy AirStrike3D.exe");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void RunTerrainHeightGridAndChecksTests()
        {
            var grid = new TerrainHeightGrid();
            Check(!grid.TryGet(0, 0, out _), "TerrainHeightGrid empty returns false");

            var data = new double[4 * 3];
            for (int i = 0; i < data.Length; i++) data[i] = double.NaN;
            data[0 * 4 + 0] = 12.5;
            data[2 * 4 + 3] = -45.25;
            grid.Set(data, originX: -2, originY: 10, gridWidth: 4, gridHeight: 3);

            Check(grid.TryGet(-2, 10, out double z0) && Math.Abs(z0 - 12.5) < 1e-9,
                "TerrainHeightGrid returns exact value at negative origin");
            Check(grid.TryGet(1, 12, out double z1) && Math.Abs(z1 + 45.25) < 1e-9,
                "TerrainHeightGrid returns exact value at far corner");
            Check(!grid.TryGet(-1, 10, out _), "TerrainHeightGrid treats NaN cell as missing");
            Check(!grid.TryGet(-3, 10, out _), "TerrainHeightGrid rejects x < minX");
            Check(!grid.TryGet(2, 10, out _), "TerrainHeightGrid rejects x >= minX + width");
            Check(!grid.TryGet(-2, 9, out _), "TerrainHeightGrid rejects y < minY");
            Check(!grid.TryGet(-2, 13, out _), "TerrainHeightGrid rejects y >= minY + height");

            // Structured decompiler -> compiler round-trip with control flow + compound ops
            const string richSrc =
                "slots 20;\r\n" +
                "entry main = r0;\r\n" +
                "var float v16 = 0;\r\n" +
                "routine r0 {\r\n" +
                "    v16 = 1;\r\n" +
                "    while (v16 < 5) {\r\n" +
                "        if (v16 == 3) {\r\n" +
                "            v16 += 2;\r\n" +
                "        } else {\r\n" +
                "            v16 += 1;\r\n" +
                "        }\r\n" +
                "    }\r\n" +
                "    return;\r\n" +
                "}\r\n";

            var compiled = ScrFile.CompileSource(richSrc);
            string decompiled = compiled.DecompileToSource();
            var recompiled = ScrFile.CompileSource(decompiled);
            Check(compiled.Build().SequenceEqual(recompiled.Build()),
                "ScrFile DecompileToSource -> CompileSource byte-exact round-trip with if/else/while");

            // MapChecks.Run null-map guard
            var nullIssues = MapChecks.Run(null, "", "", null);
            Check(nullIssues.Count == 1 && nullIssues[0].Severity == "Error",
                "MapChecks.Run reports Error when map is null");

            // ScriptEditorHints: C-Source & ASM routine/label parsing
            const string cSample =
                "slots 16;\r\n" +
                "routine r0 /* init */ {\r\n" +
                "    return;\r\n" +
                "}\r\n" +
                "routine helper_patrol {\r\n" +
                "    return;\r\n" +
                "}\r\n";
            var cRoutines = ScriptEditorHints.ParseRoutines(cSample, isAsm: false);
            Check(cRoutines.Count == 2
                  && cRoutines[0].Item1.Contains("r0 [init]") && cRoutines[0].Item2 == 2
                  && cRoutines[1].Item1.Contains("helper_patrol") && cRoutines[1].Item2 == 5,
                "ScriptEditorHints.ParseRoutines parses C-Source routines and role comments");

            const string asmSample =
                ".entry E0 L0 ; init\r\n" +
                ".entry E1 L4 ; main\r\n" +
                ".code\r\n" +
                "L0:\r\n" +
                "    RETURN 0, 0, 0\r\n" +
                "L4:\r\n" +
                "    END 0, 0, 0\r\n";
            var asmLabels = ScriptEditorHints.ParseRoutines(asmSample, isAsm: true);
            Check(asmLabels.Count == 2
                  && asmLabels[0].Item1.Contains("L0 [init]") && asmLabels[0].Item2 == 4
                  && asmLabels[1].Item1.Contains("L4 [main]") && asmLabels[1].Item2 == 6,
                "ScriptEditorHints.ParseRoutines parses ASM labels and annotates .entry roles");

            // ScriptEditorHints: enclosing call detection + active param index + nested parens + quoted comma
            string callLine = "    Shoot(\"p_wpn,1\", \"tag_gun\", vec_add(v1, v2, v3))";
            int posArg0 = callLine.IndexOf("\"p_wpn", StringComparison.Ordinal) + 2;
            int posArg1 = callLine.IndexOf("\"tag_gun", StringComparison.Ordinal) + 2;
            int posArg2 = callLine.IndexOf("vec_add", StringComparison.Ordinal) + 2;
            int posInnerArg1 = callLine.IndexOf("v2", StringComparison.Ordinal);

            Check(ScriptEditorHints.TryFindCallOrSymbol(callLine, posArg0, out string fn0, out int p0) && fn0 == "Shoot" && p0 == 0,
                "ScriptEditorHints detects arg 0 inside Shoot(...) with comma in quotes");
            Check(ScriptEditorHints.TryFindCallOrSymbol(callLine, posArg1, out string fn1, out int p1) && fn1 == "Shoot" && p1 == 1,
                "ScriptEditorHints detects arg 1 inside Shoot(...)");
            Check(ScriptEditorHints.TryFindCallOrSymbol(callLine, posArg2, out string fn2, out int p2) && fn2 == "Shoot" && p2 == 2,
                "ScriptEditorHints detects arg 2 inside Shoot(...)");
            Check(ScriptEditorHints.TryFindCallOrSymbol(callLine, posInnerArg1, out string fnIn, out int pIn) && fnIn == "vec_add" && pIn == 1,
                "ScriptEditorHints detects inner nested call vec_add arg 1");

            var shootBuiltin = EngineBuiltinCatalog.Find("Shoot");
            string tip = ScriptEditorHints.FormatCallTip(shootBuiltin, 1);
            Check(tip.Contains("»tagName«") && tip.Contains("[AS3D]"),
                "ScriptEditorHints.FormatCallTip highlights active parameter");

            // PlacedObjectSearch (Ctrl+F Quick Find) tests
            var searchMap = new Map
            {
                Width = 32,
                Height = 128,
            };
            searchMap.Types.AddRange(new[] { "tank_small_green", "helic3_big_black", "turret_laser" });
            searchMap.Drops.Add("item_health");
            searchMap.Objects.Add(new Placement { Type = 0, X = 10, Y = 20, Setting6 = 2, Setting7 = 1, Script = "" });
            var routed = new Placement { Type = 1, X = 15, Y = 50, Script = "scripts\\custom_boss.scr" };
            routed.Route.Add(new Waypoint { X = 15, Y = 40 });
            searchMap.Objects.Add(routed);
            searchMap.Objects.Add(new Placement { Type = 2, X = 40, Y = 10, Script = "" }); // out of bounds (X >= 32)

            Check(PlacedObjectSearch.Filter(searchMap, "", PlacedObjectFilterMode.All).Count == 3,
                "PlacedObjectSearch returns all 3 objects on empty query");
            Check(PlacedObjectSearch.Filter(searchMap, "custom_boss", PlacedObjectFilterMode.All).Select(m => m.Index).SequenceEqual(new[] { 1 }),
                "PlacedObjectSearch matches script override substring");
            Check(PlacedObjectSearch.Filter(searchMap, "item_health", PlacedObjectFilterMode.All).Select(m => m.Index).SequenceEqual(new[] { 0 }),
                "PlacedObjectSearch matches drop item name");
            Check(PlacedObjectSearch.Filter(searchMap, "#2", PlacedObjectFilterMode.All).Select(m => m.Index).SequenceEqual(new[] { 2 }),
                "PlacedObjectSearch matches #index");
            Check(PlacedObjectSearch.Filter(searchMap, "", PlacedObjectFilterMode.WithRoute).Select(m => m.Index).SequenceEqual(new[] { 1 }),
                "PlacedObjectSearch filters WithRoute");
            Check(PlacedObjectSearch.Filter(searchMap, "", PlacedObjectFilterMode.WithScriptOverride).Select(m => m.Index).SequenceEqual(new[] { 1 }),
                "PlacedObjectSearch filters WithScriptOverride");
            Check(PlacedObjectSearch.Filter(searchMap, "", PlacedObjectFilterMode.WithDropItem).Select(m => m.Index).SequenceEqual(new[] { 0 }),
                "PlacedObjectSearch filters WithDropItem");
            Check(PlacedObjectSearch.Filter(searchMap, "", PlacedObjectFilterMode.OutOfBounds).Select(m => m.Index).SequenceEqual(new[] { 2 }),
                "PlacedObjectSearch filters OutOfBounds");
        }

        private static void RunViewFrustumTests()
        {
            // 1. Default/invalid frustum conservatively accepts all geometry
            ViewFrustum invalid = default;
            Check(!invalid.IsValid, "Default ViewFrustum has IsValid == false");
            Check(invalid.IntersectsAabb(-1000, -1000, -1000, 1000, 1000, 1000),
                "Invalid ViewFrustum conservatively passes AABB test");

            // 2. Standard OpenGL perspective glFrustum(-1, 1, -1, 1, near=1, far=100), identity modelview (looking down -Z)
            double near = 1.0, far = 100.0;
            double[] proj = new double[16];
            proj[0] = 1.0;                                 // 2*near / (right - left) = 2/2
            proj[5] = 1.0;                                 // 2*near / (top - bottom) = 2/2
            proj[10] = -(far + near) / (far - near);
            proj[11] = -1.0;
            proj[14] = -(2.0 * far * near) / (far - near);

            double[] identity = new double[16];
            identity[0] = 1; identity[5] = 1; identity[10] = 1; identity[15] = 1;

            var frustum = ViewFrustum.FromMatrices(proj, identity);
            Check(frustum.IsValid, "ViewFrustum.FromMatrices produces valid frustum");
            Check(frustum.ContainsPoint(0, 0, -10), "Point directly ahead at z=-10 is inside frustum");
            Check(!frustum.ContainsPoint(0, 0, 5), "Point behind camera at z=+5 is outside frustum");
            Check(!frustum.ContainsPoint(0, 0, -150), "Point beyond far plane at z=-150 is outside frustum");

            Check(frustum.IntersectsAabb(-2, -2, -12, 2, 2, -8),
                "AABB centered ahead at z=-10 intersects frustum");
            Check(!frustum.IntersectsAabb(-2, -2, 5, 2, 2, 10),
                "AABB completely behind camera is culled");
            Check(!frustum.IntersectsAabb(-2, -2, -200, 2, 2, -150),
                "AABB completely beyond far plane is culled");
            Check(!frustum.IntersectsAabb(30, -2, -12, 40, 2, -8),
                "AABB far to the right of FOV is culled");
            Check(frustum.IntersectsAabb(-15, -1, -12, -5, 1, -8),
                "AABB straddling left frustum plane is kept");

            Check(frustum.IntersectsSphere(0, 0, -10, 2),
                "Sphere ahead of camera intersects frustum");
            Check(!frustum.IntersectsSphere(25, 0, -10, 2),
                "Sphere outside right plane is culled");
            Check(frustum.IntersectsSphere(0, 0, 0, 2),
                "Sphere straddling near plane is kept");

            // 3. Translated modelview (camera at (500, 1000, 0) looking down -Z -> translate(-500, -1000, 0))
            double[] mv = (double[])identity.Clone();
            mv[12] = -500.0;
            mv[13] = -1000.0;
            var moved = ViewFrustum.FromMatrices(proj, mv);
            Check(moved.IntersectsAabb(495, 995, -25, 505, 1005, -15),
                "Translated camera sees AABB directly in front of it");
            Check(!moved.IntersectsAabb(-5, -5, -25, 5, 5, -15),
                "Translated camera culls AABB left behind at world origin");
        }

        private static void RunMirrorAndPrefabTests()
        {
            // MirrorFacing tests (12 steps = 30 deg CCW each)
            Check(GlTerrainControl.MirrorFacing(0, horizontal: true) == 6, "MirrorFacing H: 0 -> 6");
            Check(GlTerrainControl.MirrorFacing(3, horizontal: true) == 3, "MirrorFacing H: 3 (North) stays 3");
            Check(GlTerrainControl.MirrorFacing(9, horizontal: true) == 9, "MirrorFacing H: 9 (South) stays 9");
            Check(GlTerrainControl.MirrorFacing(2, horizontal: true) == 4, "MirrorFacing H: 2 -> 4");
            Check(GlTerrainControl.MirrorFacing(0, horizontal: false) == 0, "MirrorFacing V: 0 (East) stays 0");
            Check(GlTerrainControl.MirrorFacing(3, horizontal: false) == 9, "MirrorFacing V: 3 (North) -> 9 (South)");
            Check(GlTerrainControl.MirrorFacing(2, horizontal: false) == 10, "MirrorFacing V: 2 -> 10");

            // PrefabStamp Capture -> Serialize -> Parse -> cross-map StampInto
            var srcMap = new Map { Width = 32, Height = 128 };
            srcMap.Types.AddRange(new[] { "tank_small_green", "helic3_big_black" });
            srcMap.Drops.Add("item_weapon_up");

            var objA = new Placement { Type = 0, X = 10, Y = 20, Setting6 = 2, Setting7 = 1, Link = -1, Script = "scripts\\custom\\escort.scr" };
            objA.Route.Add(new Waypoint { X = 12, Y = 16, Mode = 1, AX = 11.5f, AY = 17.5f, BX = 12.5f, BY = 15.5f, Value = 1.5f });
            var objB = new Placement { Type = 1, X = 14, Y = 24, Setting6 = 8, Setting7 = 0, Link = -1, Script = "" };
            srcMap.Objects.Add(objA);
            srcMap.Objects.Add(objB);

            var captured = PrefabStamp.Capture(srcMap, new[] { 0, 1 }, "Escort Pair");
            Check(captured.Name == "Escort Pair" && captured.Entries.Count == 2, "PrefabStamp.Capture captures both objects");
            Check(captured.Entries[0].Dx == -2 && captured.Entries[0].Dy == -2, "PrefabStamp.Capture computes relative offset from centroid");
            Check(captured.Entries[0].DropName == "item_weapon_up", "PrefabStamp.Capture resolves drop item name");

            string serialized = captured.Serialize();
            var parsed = PrefabStamp.Parse(serialized);
            Check(parsed.Name == "Escort Pair" && parsed.Entries.Count == 2, "PrefabStamp.Parse round-trips name and entry count");
            Check(parsed.Entries[0].Script == "scripts\\custom\\escort.scr", "PrefabStamp.Parse unescapes script path backslashes");
            Check(parsed.Entries[0].Route.Count == 1 && parsed.Entries[0].Route[0].X == 0 && parsed.Entries[0].Route[0].Y == -6,
                "PrefabStamp.Parse preserves relative waypoint coordinates");

            var dstMap = new Map { Width = 32, Height = 128 };
            dstMap.Types.Add("building_bunker"); // different type indices than srcMap!
            int[] stamped = parsed.StampInto(dstMap, 20, 60);
            Check(stamped.Length == 2 && dstMap.Objects.Count == 2, "PrefabStamp.StampInto appends both objects");
            Check(dstMap.Types[dstMap.Objects[0].Type] == "tank_small_green", "StampInto resolves type name on target map");
            Check(dstMap.Types[dstMap.Objects[1].Type] == "helic3_big_black", "StampInto resolves second type name on target map");
            Check(dstMap.Objects[0].X == 18 && dstMap.Objects[0].Y == 58, "StampInto places first object at target + delta");
            Check(dstMap.Objects[1].X == 22 && dstMap.Objects[1].Y == 62, "StampInto places second object at target + delta");
            Check(dstMap.Objects[0].Setting7 == 1 && dstMap.Drops[0] == "item_weapon_up", "StampInto registers drop item on target map");
            Check(dstMap.Objects[0].Route.Count == 1 && dstMap.Objects[0].Route[0].X == 20 && dstMap.Objects[0].Route[0].Y == 54,
                "StampInto shifts Bézier waypoint coordinates to target origin");
        }

        private static void RunEncounterStatsAndTerrainRegionTests()
        {
            // EncounterStatsAnalyzer
            var m = new Map { Width = 32, Height = 160 };
            m.Types.AddRange(new[] { "helic3_big_black", "tank_small_green", "ship_cruiser", "boss1_main", "item_star", "tree_pine" });
            m.Drops.Add("item_health");
            m.Objects.Add(new Placement { Type = 0, X = 10, Y = 10, Setting7 = 1 });
            var routedTank = new Placement { Type = 1, X = 12, Y = 15, Script = "scripts\\custom.scr" };
            routedTank.Route.Add(new Waypoint { X = 12, Y = 25 });
            m.Objects.Add(routedTank);
            m.Objects.Add(new Placement { Type = 2, X = 14, Y = 80 });
            m.Objects.Add(new Placement { Type = 3, X = 16, Y = 150 });
            m.Objects.Add(new Placement { Type = 4, X = 15, Y = 40 });
            m.Objects.Add(new Placement { Type = 5, X = 50, Y = 10 }); // out of bounds scenery

            var report = EncounterStatsAnalyzer.Analyze(m, null, sliceCount: 8);
            Check(report.TotalObjects == 6, "EncounterStats counts all 6 objects");
            Check(report.AirCount == 1 && report.GroundCount == 1 && report.NavalCount == 1 && report.BossCount == 1,
                "EncounterStats classifies air, ground, naval, and boss units");
            Check(report.CombatTotal == 4 && report.PickupCount == 1 && report.SceneryCount == 1,
                "EncounterStats totals combat, pickups, and scenery");
            Check(report.RoutedCount == 1 && report.ScriptOverrideCount == 1 && report.DropCarrierCount == 1 && report.OutOfBoundsCount == 1,
                "EncounterStats tracks routed, script overrides, drop carriers, and OOB");
            Check(report.Slices.Count == 8 && report.PeakCombatSliceCount == 2 && report.EmptyCombatSlices == 5,
                "EncounterStats builds Y-corridor slices and detects peak/quiet bands");

            // TerrainRegionStamp
            var tmap = new Map { Width = 16, Height = 16, Cells = new uint[16 * 16] };
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                    tmap.Cells[y * 16 + x] = (uint)(((y * 16 + x) << 8) | 10u);

            // Paint a distinct 2x2 patch at (2..3, 2..3)
            tmap.Cells[2 * 16 + 2] = (0x1234u << 8) | 99u;
            tmap.Cells[2 * 16 + 3] = (0x1235u << 8) | 88u;
            tmap.Cells[3 * 16 + 2] = (0x1236u << 8) | 77u;
            tmap.Cells[3 * 16 + 3] = (0x1237u << 8) | 66u;

            var stamp = TerrainRegionStamp.CaptureCentered(tmap, 3, 3, 2, 2);
            Check(stamp.Width == 2 && stamp.Height == 2 && stamp.Cells[0] == ((0x1234u << 8) | 99u),
                "TerrainRegionStamp.CaptureCentered captures exact 2x2 cell words");

            // Paste heights + tiles at (10, 10) -> writes (9..10, 9..10)
            var dstCells = (uint[])tmap.Cells.Clone();
            int changedBoth = stamp.PasteInto(dstCells, 16, 16, 10, 10, copyHeights: true, copyTiles: true);
            Check(changedBoth == 4 && dstCells[9 * 16 + 9] == ((0x1234u << 8) | 99u),
                "TerrainRegionStamp.PasteInto copies both heights and tiles");

            // Paste heights only at (12, 12) -> preserves existing tiles, copies height byte
            uint origTile = tmap.Cells[11 * 16 + 11] & TerrainRegionStamp.TileMask;
            int changedH = stamp.PasteInto(dstCells, 16, 16, 12, 12, copyHeights: true, copyTiles: false);
            Check(changedH == 4 && (dstCells[11 * 16 + 11] & TerrainRegionStamp.HeightMask) == 99u
                  && (dstCells[11 * 16 + 11] & TerrainRegionStamp.TileMask) == origTile,
                "TerrainRegionStamp.PasteInto heights-only preserves target tile bits");

            // Paste tiles only at (14, 14) -> preserves existing height byte, copies tile bits
            uint origH = tmap.Cells[13 * 16 + 13] & TerrainRegionStamp.HeightMask;
            int changedT = stamp.PasteInto(dstCells, 16, 16, 14, 14, copyHeights: false, copyTiles: true);
            Check(changedT == 4 && (dstCells[13 * 16 + 13] & TerrainRegionStamp.TileMask) == (0x1234u << 8)
                  && (dstCells[13 * 16 + 13] & TerrainRegionStamp.HeightMask) == origH,
                "TerrainRegionStamp.PasteInto tiles-only preserves target height bits");
        }

        private static void RunAutoUpdaterTests()
        {
            Check(AppUpdater.ParseVersion("v1.4.0") == new Version(1, 4, 0, 0), "AppUpdater.ParseVersion strips leading v");
            Check(AppUpdater.ParseVersion("2.1.3-beta.1") == new Version(2, 1, 3, 0), "AppUpdater.ParseVersion strips prerelease suffix");
            Check(AppUpdater.ParseVersion("not-a-version") == null, "AppUpdater.ParseVersion rejects invalid tag");

            Check(AppUpdater.IsNewerVersion(new Version(1, 4, 0, 0), new Version(1, 4, 1, 0)), "AppUpdater.IsNewerVersion detects patch bump");
            Check(AppUpdater.IsNewerVersion(new Version(1, 4, 0, 0), new Version(1, 5, 0, 0)), "AppUpdater.IsNewerVersion detects minor bump");
            Check(!AppUpdater.IsNewerVersion(new Version(1, 4, 0, 0), new Version(1, 4, 0, 0)), "AppUpdater.IsNewerVersion false on equal");
            Check(!AppUpdater.IsNewerVersion(new Version(1, 4, 0, 0), new Version(1, 3, 9, 0)), "AppUpdater.IsNewerVersion false on older");

            Check(AppUpdater.IsTrustedGitHubUrl("https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/app.zip"),
                "AppUpdater.IsTrustedGitHubUrl accepts github.com HTTPS");
            Check(AppUpdater.IsTrustedGitHubUrl("https://objects.githubusercontent.com/some/asset.zip"),
                "AppUpdater.IsTrustedGitHubUrl accepts *.githubusercontent.com HTTPS");
            Check(!AppUpdater.IsTrustedGitHubUrl("http://github.com/alfypeol/app.zip"),
                "AppUpdater.IsTrustedGitHubUrl rejects plain HTTP");
            Check(!AppUpdater.IsTrustedGitHubUrl("https://evil.example.com/app.zip"),
                "AppUpdater.IsTrustedGitHubUrl rejects non-GitHub host");

            string digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            Check(AppUpdater.ExtractSha256FromText("SHA256: " + digest.ToUpperInvariant()) == digest,
                "AppUpdater.ExtractSha256FromText parses labeled SHA256");
            Check(AppUpdater.ExtractSha256FromText(digest + "  AirStrikeMapStudio_v1.5.0_x86.zip") == digest,
                "AppUpdater.ExtractSha256FromText parses bare sha256sum line");

            string sampleJson = @"{
                ""tag_name"": ""v1.5.0"",
                ""name"": ""AirStrike Map Studio v1.5.0"",
                ""body"": ""- Auto updater\n- Faster viewport\nSHA256: " + digest + @""",
                ""html_url"": ""https://github.com/alfypeol/AirStrikeStudio/releases/tag/v1.5.0"",
                ""assets"": [
                    { ""name"": ""notes.txt"", ""size"": 123, ""browser_download_url"": ""https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/notes.txt"" },
                    { ""name"": ""AirStrikeMapStudio_v1.5.0_x86.zip"", ""size"": 16500000, ""browser_download_url"": ""https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/AirStrikeMapStudio_v1.5.0_x86.zip"" },
                    { ""name"": ""AirStrikeMapStudio_v1.5.0_x86.zip.sha256"", ""size"": 96, ""browser_download_url"": ""https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/AirStrikeMapStudio_v1.5.0_x86.zip.sha256"" },
                    { ""name"": ""untrusted_x86.zip"", ""size"": 100, ""browser_download_url"": ""https://evil.example.com/untrusted_x86.zip"" }
                ]
            }";
            var rel = AppUpdater.ParseReleaseJson(sampleJson);
            Check(rel != null && rel.TagName == "v1.5.0" && rel.Version == new Version(1, 5, 0, 0),
                "AppUpdater.ParseReleaseJson parses tag and version");
            Check(rel != null && rel.AssetName == "AirStrikeMapStudio_v1.5.0_x86.zip"
                  && rel.DownloadUrl == "https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/AirStrikeMapStudio_v1.5.0_x86.zip"
                  && rel.ChecksumUrl == "https://github.com/alfypeol/AirStrikeStudio/releases/download/v1.5.0/AirStrikeMapStudio_v1.5.0_x86.zip.sha256"
                  && rel.ExpectedSha256 == digest
                  && rel.AssetSizeBytes == 16500000,
                "AppUpdater.ParseReleaseJson selects trusted x86 zip and SHA-256 metadata");

            string bat = AppUpdater.BuildUpdaterBatchScript(12345, @"C:\Temp\stage\extracted", @"C:\Apps\AS3D", @"C:\Temp\stage");
            Check(bat.Contains("chcp 65001") && bat.Contains("set \"PID=12345\"") && bat.Contains("xcopy") && bat.Contains("if errorlevel 1")
                  && bat.Contains(".prev") && bat.Contains("last_update_error.log") && bat.Contains("rmdir /S /Q"),
                "AppUpdater.BuildUpdaterBatchScript includes UTF-8 chcp, logging, backup, exit-code check, and rollback");
        }

        private static void RunCampaignAndAtmosphereTests()
        {
            string b1 = MissionDocument.CreateDefaultBlock("Mission 1: Alpha", "m1", @"maps\level1.hsc");
            string b2 = MissionDocument.CreateDefaultBlock("Mission 2: Beta", "m2", @"maps\level2.hsc");
            string built = MissionDocument.BuildCampaignText("// Header comment\r\n" + b1, new[] { b2, b1 });
            var parsed = MissionDocument.Parse(built);
            Check(built.StartsWith("// Header comment"), "MissionDocument.BuildCampaignText preserves header comments");
            Check(parsed.Count == 2 && MissionPreset.Quoted(parsed[0].Block, "id") == "m2" && MissionPreset.Quoted(parsed[1].Block, "id") == "m1",
                "MissionDocument.BuildCampaignText reorders mission blocks cleanly");

            string dupB = MissionDocument.CreateDefaultBlock("Mission 3: Dup", "m1", @"maps\missing.hsc");
            var issues = CampaignManagerDialog.AuditCampaignBlocks("", new[] { b1, dupB });
            Check(issues.Any(s => s.Contains("duplicate mission id 'm1'")),
                "CampaignManagerDialog.AuditCampaignBlocks detects duplicate mission IDs");

            var atm = new GlTerrainControl.AtmosphereState { FogEnabled = true, FogR = 0.5f, FogStart = 400, FogEnd = 800, Night = true };
            var clone = atm.Clone();
            clone.FogStart = 500;
            Check(atm.FogStart == 400 && clone.FogStart == 500 && clone.Night,
                "AtmosphereState.Clone creates independent snapshot");
        }

        private static void RunScriptStudioV16Tests()
        {
            string advancedSrc = @"
slots 24;
entry init = r0;
entry main = r1;
globals self;
functions sleep, Shoot;

const PHASE_A = 1;
const PHASE_B = 2;
const LIMIT = 5;

var float v16 = PHASE_A;
var float v17 = 0;

routine r0 {
    v16 = PHASE_A;
    v17 = 0;
    return;
}

routine r1 {
    for (v17 = 0; v17 < LIMIT; v17++) {
        if (v17 == 2) { continue; }
        Shoot(self, 0, 1);
    }
    v17--;
    v16 = v16 | PHASE_B;
    switch (v16) {
        case PHASE_A:
        case PHASE_B:
            Shoot(self, 0, 1);
            break;
        default:
            pushf(0.5);
            latent sleep();
            break;
    }
    return;
}";
            var compiled = ScrFile.CompileSource(advancedSrc);
            byte[] raw = compiled.Build();
            var reparsed = ScrFile.Parse(raw);
            Check(raw.Length > 56 && reparsed.Code.Count > 10,
                "ScrCompiler v1.6 compiles const, ++/--, for/continue, |, and switch/case to valid RCSL");
            Check(reparsed.Code.Any(ins => (ins.Item1 & 0xFF) == 0x06),
                "ScrCompiler emits OP_BOR (0x06) for bitwise OR matching OpenAirStrike VM");

            foreach (var tmpl in ScriptStudioTools.Templates)
            {
                var tc = ScrFile.CompileSource(tmpl.SourceCode);
                byte[] tb = tc.Build();
                var tp = ScrFile.Parse(tb);
                Check(tb.Length > 56 && tp.Code.Count > 0,
                    "ScriptStudioTools template compiles cleanly: " + tmpl.Title);
            }

            var errDiags = ScriptStudioTools.AnalyzeSource("slots 16;\nroutine r0 {\n  bad_token ???\n}\n", false);
            Check(errDiags.Any(d => d.Severity == "Error" && d.Line == 3),
                "ScriptStudioTools.AnalyzeSource reports exact syntax error line");

            var seqDiags = ScriptStudioTools.AnalyzeSource("slots 16;\nfunctions TerraMorph;\nroutine r0 {\n  TerraMorph(0, 0);\n  return;\n}\n", strictAs3d: true);
            Check(seqDiags.Any(d => d.Severity == "Warning" && d.Line == 4 && d.Message.Contains("TerraMorph")),
                "ScriptStudioTools.AnalyzeSource flags Sequel-only builtin in strict AS3D mode");

            var arityDiags = ScriptStudioTools.AnalyzeSource("slots 16;\nglobals self;\nfunctions Shoot;\nroutine r0 {\n  Shoot(self, 0);\n  return;\n}\n", strictAs3d: false);
            Check(arityDiags.Any(d => d.Severity == "Warning" && d.Line == 5 && d.Message.Contains("expects 3 arg(s)")),
                "ScriptStudioTools.AnalyzeSource catches OpenAirStrike builtin arity mismatch");

            Check(ScriptStudioTools.LookupEntityFieldHint("self.f34").Contains("health"),
                "ScriptStudioTools.LookupEntityFieldHint resolves self.f34 to health");
            Check(ScriptStudioTools.ParseSignatureArity("Shoot(weaponName, tagName, dirVec)") == 3
                  && ScriptStudioTools.ParseSignatureArity("sleep()") == 0,
                "ScriptStudioTools.ParseSignatureArity parses 0-arg and multi-arg signatures");

            string messy = "routine r0 {\nif (v16 == 1) {\nswitch (v17) {\ncase 0:\nShoot(self, 0, 1);\nbreak;\ndefault:\nbreak;\n}\n}\n}";
            string formatted = ScriptStudioTools.FormatScriptSource(messy);
            Check(formatted.Contains("    if (v16 == 1) {\r\n        switch (v17) {\r\n        case 0:\r\n            Shoot(self, 0, 1);"),
                "ScriptStudioTools.FormatScriptSource indents nested blocks and switch/case labels cleanly");

            // Bytecode behavior tests for v1.6 switch bug fixes:
            // 1. switch(random()) must call random() exactly ONCE across multiple cases.
            string singleEvalSrc = @"
slots 20;
entry main = r0;
functions random, debug;
routine r0 {
    switch (random()) {
        case 0:
            debug();
            break;
        case 1:
            debug();
            break;
        case 2:
        default:
            debug();
            break;
    }
    return;
}";
            var singleEval = ScrFile.CompileSource(singleEvalSrc);
            int randomFuncIdx = singleEval.Funcs.IndexOf("random");
            int randomCalls = singleEval.Code.Count(ins => (ins.Item1 & 0xFF) == 0x1C && ins.Item2 == -(randomFuncIdx + 1));
            Check(randomCalls == 1, "switch(random()) evaluates target expression exactly once (not once per case)");

            // 2. case X: default: grouping must preserve the default/rage body (not drop it).
            int debugFuncIdx = singleEval.Funcs.IndexOf("debug");
            int debugCalls = singleEval.Code.Count(ins => (ins.Item1 & 0xFF) == 0x1C && ins.Item2 == -(debugFuncIdx + 1));
            Check(debugCalls == 3, "switch case X: default: preserves the grouped body (all 3 debug calls emitted)");

            // 3. Nested break inside if inside switch inside while(1) must jump to switch exit (NOT exit while loop).
            string nestedBreakSrc = @"
slots 20;
entry main = r0;
functions debug;
var float v16 = 0;
var float v17 = 0;
routine r0 {
    while (1) {
        switch (v16) {
            case 0:
                if (v17 == 1) {
                    break;
                }
                debug();
                break;
        }
        v17++;
    }
    return;
}";
            var nestedBreak = ScrFile.CompileSource(nestedBreakSrc);
            // Find the JMP emitted by the nested 'break' (first OP_JMP=0x1B before the debug() call)
            int debugCallPos = nestedBreak.Code.FindIndex(ins => (ins.Item1 & 0xFF) == 0x1C);
            int nestedBreakPos = nestedBreak.Code.FindIndex(0, debugCallPos, ins => (ins.Item1 & 0xFF) == 0x1B);
            int whileBackJmpPos = nestedBreak.Code.FindLastIndex(ins => (ins.Item1 & 0xFF) == 0x1B);
            int breakTarget = nestedBreakPos >= 0 ? nestedBreakPos + nestedBreak.Code[nestedBreakPos].Item2 : -1;
            Check(nestedBreakPos >= 0 && breakTarget > debugCallPos && breakTarget < whileBackJmpPos,
                "nested break inside switch jumps to switch exit (before enclosing while back-edge)");

            // v1.7 Command Palette filter tests
            var cmds = new List<EditorCommandItem>
            {
                new EditorCommandItem("Atmosphere", "Live Lighting, Fog & Water Tuner", "", "Tune fog and water", null),
                new EditorCommandItem("Test", "Test Mission From Camera Here", "Shift+F6", "Launch at camera", null),
                new EditorCommandItem("Edit", "Mirror Selection Horizontally", "Ctrl+Alt+H", "Flip objects", null),
            };
            var fogMatches = CommandPaletteDialog.FilterCommands(cmds, "fog water");
            Check(fogMatches.Count == 1 && fogMatches[0].Title.Contains("Lighting"),
                "CommandPaletteDialog.FilterCommands matches multi-token queries");
            var testMatches = CommandPaletteDialog.FilterCommands(cmds, "Shift+F6");
            Check(testMatches.Count == 1 && testMatches[0].Title.Contains("Camera"),
                "CommandPaletteDialog.FilterCommands matches shortcut strings");
        }

        [STAThread]
        private static int Main(string[] args)
        {
            RunSelectionTests();
            RunSculptMathTests();
            RunRouteAndTileMathTests();
            RunSpatialIndexTests();
            RunUndoManagerTests();
            RunPickRayViewportTests();
            RunScrCompilerAndEdgeCaseTests();
            RunWorkspacePreferencesTests();
            RunThemeAndMapWorldTests();
            RunTerrainHeightGridAndChecksTests();
            RunViewFrustumTests();
            RunMirrorAndPrefabTests();
            RunEncounterStatsAndTerrainRegionTests();
            RunAutoUpdaterTests();
            RunCampaignAndAtmosphereTests();
            RunScriptStudioV16Tests();
            RunMapRoundTripTests();
            RunScriptRoundTripTests();

            Console.WriteLine($"AirstrikeMapStudio.Tests: {passed} passed, {failed} failed.");
            return failed == 0 ? 0 : 1;
        }
    }
}
