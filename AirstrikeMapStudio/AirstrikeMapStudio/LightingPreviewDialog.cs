using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Modeless floating tool window for tuning fog, sun color/direction, ambient tint,
    /// and night mode in real time while watching the 3D OpenGL viewport update live.
    /// </summary>
    public sealed class LightingPreviewDialog : Form
    {
        private readonly GlTerrainControl preview;
        private readonly string dataFolder;
        private readonly string currentMapPath;
        private readonly Action<string> notifyToast;
        private readonly GlTerrainControl.AtmosphereState original;
        private GlTerrainControl.AtmosphereState current;

        private readonly CheckBox chkFog;
        private readonly Button btnFogColor;
        private readonly TrackBar trkFogStart;
        private readonly TrackBar trkFogEnd;
        private readonly Label lblFogStartVal;
        private readonly Label lblFogEndVal;

        private readonly Button btnSunColor;
        private readonly Button btnAmbientColor;
        private readonly CheckBox chkNight;
        private readonly TrackBar trkSunX;
        private readonly TrackBar trkSunY;
        private readonly TrackBar trkSunZ;
        private readonly Label lblSunXVal;
        private readonly Label lblSunYVal;
        private readonly Label lblSunZVal;
        private readonly TrackBar trkWaterZ;
        private readonly Label lblWaterZVal;

        private readonly Label lblStatus;
        private bool syncingUi;

        public LightingPreviewDialog(GlTerrainControl viewport, string gameDataFolder, string openMapPath, Action<string> showToast = null)
        {
            preview = viewport ?? throw new ArgumentNullException(nameof(viewport));
            dataFolder = gameDataFolder ?? "";
            currentMapPath = openMapPath ?? "";
            notifyToast = showToast;

            original = preview.CaptureAtmosphere();
            current = original.Clone();

            Text = "Live Lighting & Atmosphere Tuner";
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            ClientSize = new Size(466, 622);
            Font = EditorTheme.UiRegular;

            int y = 10;

            // ── 1. Presets ──────────────────────────────────────────────
            var grpPresets = new GroupBox
            {
                Text = "Atmosphere Presets (1-Click Preview)",
                Location = new Point(12, y),
                Size = new Size(442, 98),
            };
            var presetFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 4),
            };
            AddPresetButton(presetFlow, "Desert Day", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.40f, FogG = 0.40f, FogB = 0.30f, FogStart = 650, FogEnd = 900,
                SunR = 0.90f, SunG = 0.90f, SunB = 0.85f, SunX = -1.0, SunY = -0.5, SunZ = 1.0,
                AmbientR = 0.30f, AmbientG = 0.30f, AmbientB = 0.15f, Night = false
            });
            AddPresetButton(presetFlow, "Grass Day", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.30f, FogG = 0.40f, FogB = 0.32f, FogStart = 650, FogEnd = 880,
                SunR = 0.90f, SunG = 0.90f, SunB = 0.65f, SunX = -1.0, SunY = -0.2, SunZ = 1.0,
                AmbientR = 0.22f, AmbientG = 0.25f, AmbientB = 0.14f, Night = false
            });
            AddPresetButton(presetFlow, "Golden Sunset", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.55f, FogG = 0.32f, FogB = 0.20f, FogStart = 520, FogEnd = 860,
                SunR = 1.00f, SunG = 0.62f, SunB = 0.28f, SunX = -0.7, SunY = 1.0, SunZ = 0.55,
                AmbientR = 0.22f, AmbientG = 0.16f, AmbientB = 0.28f, Night = false
            });
            AddPresetButton(presetFlow, "Night Strike", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.08f, FogG = 0.10f, FogB = 0.18f, FogStart = 420, FogEnd = 780,
                SunR = 0.40f, SunG = 0.48f, SunB = 0.65f, SunX = -0.8, SunY = -0.4, SunZ = 0.7,
                AmbientR = 0.14f, AmbientG = 0.16f, AmbientB = 0.26f, Night = true
            });
            AddPresetButton(presetFlow, "Arctic Fog", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.72f, FogG = 0.78f, FogB = 0.85f, FogStart = 420, FogEnd = 820,
                SunR = 0.88f, SunG = 0.92f, SunB = 1.00f, SunX = -0.9, SunY = -0.3, SunZ = 0.9,
                AmbientR = 0.38f, AmbientG = 0.42f, AmbientB = 0.48f, Night = false
            });
            AddPresetButton(presetFlow, "Volcanic Haze", new GlTerrainControl.AtmosphereState
            {
                FogEnabled = true, FogR = 0.36f, FogG = 0.16f, FogB = 0.10f, FogStart = 440, FogEnd = 820,
                SunR = 0.95f, SunG = 0.48f, SunB = 0.22f, SunX = -0.6, SunY = 0.8, SunZ = 0.6,
                AmbientR = 0.26f, AmbientG = 0.12f, AmbientB = 0.10f, Night = false
            });
            grpPresets.Controls.Add(presetFlow);
            Controls.Add(grpPresets);
            y += 106;

            // ── 2. Fog ──────────────────────────────────────────────────
            var grpFog = new GroupBox
            {
                Text = "Distance Fog && Horizon Sky (Instant)",
                Location = new Point(12, y),
                Size = new Size(442, 138),
            };
            chkFog = new CheckBox { Text = "Enable Fog", Location = new Point(12, 24), AutoSize = true };
            chkFog.CheckedChanged += (s, e) =>
            {
                if (syncingUi) return;
                current.FogEnabled = chkFog.Checked;
                preview.ApplyLiveAtmosphere(current, rebuildLighting: false);
            };
            var lblFogCol = new Label { Text = "Fog / Sky:", Location = new Point(150, 26), AutoSize = true };
            btnFogColor = new Button { Location = new Point(226, 20), Size = new Size(202, 28), Text = "Pick Color…" };
            btnFogColor.Click += (s, e) =>
            {
                if (PickColor(FromFloats(current.FogR, current.FogG, current.FogB), out Color c))
                {
                    current.FogR = c.R / 255f;
                    current.FogG = c.G / 255f;
                    current.FogB = c.B / 255f;
                    current.FogEnabled = true;
                    SyncUiFromState();
                    preview.ApplyLiveAtmosphere(current, rebuildLighting: false);
                }
            };

            var lblFs = new Label { Text = "Start Dist:", Location = new Point(12, 62), AutoSize = true };
            trkFogStart = new TrackBar { Location = new Point(92, 58), Size = new Size(274, 28), AutoSize = false, Minimum = 50, Maximum = 1200, TickFrequency = 100 };
            lblFogStartVal = new Label { Location = new Point(372, 62), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };
            trkFogStart.Scroll += (s, e) =>
            {
                if (syncingUi) return;
                current.FogStart = trkFogStart.Value;
                if (current.FogEnd < current.FogStart + 50)
                {
                    current.FogEnd = current.FogStart + 50;
                    syncingUi = true;
                    trkFogEnd.Value = Math.Min(trkFogEnd.Maximum, (int)current.FogEnd);
                    syncingUi = false;
                }
                lblFogStartVal.Text = ((int)current.FogStart).ToString(CultureInfo.InvariantCulture);
                lblFogEndVal.Text = ((int)current.FogEnd).ToString(CultureInfo.InvariantCulture);
                preview.ApplyLiveAtmosphere(current, rebuildLighting: false);
                preview.Update();
            };

            var lblFe = new Label { Text = "End Dist:", Location = new Point(12, 98), AutoSize = true };
            trkFogEnd = new TrackBar { Location = new Point(92, 94), Size = new Size(274, 28), AutoSize = false, Minimum = 150, Maximum = 1800, TickFrequency = 150 };
            lblFogEndVal = new Label { Location = new Point(372, 98), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };
            trkFogEnd.Scroll += (s, e) =>
            {
                if (syncingUi) return;
                current.FogEnd = Math.Max(current.FogStart + 20, trkFogEnd.Value);
                lblFogEndVal.Text = ((int)current.FogEnd).ToString(CultureInfo.InvariantCulture);
                preview.ApplyLiveAtmosphere(current, rebuildLighting: false);
                preview.Update();
            };

            grpFog.Controls.AddRange(new Control[]
            {
                chkFog, lblFogCol, btnFogColor, lblFs, trkFogStart, lblFogStartVal, lblFe, trkFogEnd, lblFogEndVal
            });
            Controls.Add(grpFog);
            y += 146;

            // ── 3. Sun & Ambient Lighting ───────────────────────────────
            var grpLight = new GroupBox
            {
                Text = "Sun && Ambient Lighting (Live Re-bake)",
                Location = new Point(12, y),
                Size = new Size(442, 186),
            };
            btnSunColor = new Button { Location = new Point(12, 22), Size = new Size(146, 28), Text = "Sun Color…" };
            btnSunColor.Click += (s, e) =>
            {
                if (PickColor(FromFloats(current.SunR, current.SunG, current.SunB), out Color c))
                {
                    current.SunR = c.R / 255f;
                    current.SunG = c.G / 255f;
                    current.SunB = c.B / 255f;
                    SyncUiFromState();
                    ScheduleLightingBake();
                }
            };
            btnAmbientColor = new Button { Location = new Point(166, 22), Size = new Size(146, 28), Text = "Ambient…" };
            btnAmbientColor.Click += (s, e) =>
            {
                if (PickColor(FromFloats(current.AmbientR, current.AmbientG, current.AmbientB), out Color c))
                {
                    current.AmbientR = c.R / 255f;
                    current.AmbientG = c.G / 255f;
                    current.AmbientB = c.B / 255f;
                    SyncUiFromState();
                    ScheduleLightingBake();
                }
            };
            chkNight = new CheckBox { Text = "Night Mode", Location = new Point(322, 26), AutoSize = true };
            chkNight.CheckedChanged += (s, e) =>
            {
                if (syncingUi) return;
                current.Night = chkNight.Checked;
                ScheduleLightingBake();
            };

            var lblSx = new Label { Text = "Sun Dir X:", Location = new Point(12, 66), AutoSize = true };
            trkSunX = new TrackBar { Location = new Point(92, 62), Size = new Size(274, 28), AutoSize = false, Minimum = -100, Maximum = 100, TickFrequency = 25 };
            lblSunXVal = new Label { Location = new Point(372, 66), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };

            var lblSy = new Label { Text = "Sun Dir Y:", Location = new Point(12, 102), AutoSize = true };
            trkSunY = new TrackBar { Location = new Point(92, 98), Size = new Size(274, 28), AutoSize = false, Minimum = -100, Maximum = 100, TickFrequency = 25 };
            lblSunYVal = new Label { Location = new Point(372, 102), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };

            var lblSz = new Label { Text = "Sun Dir Z:", Location = new Point(12, 138), AutoSize = true };
            trkSunZ = new TrackBar { Location = new Point(92, 134), Size = new Size(274, 28), AutoSize = false, Minimum = -100, Maximum = 100, TickFrequency = 25 };
            lblSunZVal = new Label { Location = new Point(372, 138), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };

            EventHandler onSunScroll = (s, e) =>
            {
                if (syncingUi) return;
                current.SunX = trkSunX.Value / 100.0;
                current.SunY = trkSunY.Value / 100.0;
                current.SunZ = trkSunZ.Value / 100.0;
                lblSunXVal.Text = current.SunX.ToString("0.00", CultureInfo.InvariantCulture);
                lblSunYVal.Text = current.SunY.ToString("0.00", CultureInfo.InvariantCulture);
                lblSunZVal.Text = current.SunZ.ToString("0.00", CultureInfo.InvariantCulture);
                ScheduleLightingBake();
            };
            trkSunX.Scroll += onSunScroll;
            trkSunY.Scroll += onSunScroll;
            trkSunZ.Scroll += onSunScroll;

            grpLight.Controls.AddRange(new Control[]
            {
                btnSunColor, btnAmbientColor, chkNight,
                lblSx, trkSunX, lblSunXVal,
                lblSy, trkSunY, lblSunYVal,
                lblSz, trkSunZ, lblSunZVal
            });
            Controls.Add(grpLight);
            y += 194;

            // ── 4. Water Elevation ──────────────────────────────────────
            var grpWater = new GroupBox
            {
                Text = current.HasWater ? "Water Elevation (Instant)" : "Water Elevation (No water plane in this map)",
                Location = new Point(12, y),
                Size = new Size(442, 66),
            };
            var lblWz = new Label { Text = "Water Z:", Location = new Point(12, 28), AutoSize = true };
            trkWaterZ = new TrackBar
            {
                Location = new Point(92, 24),
                Size = new Size(274, 28),
                AutoSize = false,
                Minimum = -140,
                Maximum = 120,
                TickFrequency = 20,
                Enabled = current.HasWater,
            };
            lblWaterZVal = new Label { Location = new Point(372, 28), Size = new Size(56, 20), TextAlign = ContentAlignment.MiddleRight };
            trkWaterZ.Scroll += (s, e) =>
            {
                if (syncingUi || !current.HasWater) return;
                current.WaterZ = trkWaterZ.Value;
                lblWaterZVal.Text = ((int)current.WaterZ).ToString(CultureInfo.InvariantCulture);
                preview.ApplyLiveAtmosphere(current, rebuildLighting: false);
                preview.Update();
            };
            grpWater.Controls.AddRange(new Control[] { lblWz, trkWaterZ, lblWaterZVal });
            Controls.Add(grpWater);
            y += 74;

            // ── 5. Status + Actions ─────────────────────────────────────
            lblStatus = new Label
            {
                Text = "Adjust sliders to preview live in the 3D viewport.",
                Font = EditorTheme.UiCaption,
                Location = new Point(12, y),
                Size = new Size(442, 20),
            };
            Controls.Add(lblStatus);
            y += 28;

            var btnSave = new Button
            {
                Text = "Save to levels.txt",
                Font = EditorTheme.UiBold,
                Location = new Point(12, y),
                Size = new Size(164, 32),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) => SaveToLevelsTxt();

            var btnReset = new Button
            {
                Text = "Reset",
                Location = new Point(186, y),
                Size = new Size(110, 32),
            };
            btnReset.Click += (s, e) =>
            {
                current = original.Clone();
                SyncUiFromState();
                preview.ApplyLiveAtmosphere(current, rebuildLighting: true);
                lblStatus.Text = "Reverted to original viewport atmosphere.";
            };

            var btnClose = new Button
            {
                Text = "Close",
                Location = new Point(358, y),
                Size = new Size(96, 32),
            };
            btnClose.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { btnSave, btnReset, btnClose });

            EditorTheme.ApplyToDialog(this);
            SyncUiFromState();
        }

        private void AddPresetButton(FlowLayoutPanel panel, string label, GlTerrainControl.AtmosphereState preset)
        {
            var b = new Button { Text = label, AutoSize = true, Height = 26, Margin = new Padding(3) };
            b.Click += (s, e) =>
            {
                bool hasWater = current.HasWater;
                double waterZ = current.WaterZ;
                current = preset.Clone();
                current.HasWater = hasWater;
                current.WaterZ = waterZ;
                SyncUiFromState();
                preview.ApplyLiveAtmosphere(current, rebuildLighting: true);
                preview.Update();
                lblStatus.Text = $"Applied '{label}' preview preset.";
            };
            panel.Controls.Add(b);
        }

        private void ScheduleLightingBake()
        {
            if (IsDisposed || preview.IsDisposed) return;
            preview.ApplyLiveAtmosphere(current, rebuildLighting: true);
            preview.Update();
        }

        private void SyncUiFromState()
        {
            syncingUi = true;
            try
            {
                chkFog.Checked = current.FogEnabled;
                StyleSwatch(btnFogColor, FromFloats(current.FogR, current.FogG, current.FogB), "Fog");
                StyleSwatch(btnSunColor, FromFloats(current.SunR, current.SunG, current.SunB), "Sun");
                StyleSwatch(btnAmbientColor, FromFloats(current.AmbientR, current.AmbientG, current.AmbientB), "Ambient");
                chkNight.Checked = current.Night;

                trkFogStart.Value = ClampInt((int)Math.Round(current.FogStart), trkFogStart.Minimum, trkFogStart.Maximum);
                trkFogEnd.Value = ClampInt((int)Math.Round(current.FogEnd), trkFogEnd.Minimum, trkFogEnd.Maximum);
                lblFogStartVal.Text = trkFogStart.Value.ToString(CultureInfo.InvariantCulture);
                lblFogEndVal.Text = trkFogEnd.Value.ToString(CultureInfo.InvariantCulture);

                trkSunX.Value = ClampInt((int)Math.Round(current.SunX * 100.0), -100, 100);
                trkSunY.Value = ClampInt((int)Math.Round(current.SunY * 100.0), -100, 100);
                trkSunZ.Value = ClampInt((int)Math.Round(current.SunZ * 100.0), -100, 100);
                lblSunXVal.Text = current.SunX.ToString("0.00", CultureInfo.InvariantCulture);
                lblSunYVal.Text = current.SunY.ToString("0.00", CultureInfo.InvariantCulture);
                lblSunZVal.Text = current.SunZ.ToString("0.00", CultureInfo.InvariantCulture);

                trkWaterZ.Value = ClampInt((int)Math.Round(current.WaterZ), trkWaterZ.Minimum, trkWaterZ.Maximum);
                lblWaterZVal.Text = current.HasWater ? ((int)Math.Round(current.WaterZ)).ToString(CultureInfo.InvariantCulture) : "—";
            }
            finally
            {
                syncingUi = false;
            }
        }

        private void SaveToLevelsTxt()
        {
            try
            {
                string levelsPath = Path.Combine(dataFolder, "maps", "levels.txt");
                if (string.IsNullOrWhiteSpace(dataFolder) || !File.Exists(levelsPath))
                {
                    MessageBox.Show(this, "Could not locate data\\maps\\levels.txt for this game folder.", "Save Atmosphere", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var doc = new MissionDocument(levelsPath);
                int match = -1;
                if (!string.IsNullOrWhiteSpace(currentMapPath))
                {
                    string fullOpen = Path.GetFullPath(currentMapPath);
                    for (int i = 0; i < doc.Entries.Count; i++)
                    {
                        string rel = MissionPreset.Quoted(doc.Entries[i].Block, "map");
                        try
                        {
                            if (string.Equals(MissionSettings.FullPath(dataFolder, rel), fullOpen, StringComparison.OrdinalIgnoreCase))
                            {
                                match = i;
                                break;
                            }
                        }
                        catch (Exception logEx) { AppLog.Warn(logEx); }
                    }
                }

                if (match < 0)
                {
                    MessageBox.Show(
                        this,
                        "This map is not currently assigned to any mission in levels.txt.\n\nUse Map → Campaign & Levels Manager… to assign it to a mission first.",
                        "Mission Not Found in levels.txt",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                var ms = MissionSettings.Read(doc.Entries[match].Block);
                ms.FogEnabled = current.FogEnabled;
                ms.FogRed = Math.Round(current.FogR, 3);
                ms.FogGreen = Math.Round(current.FogG, 3);
                ms.FogBlue = Math.Round(current.FogB, 3);
                ms.FogStart = Math.Round(current.FogStart, 1);
                ms.FogEnd = Math.Round(current.FogEnd, 1);
                ms.SunRed = Math.Round(current.SunR, 3);
                ms.SunGreen = Math.Round(current.SunG, 3);
                ms.SunBlue = Math.Round(current.SunB, 3);
                ms.SunX = Math.Round(current.SunX, 2);
                ms.SunY = Math.Round(current.SunY, 2);
                ms.SunZ = Math.Round(current.SunZ, 2);
                ms.AmbientRed = Math.Round(current.AmbientR, 3);
                ms.AmbientGreen = Math.Round(current.AmbientG, 3);
                ms.AmbientBlue = Math.Round(current.AmbientB, 3);
                ms.Night = current.Night;
                if (current.HasWater && ms.WaterEnabled)
                    ms.WaterHeight = Math.Round(current.WaterZ, 1);

                string backup = doc.Save(match, ms, dataFolder);
                string missionName = MissionPreset.Quoted(doc.Entries[match].Block, "name");
                lblStatus.Text = backup == null
                    ? $"No changes to save for '{missionName}'."
                    : $"Saved atmosphere to '{missionName}' in levels.txt!";
                notifyToast?.Invoke(lblStatus.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to save atmosphere:\n\n" + ex.Message, "Save Atmosphere", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool PickColor(Color initial, out Color picked)
        {
            using (var dlg = new ColorDialog { Color = initial, FullOpen = true })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    picked = dlg.Color;
                    return true;
                }
            }
            picked = initial;
            return false;
        }

        private static Color FromFloats(float r, float g, float b)
        {
            return Color.FromArgb(
                ClampInt((int)Math.Round(r * 255f), 0, 255),
                ClampInt((int)Math.Round(g * 255f), 0, 255),
                ClampInt((int)Math.Round(b * 255f), 0, 255));
        }

        private static void StyleSwatch(Button btn, Color color, string label)
        {
            btn.BackColor = color;
            double lum = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            btn.ForeColor = lum > 140 ? Color.Black : Color.White;
            btn.Text = $"{label} (#{color.R:X2}{color.G:X2}{color.B:X2})";
            btn.FlatStyle = FlatStyle.Flat;
        }

        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }
}
