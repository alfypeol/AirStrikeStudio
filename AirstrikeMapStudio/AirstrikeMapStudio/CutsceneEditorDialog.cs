using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public sealed partial class GlTerrainControl
    {
        private void DrawCutsceneOverlay3DAnd2D(int w, int h)
        {
            // 1. 3D camera spline path + keyframe markers (only when not locked into playback camera)
            if (!CutsceneCameraOverride && CutscenePathPreview != null && CutscenePathPreview.Keyframes.Count > 0)
            {
                glDisable(GL_TEXTURE_2D);
                glDisable(GL_FOG);
                glEnable(GL_BLEND);
                glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);

                var cut = CutscenePathPreview;
                if (cut.Keyframes.Count >= 2)
                {
                    glLineWidth(2.5f);
                    // Draw each continuous shot segment separately so hard cuts break cleanly
                    for (int sIdx = 0; sIdx + 1 < cut.Keyframes.Count; sIdx++)
                    {
                        var a = cut.Keyframes[sIdx];
                        var b = cut.Keyframes[sIdx + 1];
                        if (b.Cut)
                        {
                            // Faint red jump indicator across a hard cut
                            glLineWidth(1.2f);
                            glColor4f(1.0f, 0.25f, 0.20f, 0.45f);
                            glBegin(GL_LINES);
                            glVertex3f(a.X, a.Y, a.Z);
                            glVertex3f(b.X, b.Y, b.Z);
                            glEnd();
                            glLineWidth(2.5f);
                            continue;
                        }
                        int segSteps = 18;
                        glColor4f(1.0f, 0.78f, 0.22f, 0.92f);
                        glBegin(0x0003u); // GL_LINE_STRIP
                        for (int i = 0; i <= segSteps; i++)
                        {
                            float t = a.Time + (b.Time - a.Time) * i / segSteps;
                            if (i == segSteps) t = Math.Max(a.Time, b.Time - 1e-4f);
                            var p = cut.SamplePose(t);
                            glVertex3f(p.X, p.Y, p.Z);
                        }
                        glVertex3f(b.X, b.Y, b.Z);
                        glEnd();
                    }
                }

                // Draw each keyframe as a glowing 3D diamond + drop line + exact camera FOV frustum pyramid
                for (int i = 0; i < cut.Keyframes.Count; i++)
                {
                    var k = cut.Keyframes[i];
                    bool sel = (i == CutsceneSelectedKeyframe);
                    float r = sel ? 12f : 8f;

                    // Vertical drop line to Z=0 for height readability
                    glLineWidth(1.2f);
                    glColor4f(sel ? 1.0f : 0.35f, sel ? 0.35f : 0.85f, sel ? 0.20f : 1.0f, 0.40f);
                    glBegin(GL_LINES);
                    glVertex3f(k.X, k.Y, k.Z);
                    glVertex3f(k.X, k.Y, 0f);
                    glEnd();

                    // Exact 3D camera frustum pyramid pointing along the camera's look direction (-Z in view space)
                    float depth = sel ? 62f : 42f;
                    float halfH = depth * (float)Math.Tan(Math.Max(20f, Math.Min(120f, k.Fov)) * Math.PI / 360.0);
                    float halfW = halfH * 1.3333f;

                    glPushMatrix();
                    glTranslatef(k.X, k.Y, k.Z);
                    glRotatef(-k.Roll, 0, 0, 1);
                    glRotatef(-k.Yaw, 0, 1, 0);
                    glRotatef(-k.Pitch, 1, 0, 0);

                    glLineWidth(sel ? 2.4f : 1.6f);
                    if (k.Cut) glColor4f(1.0f, 0.32f, 0.22f, 0.95f);
                    else if (sel) glColor4f(1.0f, 0.55f, 0.15f, 1.0f);
                    else glColor4f(0.20f, 0.90f, 1.0f, 0.92f);

                    // 4 frustum edges from apex (0,0,0) to far rectangle at z = -depth
                    glBegin(GL_LINES);
                    glVertex3f(0, 0, 0); glVertex3f(-halfW, -halfH, -depth);
                    glVertex3f(0, 0, 0); glVertex3f( halfW, -halfH, -depth);
                    glVertex3f(0, 0, 0); glVertex3f( halfW,  halfH, -depth);
                    glVertex3f(0, 0, 0); glVertex3f(-halfW,  halfH, -depth);
                    glEnd();

                    // Far frustum frame + "up" notch on top edge
                    glBegin(GL_LINE_LOOP);
                    glVertex3f(-halfW, -halfH, -depth);
                    glVertex3f( halfW, -halfH, -depth);
                    glVertex3f( halfW,  halfH, -depth);
                    glVertex3f(-halfW,  halfH, -depth);
                    glEnd();

                    glBegin(GL_LINES);
                    glVertex3f(-halfW * 0.25f, halfH, -depth);
                    glVertex3f(0, halfH + r, -depth);
                    glVertex3f(halfW * 0.25f, halfH, -depth);
                    glVertex3f(0, halfH + r, -depth);
                    glEnd();

                    glPopMatrix();
                }

                glLineWidth(1.0f);
                glDisable(GL_BLEND);
                glEnable(GL_TEXTURE_2D);
            }

            // 2. 2D cinematic letterbox + black fade + flash overlay during preview playback/scrubbing
            if (CutsceneLetterboxAmount > 0.001f || CutsceneFlashAlpha > 0.001f || CutsceneFadeAlpha > 0.001f)
            {
                glDisable(GL_DEPTH_TEST);
                glDisable(GL_TEXTURE_2D);
                glDisable(GL_FOG);
                glEnable(GL_BLEND);
                glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);

                glMatrixMode(GL_PROJECTION);
                glPushMatrix();
                glLoadIdentity();
                glOrtho(0, Math.Max(1, w), Math.Max(1, h), 0, -1, 1);

                glMatrixMode(GL_MODELVIEW);
                glPushMatrix();
                glLoadIdentity();

                if (CutsceneFadeAlpha > 0.001f)
                {
                    glColor4f(0f, 0f, 0f, Math.Min(1.0f, CutsceneFadeAlpha));
                    glBegin(GL_QUADS);
                    glVertex3f(0, 0, 0);
                    glVertex3f(w, 0, 0);
                    glVertex3f(w, h, 0);
                    glVertex3f(0, h, 0);
                    glEnd();
                }

                if (CutsceneFlashAlpha > 0.001f)
                {
                    glColor4f(1.0f, 0.96f, 0.92f, Math.Min(1.0f, CutsceneFlashAlpha * 0.85f));
                    glBegin(GL_QUADS);
                    glVertex3f(0, 0, 0);
                    glVertex3f(w, 0, 0);
                    glVertex3f(w, h, 0);
                    glVertex3f(0, h, 0);
                    glEnd();
                }

                if (CutsceneLetterboxAmount > 0.001f)
                {
                    float barH = h * 0.123f * CutsceneLetterboxAmount;
                    glColor4f(0f, 0f, 0f, 1f);
                    glBegin(GL_QUADS);
                    glVertex3f(0, 0, 0); glVertex3f(w, 0, 0); glVertex3f(w, barH, 0); glVertex3f(0, barH, 0);
                    glVertex3f(0, h - barH, 0); glVertex3f(w, h - barH, 0); glVertex3f(w, h, 0); glVertex3f(0, h, 0);
                    glEnd();

                    glColor4f(0.85f, 0.18f, 0.08f, 0.55f * CutsceneLetterboxAmount);
                    glBegin(GL_QUADS);
                    glVertex3f(0, barH, 0); glVertex3f(w, barH, 0); glVertex3f(w, barH + 2f, 0); glVertex3f(0, barH + 2f, 0);
                    glVertex3f(0, h - barH - 2f, 0); glVertex3f(w, h - barH - 2f, 0); glVertex3f(w, h - barH, 0); glVertex3f(0, h - barH, 0);
                    glEnd();
                }

                glPopMatrix();
                glMatrixMode(GL_PROJECTION);
                glPopMatrix();
                glMatrixMode(GL_MODELVIEW);

                glDisable(GL_BLEND);
                glEnable(GL_TEXTURE_2D);
                glEnable(GL_DEPTH_TEST);
            }
        }
    }

    /// <summary>
    /// Dedicated visual GUI Cutscene Editor (.cut) with its own 3D OpenGL scene,
    /// camera keyframe capture, timeline scrubber, live playback, and timed events.
    /// </summary>
    public sealed class CutsceneEditorDialog : Form
    {
        private readonly string dataFolder;
        private CutsceneFile cutscene = new CutsceneFile();
        private string currentFilePath;
        private GlTerrainControl viewport;
        private Panel viewportHost;
        private Label previewTitleBanner;

        // Top controls
        private ComboBox mapPicker;
        private CheckBox letterboxCheck;
        private CheckBox skippableCheck;
        private Label filePathLabel;

        // Transport
        private Button playPauseBtn;
        private Button stopBtn;
        private TrackBar timelineBar;
        private Label timeLabel;
        private Label cameraReadout;
        private Timer playTimer;
        private bool isPlaying;
        private float scrubTime;
        private DateTime lastTickUtc;
        private bool updatingUi;
        private readonly HashSet<int> firedPreviewEvents = new HashSet<int>();
        private float previewQuakeAmp;
        private float previewQuakeClock;
        private float previewQuakeElapsed;
        private System.Media.SoundPlayer previewSound;

        // Keyframes UI
        private ListView kfList;
        private NumericUpDown numKfTime, numKfX, numKfY, numKfZ, numKfPitch, numKfYaw, numKfRoll, numKfFov;
        private CheckBox chkKfCut;
        private CheckBox chkCaptureAtScrub;

        // Events UI
        private ListView evList;
        private NumericUpDown numEvTime, numEvVal;
        private ComboBox cmbEvKind;
        private TextBox txtEvText;
        private Label lblEvVal;
        private Button btnBrowseWav;

        private static string ResolveDataFolder(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string cur = raw.TrimEnd('\\', '/');
            if (Directory.Exists(Path.Combine(cur, "maps"))) return cur;
            string subData = Path.Combine(cur, "data");
            if (Directory.Exists(Path.Combine(subData, "maps"))) return subData;
            // Walk up parents (e.g. if user selected data\cutscenes or data\maps)
            string walk = cur;
            for (int i = 0; i < 3; i++)
            {
                string parent = Path.GetDirectoryName(walk);
                if (string.IsNullOrEmpty(parent) || parent == walk) break;
                if (Directory.Exists(Path.Combine(parent, "maps"))) return parent;
                walk = parent;
            }
            return cur;
        }

        public CutsceneEditorDialog(string dataFolder, string initialMapName = null, string initialCutscenePath = null)
        {
            this.dataFolder = ResolveDataFolder(dataFolder);
            Text = "Cutscene Editor (.cut) — AirStrike Map Studio";
            Size = new Size(1340, 820);
            MinimumSize = new Size(1040, 680);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(24, 27, 33);
            ForeColor = Color.FromArgb(230, 234, 240);
            KeyPreview = true;

            BuildUi();
            PopulateMaps();

            string defaultCut = initialCutscenePath;
            if (string.IsNullOrEmpty(defaultCut) && !string.IsNullOrEmpty(this.dataFolder))
            {
                string cand = Path.Combine(this.dataFolder, "cutscenes", "impossible_intro.cut");
                if (File.Exists(cand)) defaultCut = cand;
            }

            if (!string.IsNullOrEmpty(defaultCut) && File.Exists(defaultCut))
            {
                LoadCutsceneFile(defaultCut);
            }
            else
            {
                cutscene = new CutsceneFile
                {
                    Map = !string.IsNullOrEmpty(initialMapName) ? initialMapName : "intro5",
                    Letterbox = true,
                    Skippable = true,
                };
                SelectMapInPicker(cutscene.Map);
                LoadMapIntoViewport(cutscene.Map);
                RefreshAllUi();
            }

            playTimer = new Timer { Interval = 16 };
            playTimer.Tick += OnPlayTick;
        }

        private void BuildUi()
        {
            // ── Top toolbar ──────────────────────────────────────────────
            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(8, 7, 8, 4),
                BackColor = Color.FromArgb(32, 36, 44),
                WrapContents = false,
            };

            var btnNew = MakeBtn("New", 58, (s, e) => NewCutscene());
            var btnOpen = MakeBtn("Open .cut…", 88, (s, e) => OpenCutsceneDialog());
            var btnSave = MakeBtn("Save", 64, (s, e) => SaveCutscene(false));
            var btnSaveAs = MakeBtn("Save As…", 80, (s, e) => SaveCutscene(true));
            btnSave.BackColor = Color.FromArgb(38, 96, 58);

            var lblMap = new Label { Text = "Map:", AutoSize = true, Margin = new Padding(14, 7, 4, 0), ForeColor = Color.LightSteelBlue };
            mapPicker = new ComboBox
            {
                Width = 170,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(2, 4, 4, 0),
                BackColor = Color.FromArgb(44, 49, 58),
                ForeColor = Color.White,
            };
            var btnLoadMap = MakeBtn("Load Map", 78, (s, e) =>
            {
                if (mapPicker.SelectedItem is string m)
                {
                    cutscene.Map = m;
                    LoadMapIntoViewport(m);
                }
            });

            letterboxCheck = new CheckBox { Text = "Letterbox", Checked = true, AutoSize = true, Margin = new Padding(14, 6, 6, 0), ForeColor = Color.White };
            letterboxCheck.CheckedChanged += (s, e) => { if (!updatingUi) cutscene.Letterbox = letterboxCheck.Checked; };

            skippableCheck = new CheckBox { Text = "Skippable", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 10, 0), ForeColor = Color.White };
            skippableCheck.CheckedChanged += (s, e) => { if (!updatingUi) cutscene.Skippable = skippableCheck.Checked; };

            filePathLabel = new Label
            {
                Text = "(unsaved)",
                AutoSize = true,
                Margin = new Padding(10, 7, 4, 0),
                ForeColor = Color.FromArgb(160, 174, 192),
            };

            topBar.Controls.AddRange(new Control[]
            {
                btnNew, btnOpen, btnSave, btnSaveAs,
                lblMap, mapPicker, btnLoadMap,
                letterboxCheck, skippableCheck, filePathLabel,
            });

            // ── Main layout: Right 430px Inspector + Draggable Splitter + Left Fill 3D Scene ───
            var rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 430,
                BackColor = Color.FromArgb(26, 30, 37),
            };
            var splitter = new Splitter
            {
                Dock = DockStyle.Right,
                Width = 5,
                BackColor = Color.FromArgb(46, 52, 64),
            };
            var leftPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(20, 22, 28),
            };

            // Left side: 3D Viewport + Bottom Transport bar
            var transportPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 82,
                BackColor = Color.FromArgb(30, 34, 42),
                Padding = new Padding(10, 6, 10, 6),
            };

            var transportRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                WrapContents = false,
            };
            playPauseBtn = MakeBtn("▶ Play Preview", 112, (s, e) => TogglePlay());
            playPauseBtn.BackColor = Color.FromArgb(180, 62, 32);
            stopBtn = MakeBtn("■ Stop / Free Cam", 124, (s, e) => StopPlaybackAndFreeCam());
            timeLabel = new Label
            {
                Text = "0.00s / 0.00s",
                AutoSize = true,
                Margin = new Padding(12, 7, 12, 0),
                Font = EditorTheme.Font("Consolas", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(255, 198, 92),
            };
            cameraReadout = new Label
            {
                Text = "Orbit camera: Left-drag orbit • Right-drag pan • Wheel zoom",
                AutoSize = true,
                Margin = new Padding(6, 7, 0, 0),
                ForeColor = Color.FromArgb(165, 178, 196),
            };
            transportRow.Controls.AddRange(new Control[] { playPauseBtn, stopBtn, timeLabel, cameraReadout });

            timelineBar = new TrackBar
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Minimum = 0,
                Maximum = 600,
                TickFrequency = 50,
                BackColor = Color.FromArgb(30, 34, 42),
            };
            timelineBar.Scroll += (s, e) =>
            {
                if (updatingUi) return;
                isPlaying = false;
                playTimer.Stop();
                playPauseBtn.Text = "▶ Play Preview";
                scrubTime = timelineBar.Value / 100f;
                ApplyScrubPreview(scrubTime);
            };

            transportPanel.Controls.Add(transportRow);
            transportPanel.Controls.Add(timelineBar);

            viewportHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Black,
            };

            previewTitleBanner = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(18, 20, 26),
                ForeColor = Color.FromArgb(255, 170, 90),
                Font = EditorTheme.Font("Segoe UI", 9.5f, FontStyle.Bold),
                Text = "Free Camera Mode — Fly to any angle and click '+ Capture Keyframe from Camera'",
            };

            leftPanel.Controls.Add(viewportHost);
            leftPanel.Controls.Add(previewTitleBanner);
            leftPanel.Controls.Add(transportPanel);

            // Right side: Tabs for Keyframes and Events
            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildKeyframesTab());
            tabs.TabPages.Add(BuildEventsTab());
            rightPanel.Controls.Add(tabs);

            Controls.Add(leftPanel);
            Controls.Add(splitter);
            Controls.Add(rightPanel);
            Controls.Add(topBar);
        }

        private TabPage BuildKeyframesTab()
        {
            var tab = new TabPage("Camera Keyframes")
            {
                BackColor = Color.FromArgb(26, 30, 37),
                ForeColor = Color.White,
                Padding = new Padding(8),
            };

            var btnCapture = MakeBtn("+ Capture Keyframe from Camera", 230, (s, e) => CaptureNewKeyframe());
            btnCapture.BackColor = Color.FromArgb(38, 102, 168);
            btnCapture.Dock = DockStyle.Top;
            btnCapture.Height = 34;

            chkCaptureAtScrub = new CheckBox
            {
                Text = "Capture at current timeline time (unchecked = append +2.0s)",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = Color.FromArgb(180, 195, 215),
            };

            var actionRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 4, 0, 0), WrapContents = false };
            var btnUpdate = MakeBtn("Update Selected", 118, (s, e) => UpdateSelectedKeyframeFromCamera());
            var btnJump = MakeBtn("Jump Camera Here", 126, (s, e) => JumpCameraToSelectedKeyframe());
            var btnDel = MakeBtn("Delete", 68, (s, e) => DeleteSelectedKeyframe());
            btnDel.BackColor = Color.FromArgb(135, 42, 42);
            actionRow.Controls.AddRange(new Control[] { btnUpdate, btnJump, btnDel });

            kfList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BackColor = Color.FromArgb(20, 23, 29),
                ForeColor = Color.White,
            };
            kfList.Columns.Add("#", 28);
            kfList.Columns.Add("Time", 52);
            kfList.Columns.Add("Position (X, Y, Z)", 150);
            kfList.Columns.Add("Angles (P, Y, R)", 125);
            kfList.Columns.Add("FOV", 46);
            kfList.SelectedIndexChanged += (s, e) =>
            {
                if (updatingUi) return;
                SyncKeyframeEditorsFromSelection();
            };
            kfList.DoubleClick += (s, e) => JumpCameraToSelectedKeyframe();

            // Numeric fine-tuner panel at bottom
            var editBox = new GroupBox
            {
                Text = "Selected Keyframe (Fine-Tune)",
                Dock = DockStyle.Bottom,
                Height = 222,
                ForeColor = Color.LightSteelBlue,
                Padding = new Padding(8),
            };
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 5,
            };
            for (int c = 0; c < 4; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, c % 2 == 0 ? 20f : 30f));

            numKfTime = MakeNum(0, 600, 2, 0.25m, OnKfFieldChanged);
            numKfFov = MakeNum(20, 120, 1, 1m, OnKfFieldChanged);
            numKfX = MakeNum(-2000, 4000, 1, 10m, OnKfFieldChanged);
            numKfY = MakeNum(-2000, 14000, 1, 10m, OnKfFieldChanged);
            numKfZ = MakeNum(-500, 2000, 1, 10m, OnKfFieldChanged);
            numKfPitch = MakeNum(-180, 180, 1, 2m, OnKfFieldChanged);
            numKfYaw = MakeNum(-180, 180, 1, 2m, OnKfFieldChanged);
            numKfRoll = MakeNum(-180, 180, 1, 2m, OnKfFieldChanged);
            chkKfCut = new CheckBox
            {
                Text = "Hard Cut (jump straight to this shot without blending)",
                AutoSize = true,
                ForeColor = Color.FromArgb(255, 165, 120),
            };
            chkKfCut.CheckedChanged += OnKfFieldChanged;

            AddPair(grid, 0, 0, "Time (s):", numKfTime);
            AddPair(grid, 0, 2, "FOV:", numKfFov);
            AddPair(grid, 1, 0, "X:", numKfX);
            AddPair(grid, 1, 2, "Pitch:", numKfPitch);
            AddPair(grid, 2, 0, "Y:", numKfY);
            AddPair(grid, 2, 2, "Yaw:", numKfYaw);
            AddPair(grid, 3, 0, "Z:", numKfZ);
            AddPair(grid, 3, 2, "Roll:", numKfRoll);
            grid.Controls.Add(chkKfCut, 0, 4);
            grid.SetColumnSpan(chkKfCut, 4);

            editBox.Controls.Add(grid);

            tab.Controls.Add(kfList);
            tab.Controls.Add(actionRow);
            tab.Controls.Add(chkCaptureAtScrub);
            tab.Controls.Add(btnCapture);
            tab.Controls.Add(editBox);
            return tab;
        }

        private TabPage BuildEventsTab()
        {
            var tab = new TabPage("Timed Events (FX / Text)")
            {
                BackColor = Color.FromArgb(26, 30, 37),
                ForeColor = Color.White,
                Padding = new Padding(8),
            };

            evList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BackColor = Color.FromArgb(20, 23, 29),
                ForeColor = Color.White,
            };
            evList.Columns.Add("Time", 56);
            evList.Columns.Add("Type", 70);
            evList.Columns.Add("Text / Sound Path", 205);
            evList.Columns.Add("Value", 58);
            evList.SelectedIndexChanged += (s, e) =>
            {
                if (updatingUi) return;
                SyncEventEditorsFromSelection();
            };

            var editBox = new GroupBox
            {
                Text = "Add / Edit Event",
                Dock = DockStyle.Bottom,
                Height = 205,
                ForeColor = Color.LightSteelBlue,
                Padding = new Padding(8),
            };

            var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 128, ColumnCount = 3, RowCount = 4 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));

            numEvTime = MakeNum(0, 600, 2, 0.25m, null);
            cmbEvKind = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(44, 49, 58),
                ForeColor = Color.White,
            };
            cmbEvKind.Items.AddRange(new object[] { "title", "subtitle", "sound", "flash", "quake", "fadeout", "fadein" });
            cmbEvKind.SelectedIndex = 0;
            cmbEvKind.SelectedIndexChanged += (s, e) => UpdateEventEditorLabels();

            txtEvText = new TextBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(44, 49, 58), ForeColor = Color.White };
            btnBrowseWav = MakeBtn("Browse…", 72, (s, e) => BrowseWavForEvent());
            numEvVal = MakeNum(0, 60, 2, 0.25m, null);
            numEvVal.Value = 2.5m;
            lblEvVal = new Label { Text = "Duration (s):", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.Gainsboro };

            grid.Controls.Add(new Label { Text = "Time (s):", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.Gainsboro }, 0, 0);
            grid.Controls.Add(numEvTime, 1, 0);
            grid.Controls.Add(new Label { Text = "Type:", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.Gainsboro }, 0, 1);
            grid.Controls.Add(cmbEvKind, 1, 1);
            grid.Controls.Add(new Label { Text = "Text / Path:", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.Gainsboro }, 0, 2);
            grid.Controls.Add(txtEvText, 1, 2);
            grid.Controls.Add(btnBrowseWav, 2, 2);
            grid.Controls.Add(lblEvVal, 0, 3);
            grid.Controls.Add(numEvVal, 1, 3);

            var rowBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, WrapContents = false };
            var btnAddEv = MakeBtn("+ Add Event", 104, (s, e) => AddOrUpdateEvent(false));
            btnAddEv.BackColor = Color.FromArgb(38, 102, 168);
            var btnUpdEv = MakeBtn("Update Selected", 116, (s, e) => AddOrUpdateEvent(true));
            var btnDelEv = MakeBtn("Delete", 68, (s, e) => DeleteSelectedEvent());
            btnDelEv.BackColor = Color.FromArgb(135, 42, 42);
            rowBtns.Controls.AddRange(new Control[] { btnAddEv, btnUpdEv, btnDelEv });

            editBox.Controls.Add(grid);
            editBox.Controls.Add(rowBtns);

            tab.Controls.Add(evList);
            tab.Controls.Add(editBox);
            UpdateEventEditorLabels();
            return tab;
        }

        private void PopulateMaps()
        {
            mapPicker.Items.Clear();
            string mapsDir = Path.Combine(dataFolder, "maps");
            if (Directory.Exists(mapsDir))
            {
                var names = Directory.GetFiles(mapsDir, "*.hsc")
                    .Select(p => Path.GetFileNameWithoutExtension(p))
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var n in names) mapPicker.Items.Add(n);
            }
            if (mapPicker.Items.Count == 0) mapPicker.Items.Add("intro5");
        }

        private void SelectMapInPicker(string mapName)
        {
            if (string.IsNullOrEmpty(mapName)) return;
            for (int i = 0; i < mapPicker.Items.Count; i++)
            {
                if (string.Equals(mapPicker.Items[i].ToString(), mapName, StringComparison.OrdinalIgnoreCase))
                {
                    mapPicker.SelectedIndex = i;
                    return;
                }
            }
            if (mapPicker.Items.Count > 0) mapPicker.SelectedIndex = 0;
        }

        private void LoadMapIntoViewport(string mapName)
        {
            if (string.IsNullOrEmpty(dataFolder) || string.IsNullOrEmpty(mapName)) return;
            string mapPath = Path.Combine(dataFolder, "maps", mapName + ".hsc");
            if (!File.Exists(mapPath))
            {
                previewTitleBanner.Text = "Map not found: " + mapPath;
                return;
            }

            try
            {
                var loadedMap = Map.Load(File.ReadAllBytes(mapPath));
                if (viewport != null)
                {
                    viewportHost.Controls.Remove(viewport);
                    viewport.Dispose();
                    viewport = null;
                }

                viewport = new GlTerrainControl(loadedMap, mapPath, dataFolder, null)
                {
                    Dock = DockStyle.Fill,
                    Fog = true,
                    CutscenePathPreview = cutscene,
                };
                viewportHost.Controls.Add(viewport);
                if (cutscene.Keyframes.Count > 0)
                    viewport.MoveOrbitToKeyframe(cutscene.Keyframes[0]);
                viewport.Changed();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not load 3D map '" + mapName + "': " + ex.Message, "Cutscene Editor");
            }
        }

        private void NewCutscene()
        {
            StopPlaybackAndFreeCam();
            string mapName = mapPicker.SelectedItem?.ToString() ?? "intro5";
            cutscene = new CutsceneFile { Map = mapName, Letterbox = true, Skippable = true };
            currentFilePath = null;
            if (viewport != null) viewport.CutscenePathPreview = cutscene;
            RefreshAllUi();
        }

        private void OpenCutsceneDialog()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Open Cutscene (.cut)",
                Filter = "Cutscene files (*.cut)|*.cut|All files (*.*)|*.*",
                InitialDirectory = EnsureCutscenesDir(),
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    LoadCutsceneFile(dlg.FileName);
            }
        }

        private void LoadCutsceneFile(string path)
        {
            StopPlaybackAndFreeCam();
            cutscene = CutsceneFile.Load(path);
            currentFilePath = path;
            SelectMapInPicker(cutscene.Map);
            LoadMapIntoViewport(cutscene.Map);
            RefreshAllUi();
        }

        private void SaveCutscene(bool saveAs)
        {
            if (saveAs || string.IsNullOrEmpty(currentFilePath))
            {
                using (var dlg = new SaveFileDialog
                {
                    Title = "Save Cutscene (.cut)",
                    Filter = "Cutscene files (*.cut)|*.cut",
                    InitialDirectory = EnsureCutscenesDir(),
                    FileName = string.IsNullOrEmpty(currentFilePath) ? "impossible_intro.cut" : Path.GetFileName(currentFilePath),
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    currentFilePath = dlg.FileName;
                }
            }

            try
            {
                cutscene.Save(currentFilePath);
                filePathLabel.Text = Path.GetFileName(currentFilePath) + " (saved)";
                previewTitleBanner.Text = "Saved cutscene to " + currentFilePath;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to save cutscene: " + ex.Message, "Save Error");
            }
        }

        private string EnsureCutscenesDir()
        {
            string dir = Path.Combine(dataFolder, "cutscenes");
            if (!string.IsNullOrEmpty(dataFolder) && !Directory.Exists(dir))
            {
                try { Directory.CreateDirectory(dir); } catch (Exception logEx) { AppLog.Warn(logEx); }
            }
            return Directory.Exists(dir) ? dir : dataFolder;
        }

        private void CaptureNewKeyframe()
        {
            if (viewport == null) return;
            float nextTime;
            if (chkCaptureAtScrub != null && chkCaptureAtScrub.Checked)
                nextTime = (float)Math.Round(scrubTime, 2);
            else
                nextTime = cutscene.Keyframes.Count == 0
                    ? 0f
                    : (float)Math.Round(cutscene.Keyframes[cutscene.Keyframes.Count - 1].Time + 2.0f, 2);
            var kf = viewport.CaptureCutsceneKeyframe(nextTime);
            cutscene.Keyframes.Add(kf);
            cutscene.SortByTime();
            RefreshAllUi();
            int idx = cutscene.Keyframes.IndexOf(kf);
            if (idx >= 0 && idx < kfList.Items.Count) kfList.Items[idx].Selected = true;
            viewport.Changed();
        }

        private void UpdateSelectedKeyframeFromCamera()
        {
            if (viewport == null || kfList.SelectedIndices.Count == 0) return;
            int idx = kfList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Keyframes.Count) return;
            var old = cutscene.Keyframes[idx];
            var cap = viewport.CaptureCutsceneKeyframe(old.Time);
            cap.Fov = old.Fov;
            cutscene.Keyframes[idx] = cap;
            RefreshAllUi();
            if (idx < kfList.Items.Count) kfList.Items[idx].Selected = true;
            viewport.Changed();
        }

        private void JumpCameraToSelectedKeyframe()
        {
            if (viewport == null || kfList.SelectedIndices.Count == 0) return;
            int idx = kfList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Keyframes.Count) return;
            StopPlaybackAndFreeCam();
            viewport.MoveOrbitToKeyframe(cutscene.Keyframes[idx]);
            viewport.CutsceneSelectedKeyframe = idx;
            viewport.Changed();
        }

        private void DeleteSelectedKeyframe()
        {
            if (kfList.SelectedIndices.Count == 0) return;
            int idx = kfList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Keyframes.Count) return;
            cutscene.Keyframes.RemoveAt(idx);
            RefreshAllUi();
            viewport?.Changed();
        }

        private void OnKfFieldChanged(object sender, EventArgs e)
        {
            if (updatingUi || kfList.SelectedIndices.Count == 0) return;
            int idx = kfList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Keyframes.Count) return;
            var k = cutscene.Keyframes[idx];
            k.Time = (float)numKfTime.Value;
            k.X = (float)numKfX.Value;
            k.Y = (float)numKfY.Value;
            k.Z = (float)numKfZ.Value;
            k.Pitch = (float)numKfPitch.Value;
            k.Yaw = (float)numKfYaw.Value;
            k.Roll = (float)numKfRoll.Value;
            k.Fov = (float)numKfFov.Value;
            k.Cut = chkKfCut.Checked;
            RefreshKeyframeListLabelsOnly();
            UpdateTimelineBounds();
            if (viewport != null)
            {
                if (viewport.CutsceneCameraOverride) ApplyScrubPreview(k.Time);
                else viewport.Changed();
            }
        }

        private void SyncKeyframeEditorsFromSelection()
        {
            int idx = kfList.SelectedIndices.Count > 0 ? kfList.SelectedIndices[0] : -1;
            if (viewport != null)
            {
                viewport.CutsceneSelectedKeyframe = idx;
                viewport.Changed();
            }
            if (idx < 0 || idx >= cutscene.Keyframes.Count) return;
            var k = cutscene.Keyframes[idx];
            updatingUi = true;
            try
            {
                SetNum(numKfTime, k.Time);
                SetNum(numKfX, k.X);
                SetNum(numKfY, k.Y);
                SetNum(numKfZ, k.Z);
                SetNum(numKfPitch, k.Pitch);
                SetNum(numKfYaw, k.Yaw);
                SetNum(numKfRoll, k.Roll);
                SetNum(numKfFov, k.Fov);
                chkKfCut.Checked = k.Cut;
            }
            finally { updatingUi = false; }
        }

        private void UpdateEventEditorLabels()
        {
            string kind = cmbEvKind.SelectedItem?.ToString() ?? "title";
            btnBrowseWav.Enabled = (kind == "sound");
            txtEvText.Enabled = (kind == "title" || kind == "subtitle" || kind == "sound");
            numEvVal.Enabled = (kind != "sound");
            if (kind == "flash") lblEvVal.Text = "Alpha (0..1):";
            else if (kind == "quake") lblEvVal.Text = "Strength:";
            else if (kind == "sound") lblEvVal.Text = "(n/a):";
            else lblEvVal.Text = "Duration (s):";
        }

        private void BrowseWavForEvent()
        {
            string soundsDir = Path.Combine(dataFolder, "sounds");
            using (var dlg = new OpenFileDialog
            {
                Title = "Select Sound (.wav)",
                Filter = "WAV Audio (*.wav)|*.wav|All files (*.*)|*.*",
                InitialDirectory = Directory.Exists(soundsDir) ? soundsDir : dataFolder,
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string rel = dlg.FileName;
                if (!string.IsNullOrEmpty(dataFolder) && rel.StartsWith(dataFolder, StringComparison.OrdinalIgnoreCase))
                    rel = rel.Substring(dataFolder.Length).TrimStart('\\', '/').Replace('\\', '/');
                txtEvText.Text = rel;
            }
        }

        private void AddOrUpdateEvent(bool updateSelected)
        {
            var ev = new CutsceneEvent
            {
                Time = (float)numEvTime.Value,
                Kind = cmbEvKind.SelectedItem?.ToString() ?? "title",
                Text = txtEvText.Text ?? "",
                Value = (float)numEvVal.Value,
            };

            if (updateSelected && evList.SelectedIndices.Count > 0)
            {
                int idx = evList.SelectedIndices[0];
                if (idx >= 0 && idx < cutscene.Events.Count)
                    cutscene.Events[idx] = ev;
            }
            else
            {
                cutscene.Events.Add(ev);
            }
            cutscene.SortByTime();
            RefreshAllUi();
        }

        private void DeleteSelectedEvent()
        {
            if (evList.SelectedIndices.Count == 0) return;
            int idx = evList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Events.Count) return;
            cutscene.Events.RemoveAt(idx);
            RefreshAllUi();
        }

        private void SyncEventEditorsFromSelection()
        {
            if (evList.SelectedIndices.Count == 0) return;
            int idx = evList.SelectedIndices[0];
            if (idx < 0 || idx >= cutscene.Events.Count) return;
            var ev = cutscene.Events[idx];
            updatingUi = true;
            try
            {
                SetNum(numEvTime, ev.Time);
                int ki = cmbEvKind.Items.IndexOf(ev.Kind.ToLowerInvariant());
                cmbEvKind.SelectedIndex = ki >= 0 ? ki : 0;
                txtEvText.Text = ev.Text ?? "";
                SetNum(numEvVal, ev.Value);
                UpdateEventEditorLabels();
            }
            finally { updatingUi = false; }
        }

        private void TogglePlay()
        {
            if (cutscene.Keyframes.Count == 0)
            {
                MessageBox.Show(this, "Capture at least 1 keyframe first!", "Cutscene Editor");
                return;
            }
            if (isPlaying)
            {
                isPlaying = false;
                playTimer.Stop();
                playPauseBtn.Text = "▶ Play Preview";
                return;
            }
            if (scrubTime >= cutscene.Duration - 0.05f) scrubTime = 0f;
            firedPreviewEvents.Clear();
            for (int i = 0; i < cutscene.Events.Count; i++)
                if (cutscene.Events[i].Time < scrubTime) firedPreviewEvents.Add(i);
            previewQuakeClock = 0f;
            previewQuakeElapsed = 0f;
            isPlaying = true;
            lastTickUtc = DateTime.UtcNow;
            playPauseBtn.Text = "⏸ Pause";
            playTimer.Start();
            ApplyScrubPreview(scrubTime);
        }

        private void StopPlaybackAndFreeCam()
        {
            isPlaying = false;
            playTimer?.Stop();
            previewQuakeClock = 0f;
            try { previewSound?.Stop(); } catch (Exception logEx) { AppLog.Warn(logEx); }
            if (playPauseBtn != null) playPauseBtn.Text = "▶ Play Preview";
            if (viewport != null)
            {
                viewport.CutsceneCameraOverride = false;
                viewport.CutsceneLetterboxAmount = 0f;
                viewport.CutsceneFlashAlpha = 0f;
                viewport.CutsceneFadeAlpha = 0f;
                viewport.Changed();
            }
            if (previewTitleBanner != null)
                previewTitleBanner.Text = "Free Camera Mode — Orbit/WASD+QE to frame shot, then '+ Capture Keyframe from Camera'";
        }

        private void OnPlayTick(object sender, EventArgs e)
        {
            if (!isPlaying) return;
            var now = DateTime.UtcNow;
            float dt = (float)(now - lastTickUtc).TotalSeconds;
            lastTickUtc = now;
            if (dt > 0.1f) dt = 0.016f;

            scrubTime += dt;
            if (previewQuakeClock > 0f)
            {
                previewQuakeElapsed += dt;
                previewQuakeClock = Math.Max(0f, previewQuakeClock - dt);
            }
            // Trigger one-shot preview sound & quake events
            for (int i = 0; i < cutscene.Events.Count; i++)
            {
                if (firedPreviewEvents.Contains(i) || cutscene.Events[i].Time > scrubTime) continue;
                firedPreviewEvents.Add(i);
                var ev = cutscene.Events[i];
                string kind = (ev.Kind ?? "").ToLowerInvariant();
                if (kind == "quake")
                {
                    previewQuakeAmp = Math.Max(previewQuakeAmp, ev.Value);
                    previewQuakeClock = 1.6f;
                    previewQuakeElapsed = 0f;
                }
                else if (kind == "sound" && !string.IsNullOrEmpty(ev.Text))
                {
                    PlayPreviewSound(ev.Text);
                }
            }

            if (scrubTime >= cutscene.Duration)
            {
                scrubTime = cutscene.Duration;
                ApplyScrubPreview(scrubTime);
                isPlaying = false;
                playTimer.Stop();
                playPauseBtn.Text = "▶ Play Preview";
                return;
            }
            ApplyScrubPreview(scrubTime);
        }

        private void PlayPreviewSound(string relPath)
        {
            try
            {
                string full = Path.Combine(dataFolder, relPath.Replace('/', '\\'));
                if (!File.Exists(full)) return;
                previewSound?.Stop();
                previewSound?.Dispose();
                previewSound = new System.Media.SoundPlayer(full);
                previewSound.Play();
            }
            catch (Exception logEx) { AppLog.Warn(logEx); }
        }

        private void ApplyScrubPreview(float t)
        {
            if (viewport == null) return;
            var pose = cutscene.SamplePose(t);
            var ov = cutscene.SampleOverlay(t);

            float qYaw = 0f, qRoll = 0f, qFov = 0f;
            if (isPlaying && previewQuakeClock > 0f)
            {
                float qt = previewQuakeElapsed;
                float decay = (float)Math.Exp(-2.0 * qt);
                qYaw = 2.0f * previewQuakeAmp * decay * (float)Math.Sin(24.0 * qt);
                qRoll = previewQuakeAmp * decay * (float)Math.Sin(12.0 * qt);
                qFov = previewQuakeAmp * decay * (float)Math.Sin(18.0 * qt);
            }

            viewport.CutsceneCameraOverride = true;
            viewport.CutsceneX = pose.X;
            viewport.CutsceneY = pose.Y;
            viewport.CutsceneZ = pose.Z;
            viewport.CutscenePitch = pose.Pitch;
            viewport.CutsceneYaw = pose.Yaw + qYaw;
            viewport.CutsceneRoll = pose.Roll + qRoll;
            viewport.CutsceneFov = pose.Fov + qFov;
            viewport.CutsceneLetterboxAmount = ov.Letterbox;
            viewport.CutsceneFlashAlpha = ov.Flash;
            viewport.CutsceneFadeAlpha = ov.FadeIn;
            viewport.Changed();

            updatingUi = true;
            try
            {
                int val = (int)Math.Round(t * 100f);
                timelineBar.Value = Math.Max(timelineBar.Minimum, Math.Min(timelineBar.Maximum, val));
            }
            finally { updatingUi = false; }

            timeLabel.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.00}s / {1:0.00}s", t, cutscene.Duration);
            cameraReadout.Text = string.Format(CultureInfo.InvariantCulture,
                "Pos ({0:0}, {1:0}, {2:0})  |  Rot ({3:0.0}, {4:0.0}, {5:0.0})  |  FOV {6:0}",
                pose.X, pose.Y, pose.Z, pose.Pitch, pose.Yaw, pose.Roll, pose.Fov);

            if (!string.IsNullOrEmpty(ov.Title) || !string.IsNullOrEmpty(ov.Subtitle))
                previewTitleBanner.Text = $"PREVIEW TEXT:  {ov.Title}   —   {ov.Subtitle}";
            else
                previewTitleBanner.Text = "Cutscene Camera Preview (press Stop / Free Cam to orbit again)";
        }

        private void RefreshAllUi()
        {
            updatingUi = true;
            try
            {
                letterboxCheck.Checked = cutscene.Letterbox;
                skippableCheck.Checked = cutscene.Skippable;
                filePathLabel.Text = string.IsNullOrEmpty(currentFilePath) ? "(unsaved)" : Path.GetFileName(currentFilePath);
                if (viewport != null) viewport.CutscenePathPreview = cutscene;

                kfList.BeginUpdate();
                kfList.Items.Clear();
                for (int i = 0; i < cutscene.Keyframes.Count; i++)
                {
                    var k = cutscene.Keyframes[i];
                    var item = new ListViewItem((i + 1) + (k.Cut ? " [C]" : ""));
                    item.SubItems.Add(k.Time.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                    item.SubItems.Add(string.Format(CultureInfo.InvariantCulture, "{0:0}, {1:0}, {2:0}", k.X, k.Y, k.Z));
                    item.SubItems.Add(string.Format(CultureInfo.InvariantCulture, "{0:0}, {1:0}, {2:0}", k.Pitch, k.Yaw, k.Roll));
                    item.SubItems.Add(k.Fov.ToString("0", CultureInfo.InvariantCulture));
                    kfList.Items.Add(item);
                }
                kfList.EndUpdate();

                evList.BeginUpdate();
                evList.Items.Clear();
                foreach (var ev in cutscene.Events)
                {
                    var item = new ListViewItem(ev.Time.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                    item.SubItems.Add(ev.Kind);
                    item.SubItems.Add(ev.Text ?? "");
                    item.SubItems.Add(ev.Value.ToString("0.##", CultureInfo.InvariantCulture));
                    evList.Items.Add(item);
                }
                evList.EndUpdate();

                UpdateTimelineBounds();
            }
            finally { updatingUi = false; }
        }

        private void RefreshKeyframeListLabelsOnly()
        {
            for (int i = 0; i < cutscene.Keyframes.Count && i < kfList.Items.Count; i++)
            {
                var k = cutscene.Keyframes[i];
                var item = kfList.Items[i];
                item.SubItems[0].Text = (i + 1) + (k.Cut ? " [C]" : "");
                item.SubItems[1].Text = k.Time.ToString("0.00", CultureInfo.InvariantCulture) + "s";
                item.SubItems[2].Text = string.Format(CultureInfo.InvariantCulture, "{0:0}, {1:0}, {2:0}", k.X, k.Y, k.Z);
                item.SubItems[3].Text = string.Format(CultureInfo.InvariantCulture, "{0:0}, {1:0}, {2:0}", k.Pitch, k.Yaw, k.Roll);
                item.SubItems[4].Text = k.Fov.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        private void UpdateTimelineBounds()
        {
            float dur = cutscene.Duration;
            int maxTicks = Math.Max(100, (int)Math.Ceiling(dur * 100f));
            timelineBar.Maximum = maxTicks;
            timelineBar.TickFrequency = Math.Max(25, maxTicks / 12);
            timeLabel.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.00}s / {1:0.00}s", scrubTime, dur);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool typing = (ActiveControl is TextBoxBase) || (ActiveControl is NumericUpDown);
            if (!typing && e.KeyCode == Keys.Space)
            {
                TogglePlay();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape && viewport != null && viewport.CutsceneCameraOverride)
            {
                StopPlaybackAndFreeCam();
                e.Handled = true;
            }
            else if (!typing && viewport != null && !viewport.CutsceneCameraOverride)
            {
                // WASD + Q/E camera nudging for fast shot framing
                double step = e.Shift ? 2.5 : 0.8;
                double rad = viewport.Heading * Math.PI / 180.0;
                bool moved = false;
                if (e.KeyCode == Keys.W) { viewport.CenterX -= Math.Cos(rad) * step; viewport.CenterY -= Math.Sin(rad) * step; moved = true; }
                else if (e.KeyCode == Keys.S) { viewport.CenterX += Math.Cos(rad) * step; viewport.CenterY += Math.Sin(rad) * step; moved = true; }
                else if (e.KeyCode == Keys.A) { viewport.CenterX += Math.Sin(rad) * step; viewport.CenterY -= Math.Cos(rad) * step; moved = true; }
                else if (e.KeyCode == Keys.D) { viewport.CenterX -= Math.Sin(rad) * step; viewport.CenterY += Math.Cos(rad) * step; moved = true; }
                else if (e.KeyCode == Keys.E) { viewport.Distance = Math.Max(40, viewport.Distance - step * 25); moved = true; }
                else if (e.KeyCode == Keys.Q) { viewport.Distance = Math.Min(1800, viewport.Distance + step * 25); moved = true; }
                if (moved) { viewport.Changed(); e.Handled = true; }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            playTimer?.Stop();
            playTimer?.Dispose();
            try { previewSound?.Stop(); previewSound?.Dispose(); } catch (Exception logEx) { AppLog.Warn(logEx); }
            viewport?.Dispose();
            base.OnFormClosed(e);
        }

        private static Button MakeBtn(string text, int width, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(48, 54, 66),
                ForeColor = Color.White,
                Margin = new Padding(3, 2, 3, 2),
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(78, 86, 102);
            b.Click += onClick;
            return b;
        }

        private static NumericUpDown MakeNum(decimal min, decimal max, int decimals, decimal inc, EventHandler changed)
        {
            var n = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Increment = inc,
                BackColor = Color.FromArgb(44, 49, 58),
                ForeColor = Color.White,
            };
            if (changed != null) n.ValueChanged += changed;
            return n;
        }

        private static void SetNum(NumericUpDown n, float val)
        {
            decimal d = (decimal)val;
            if (d < n.Minimum) d = n.Minimum;
            if (d > n.Maximum) d = n.Maximum;
            n.Value = d;
        }

        private static void AddPair(TableLayoutPanel grid, int row, int col, string label, Control ctrl)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.Gainsboro }, col, row);
            grid.Controls.Add(ctrl, col + 1, row);
        }
    }
}
