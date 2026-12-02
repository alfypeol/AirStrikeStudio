using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media.Media3D;

namespace AirstrikeStudio
{
    public sealed partial class GlTerrainControl
    {
        public Size NavigationMapSize => new Size(map.Width, map.Height);

        /// <summary>
        /// Centers the view on grid position (<paramref name="x"/>, <paramref name="y"/>).
        /// No-op while a drag or stroke is in progress.
        /// </summary>
        public void NavigateTo(double x, double y)
        {
            if (objectDrag || routeDrag || sculptCells != null || tileDraft != null || boxDragging)
                return;
            CenterX = Math.Max(0, Math.Min(map.Width  - 1, x));
            CenterY = Math.Max(0, Math.Min(map.Height - 1, y));
            Changed();
        }

        /// <summary>
        /// Applies one of AirStrike 3D's 4 real in-game camera presets (modes 0..3
        /// from OpenAirStrike's <c>kGameCameraPresets</c>).
        /// </summary>
        public string ApplyGameCameraPreset(int mode)
        {
            double pitchFromHorizon;
            double height;
            string label;
            switch (mode)
            {
                case 0: pitchFromHorizon = 55.0; height = 270.0; label = "Camera 1 (Steep 55°)"; break;
                case 2: pitchFromHorizon = 40.0; height = 270.0; label = "Camera 3 (Low 40°)"; break;
                case 3: pitchFromHorizon = 75.0; height = 370.0; label = "Camera 4 (High Top 75°)"; break;
                default: pitchFromHorizon = 45.0; height = 270.0; label = "Camera 2 (Default 45°)"; break;
            }

            Heading = -90.0;
            Pitch = pitchFromHorizon;
            Distance = height / Math.Sin(pitchFromHorizon * Math.PI / 180.0);
            if (map != null) CenterX = map.Width * 0.5;
            Changed();
            return label;
        }

        /// <summary>
        /// Frames either the entire scene or the current selection.
        /// </summary>
        public void FitNavigation(bool selection)
        {
            if (objectDrag || routeDrag || sculptCells != null || tileDraft != null || boxDragging)
                return;

            Rect3D bounds = Rect3D.Empty;

            if (selection)
            {
                var ids = SelectedObjects;
                if (ids.Length == 0) return;

                // Use model bounds where available, plus spawn point as a
                // fallback for markers (which have no geometry).
                foreach (var part in sceneryIds)
                    if (ids.Contains(part.Value)) bounds.Union(part.Key.Bounds);
                foreach (int id in ids)
                {
                    var p = map.Objects[id];
                    bounds.Union(new Point3D(MapWorld.SpawnX(p.X), MapWorld.SpawnY(p.Y), 0));
                }
            }
            else
            {
                bounds = scene.Bounds;
            }

            if (bounds.IsEmpty) return;

            CenterX = (bounds.X + bounds.SizeX / 2) / MapWorld.TileSize;
            CenterY = (bounds.Y + bounds.SizeY / 2) / MapWorld.TileSize;

            // The orbit target uses Z=0. Enclose the bounds around that target.
            double z = Math.Max(Math.Abs(bounds.Z), Math.Abs(bounds.Z + bounds.SizeZ));
            double radius = Math.Sqrt(bounds.SizeX * bounds.SizeX / 4
                                    + bounds.SizeY * bounds.SizeY / 4
                                    + z * z);
            Distance = Math.Max(100, radius / Math.Sin(Math.PI / 6) * 1.1);

            if (!selection) { Heading = -90; Pitch = 80; }

            Changed();
        }

        private static Brush MinimapCategoryBrush(string category)
        {
            switch (category)
            {
                case "Tanks":
                case "Turrets & cannons":
                    return Brushes. Tomato;
                case "Aircraft / Bosses":
                    return Brushes.DeepSkyBlue;
                case "Vehicles / launchers":
                    return Brushes.Orange;
                case "Pickups":
                    return Brushes.LimeGreen;
                case "Ships":
                    return Brushes.DodgerBlue;
                case "Buildings & structures":
                    return Brushes. RosyBrown;
                default:
                    return Brushes.SlateGray;
            }
        }

        /// <summary>
        /// Selects the placed object closest to the given map grid coordinates
        /// (used by Right-Click on the minimap).
        /// </summary>
        public bool SelectNearestOnMinimap(double mapX, double mapY, bool toggle)
        {
            int best = -1;
            double bestDistSq = 9.0; // within 3 grid cells
            for (int i = 0; i < map.Objects.Count; i++)
            {
                double dx = map.Objects[i].X - mapX;
                double dy = map.Objects[i].Y - mapY;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = i;
                }
            }
            if (best < 0) return false;
            PickGroup(best, toggle);
            return true;
        }

        private static readonly Pen MinimapFootprintPen = new Pen(Color.FromArgb(140, 102, 255, 204), 1f);
        private Bitmap minimapTerrainCache;
        private int minimapCacheWidth;
        private int minimapCacheHeight;
        private int minimapCacheVersion = -1;
        private bool minimapDisposeWired;

        private Bitmap GetOrBuildMinimapTerrain(int width, int height)
        {
            if (minimapTerrainCache != null
                && minimapCacheWidth == width
                && minimapCacheHeight == height
                && minimapCacheVersion == terrainVersion)
            {
                return minimapTerrainCache;
            }

            minimapTerrainCache?.Dispose();
            var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var cellBrush = new SolidBrush(Color.Black))
            {
                g.Clear(Color.FromArgb(20, 28, 36));
                int stepX = Math.Max(1, map.Width / 64);
                int stepY = Math.Max(1, map.Height / 256);
                int waterStored = -1;
                if (objectWaterZ.HasValue && terrainProvider.HeightMaximum > terrainProvider.HeightMinimum)
                {
                    waterStored = (int)Math.Round(
                        (objectWaterZ.Value - terrainProvider.HeightMinimum)
                        / (terrainProvider.HeightMaximum - terrainProvider.HeightMinimum) * 255.0);
                }

                for (int y = 0; y < map.Height; y += stepY)
                {
                    float py0 = height - (y + stepY) / (float)map.Height * height;
                    float py1 = height - y / (float)map.Height * height;
                    float cellH = Math.Max(1f, py1 - py0);

                    for (int x = 0; x < map.Width; x += stepX)
                    {
                        uint cell = map.Cells[y * map.Width + x];
                        int h = (int)(cell & 0xFF);
                        uint tileSheet = (cell >> 8) & 0xFF;
                        if (waterStored >= 0 && h < waterStored)
                        {
                            int depth = Math.Max(18, 55 - (waterStored - h) / 4);
                            cellBrush.Color = Color.FromArgb(18, depth, depth + 35);
                        }
                        else if (tileSheet > 0)
                        {
                            int v = 55 + h * 45 / 255;
                            cellBrush.Color = Color.FromArgb(v + 12, v + 8, v);
                        }
                        else
                        {
                            int v = 28 + h * 52 / 255;
                            cellBrush.Color = Color.FromArgb(v, v + 8, v + 4);
                        }

                        float px0 = x / (float)map.Width * width;
                        float px1 = (x + stepX) / (float)map.Width * width;
                        g.FillRectangle(cellBrush, px0, py0, Math.Max(1f, px1 - px0), cellH);
                    }
                }
            }

            minimapTerrainCache = bmp;
            minimapCacheWidth = width;
            minimapCacheHeight = height;
            minimapCacheVersion = terrainVersion;
            if (!minimapDisposeWired)
            {
                minimapDisposeWired = true;
                Disposed += (s, e) => { minimapTerrainCache?.Dispose(); minimapTerrainCache = null; };
            }
            return bmp;
        }

        /// <summary>
        /// Renders the minimap: cached terrain elevation/water backdrop, color-coded
        /// dots per object category (gold with white outline if selected),
        /// selected route path, and camera footprint + crosshair.
        /// </summary>
        public void DrawNavigation(Graphics graphics, Rectangle area)
        {
            if (area.Width <= 0 || area.Height <= 0 || map.Width <= 0 || map.Height <= 0)
            {
                graphics.Clear(Color.FromArgb(20, 28, 36));
                return;
            }

            // 1. Cached terrain height & water backdrop (zero per-repaint SolidBrush allocations)
            var backdrop = GetOrBuildMinimapTerrain(area.Width, area.Height);
            graphics.DrawImageUnscaled(backdrop, area.Left, area.Top);
            graphics.DrawRectangle(Pens.SlateGray, area);

            var selArr = SelectedObjects;
            var selected = selArr.Length > 0 ? new HashSet<int>(selArr) : null;

            // 2. Draw non-selected objects color-coded by category
            for (int i = 0; i < map.Objects.Count; i++)
            {
                if (selected != null && selected.Contains(i)) continue;
                var p = map.Objects[i];
                float x = area.Left + p.X / (float)map.Width  * area.Width;
                float y = area.Bottom - p.Y / (float)map.Height * area.Height;
                string cat = GlTerrainWindow.ObjectCategory(map.Types[p.Type]);
                graphics.FillRectangle(MinimapCategoryBrush(cat), x - 2, y - 2, 4, 4);
            }

            // 3. Draw selected objects and their routes on top
            if (selected != null)
            {
                foreach (int i in selected)
                {
                    if (i < 0 || i >= map.Objects.Count) continue;
                    var p = map.Objects[i];
                    float sx = area.Left + p.X / (float)map.Width  * area.Width;
                    float sy = area.Bottom - p.Y / (float)map.Height * area.Height;

                    if (p.Route.Count > 0)
                    {
                        float prevX = sx, prevY = sy;
                        foreach (var wp in p.Route)
                        {
                            float wx = area.Left + wp.X / (float)map.Width  * area.Width;
                            float wy = area.Bottom - wp.Y / (float)map.Height * area.Height;
                            graphics.DrawLine(Pens.MediumSpringGreen, prevX, prevY, wx, wy);
                            graphics.FillRectangle(Brushes.MediumSpringGreen, wx - 1.5f, wy - 1.5f, 3, 3);
                            prevX = wx;
                            prevY = wy;
                        }
                    }

                    graphics.FillRectangle(Brushes.Gold, sx - 3, sy - 3, 6, 6);
                    graphics.DrawRectangle(Pens.White, sx - 3, sy - 3, 6, 6);
                }
            }

            // 4. Camera footprint & center crosshair
            float cx = area.Left + (float)(CenterX / map.Width  * area.Width);
            float cy = area.Bottom - (float)(CenterY / map.Height * area.Height);
            float halfSpanX = Math.Max(4f, (float)(Distance / MapWorld.TileSize * 0.55 / map.Width * area.Width));
            float halfSpanY = Math.Max(4f, (float)(Distance / MapWorld.TileSize * 0.45 / map.Height * area.Height));
            graphics.DrawRectangle(MinimapFootprintPen, cx - halfSpanX, cy - halfSpanY, halfSpanX * 2, halfSpanY * 2);
            graphics.DrawEllipse(Pens.Aquamarine, cx - 5, cy - 5, 10, 10);
            graphics.DrawLine(Pens.Aquamarine, cx - 9, cy, cx + 9, cy);
            graphics.DrawLine(Pens.Aquamarine, cx, cy - 9, cx, cy + 9);
        }
    }

    public sealed partial class GlTerrainWindow
    {
        private void SetupNavigation(FlowLayoutPanel tools)
        {
            var waterAnimation = new CheckBox { Text = "Animate water (preview)", AutoSize = true };
            waterAnimation.CheckedChanged += (s, e) => Preview.AnimateWater = waterAnimation.Checked;
            tools.Controls.Add(waterAnimation);

            var fit = new Button { Text = "Fit map", AutoSize = true };
            var focus = new Button { Text = "Focus selection (Ctrl+F)", AutoSize = true };
            fit.Click   += (s, e) => Preview.FitNavigation(false);
            focus.Click += (s, e) => Preview.FitNavigation(true);
            tools.Controls.Add(fit);
            tools.Controls.Add(focus);
        }

        private void SetupMinimap(TabControl tabs)
        {
            var page = new TabPage("Map overview");
            var surface = new Panel { Dock = DockStyle.Fill };
            typeof(Panel).InvokeMember(
                "DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, surface, new object[] { true });

            var hint = new Label
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(4),
                Text = "Left-drag: pan camera • Right-click: select object\r\n" +
                       "Gold: selected • Red: tanks/turrets • Blue: air/ships • Green: items",
            };

            Func<Rectangle> area = () =>
            {
                Size size = Preview.NavigationMapSize;
                double scale = Math.Min(
                    Math.Max(1, surface.Width  - 24) / (double)size.Width,
                    Math.Max(1, surface.Height - 24) / (double)size.Height);
                int width  = Math.Max(1, (int)(size.Width  * scale));
                int height = Math.Max(1, (int)(size.Height * scale));
                return new Rectangle((surface.Width - width) / 2, (surface.Height - height) / 2, width, height);
            };

            bool draggingMinimap = false;
            Action<MouseEventArgs> panFromMouse = e =>
            {
                Rectangle rect = area();
                if (rect.Width <= 0 || rect.Height <= 0) return;
                Size size = Preview.NavigationMapSize;
                double mx = (e.X - rect.Left) * size.Width / (double)rect.Width;
                double my = (rect.Bottom - e.Y) * size.Height / (double)rect.Height;
                Preview.NavigateTo(mx, my);
            };

            surface.Paint  += (s, e) => Preview.DrawNavigation(e.Graphics, area());
            surface.Resize += (s, e) => surface.Invalidate();

            surface.MouseDown += (s, e) =>
            {
                Rectangle rect = area();
                if (!rect.Contains(e.Location)) return;

                if (e.Button == MouseButtons.Left)
                {
                    draggingMinimap = true;
                    panFromMouse(e);
                }
                else if (e.Button == MouseButtons.Right)
                {
                    Size size = Preview.NavigationMapSize;
                    double mx = (e.X - rect.Left) * size.Width / (double)rect.Width;
                    double my = (rect.Bottom - e.Y) * size.Height / (double)rect.Height;
                    Preview.SelectNearestOnMinimap(mx, my, (ModifierKeys & Keys.Control) != 0);
                }
            };
            surface.MouseMove += (s, e) =>
            {
                if (draggingMinimap && (e.Button & MouseButtons.Left) != 0)
                    panFromMouse(e);
            };
            surface.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    draggingMinimap = false;
            };

            Preview.ViewChanged      += (s, e) => surface.Invalidate();
            Preview.SelectionChanged += (s, e) => surface.Invalidate();

            page.Controls.Add(surface);
            page.Controls.Add(hint);
            tabs.TabPages.Add(page);
        }
    }

    public sealed partial class GlTerrainControl
    {
        /// <summary>
        /// When true, renders the 3D playable flight corridor, spawn-activation horizon,
        /// despawn edge, and selected object's wake-up trigger line.
        /// </summary>
        public bool ShowEncounterOverlay;

        private void DrawEncounterCorridor()
        {
            if (!ShowEncounterOverlay || map == null || CutsceneCameraOverride) return;

            float mapMaxY = map.Height * MapWorld.TileSizeF;
            float centerX = map.Width * MapWorld.TileSizeF * 0.5f;

            // Engine constants (game_camera.h & level_runtime.cpp):
            // Camera X clamps to center ± 62 (578..702 on a 32-tile map); player helicopter at Z=100
            // can reach ~175 world units beyond camera X on each side (total corridor half-width = 237).
            float leftRail = Math.Max(0f, centerX - 237f);
            float rightRail = Math.Min(map.Width * MapWorld.TileSizeF, centerX + 237f);
            float camMinX = Math.Max(0f, centerX - 62f);
            float camMaxX = Math.Min(map.Width * MapWorld.TileSizeF, centerX + 62f);
            const float flightZ = 100f;

            glDisable(GL_TEXTURE_2D);
            glDisable(GL_FOG);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);

            // 1. Playable flight corridor rails (cyan) + subtle camera-rail center guides
            glLineWidth(2.0f);
            glColor4f(0.18f, 0.85f, 1.0f, 0.72f);
            glBegin(GL_LINES);
            glVertex3f(leftRail, 0f, flightZ);
            glVertex3f(leftRail, mapMaxY, flightZ);
            glVertex3f(rightRail, 0f, flightZ);
            glVertex3f(rightRail, mapMaxY, flightZ);
            glEnd();

            // Subtle 10-tile cross ticks along corridor rails + faint camera clamp rails
            glLineWidth(1.0f);
            glColor4f(0.18f, 0.85f, 1.0f, 0.24f);
            glBegin(GL_LINES);
            glVertex3f(camMinX, 0f, flightZ);
            glVertex3f(camMinX, mapMaxY, flightZ);
            glVertex3f(camMaxX, 0f, flightZ);
            glVertex3f(camMaxX, mapMaxY, flightZ);
            for (int tileY = 0; tileY <= map.Height; tileY += 10)
            {
                float wy = tileY * MapWorld.TileSizeF;
                glVertex3f(leftRail, wy, flightZ);
                glVertex3f(leftRail + 18f, wy, flightZ);
                glVertex3f(rightRail - 18f, wy, flightZ);
                glVertex3f(rightRail, wy, flightZ);
            }
            glEnd();

            // 2. Live scroll window anchored to current editor CenterY (player Y ≈ focusY, mapPos = focusY - 200)
            float focusY = (float)(CenterY * MapWorld.TileSize);
            float mapPos = focusY - 200f;
            float spawnHorizonY = mapPos + 1000f; // camera.field[22] = mapPos + 1000
            float despawnEdgeY = mapPos - 64f;    // camera.field[21] = mapPos - 64
            float viewMinY = Math.Max(0f, mapPos + 70f);
            float viewMaxY = Math.Min(mapMaxY, mapPos + 470f);

            // Translucent amber band showing approximate in-game visible camera window
            if (viewMaxY > viewMinY)
            {
                glColor4f(1.0f, 0.85f, 0.25f, 0.10f);
                glBegin(GL_QUADS);
                glVertex3f(leftRail, viewMinY, flightZ - 1f);
                glVertex3f(rightRail, viewMinY, flightZ - 1f);
                glVertex3f(rightRail, viewMaxY, flightZ - 1f);
                glVertex3f(leftRail, viewMaxY, flightZ - 1f);
                glEnd();
            }

            // Green spawn-activation horizon (+1000 ahead of mapPos)
            if (spawnHorizonY >= 0f && spawnHorizonY <= mapMaxY)
            {
                glLineWidth(2.6f);
                glColor4f(0.22f, 0.96f, 0.42f, 0.90f);
                glBegin(GL_LINES);
                glVertex3f(leftRail - 40f, spawnHorizonY, flightZ);
                glVertex3f(rightRail + 40f, spawnHorizonY, flightZ);
                glEnd();
            }

            // Red behind-camera despawn edge (-64 behind mapPos)
            if (despawnEdgeY >= 0f && despawnEdgeY <= mapMaxY)
            {
                glLineWidth(2.2f);
                glColor4f(1.0f, 0.28f, 0.26f, 0.80f);
                glBegin(GL_LINES);
                glVertex3f(leftRail - 40f, despawnEdgeY, flightZ);
                glVertex3f(rightRail + 40f, despawnEdgeY, flightZ);
                glEnd();
            }

            // 3. Selected object's wake-up trigger line (where player helicopter is when this object activates)
            if (SelectedIndex >= 0 && SelectedIndex < map.Objects.Count)
            {
                var p = map.Objects[SelectedIndex];
                float objX = (float)MapWorld.SpawnX(p.X);
                float objY = (float)MapWorld.SpawnY(p.Y);
                float objZ = (float)ObjectZ(p, p.X, p.Y);
                float wakePlayerY = objY - 800f; // mapPos = objY - 1000 => player (~mapPos + 200) is at objY - 800

                if (wakePlayerY >= 0f && wakePlayerY <= mapMaxY)
                {
                    glLineWidth(2.4f);
                    glColor4f(1.0f, 0.58f, 0.14f, 0.95f);
                    glBegin(GL_LINES);
                    for (float x = leftRail; x < rightRail; x += 28f)
                    {
                        float x2 = Math.Min(rightRail, x + 16f);
                        glVertex3f(x, wakePlayerY, flightZ + 1f);
                        glVertex3f(x2, wakePlayerY, flightZ + 1f);
                    }
                    glEnd();

                    // Faint tether from selected object south to its player wake-up line
                    glLineWidth(1.4f);
                    glColor4f(1.0f, 0.58f, 0.14f, 0.45f);
                    glBegin(GL_LINES);
                    glVertex3f(objX, objY, objZ + 4f);
                    glVertex3f(objX, wakePlayerY, flightZ + 1f);
                    glEnd();
                }
            }

            glLineWidth(1.0f);
            glDisable(GL_BLEND);
            glEnable(GL_TEXTURE_2D);
        }
    }
}
