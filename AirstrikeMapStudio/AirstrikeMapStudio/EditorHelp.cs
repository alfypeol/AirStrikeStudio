using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// The F1 Help &amp; Shortcuts hub and About dialog.
    /// </summary>
    public static class EditorHelp
    {
        private sealed class ShortcutEntry
        {
            public string Category;
            public string Keys;
            public string Action;
        }

        private static readonly ShortcutEntry[] Shortcuts =
        {
            // File & Document
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+N", Action = "Create a new map with environment preset" },
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+O", Action = "Open an existing .hsc map file" },
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+S", Action = "Save current map (creates .bak backup on first overwrite)" },
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+Shift+S", Action = "Save map as a new .hsc file" },
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+Z", Action = "Undo last map / terrain / tile / route edit" },
            new ShortcutEntry { Category = "File & Document", Keys = "Ctrl+Y / Ctrl+Shift+Z", Action = "Redo undone edit" },

            // Camera & Navigation
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Left-Drag", Action = "Orbit 3D camera around center point" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Right-Drag", Action = "Pan 3D camera across terrain" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Mouse Wheel", Action = "Zoom camera in / out" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "W / A / S / D", Action = "Pan camera (hold Shift for fast pan)" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Q / E", Action = "Rotate camera heading left / right (Shift = 15°)" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Home", Action = "Reset camera to default 45° mission view" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Ctrl+Shift+F", Action = "Focus & frame currently selected object(s)" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "Ctrl+1 .. Ctrl+5", Action = "Save current camera view to bookmark slot 1–5" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "1 .. 5", Action = "Jump camera to saved bookmark slot 1–5" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "F8", Action = "Toggle Corridor Scroll Preview (real 42 u/s engine scroll speed)" },
            new ShortcutEntry { Category = "Camera & Navigation", Keys = "F9", Action = "Toggle right Inspector panel (full-width 3D viewport)" },

            // Selection & Objects
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Ctrl+F", Action = "Quick Find / Filter placed objects (type, script, drop, route, OOB)" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Click / Ctrl+Click", Action = "Select object / toggle multi-selection group membership" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Alt+Click", Action = "Pick between overlapping objects at cursor" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Arrow Keys", Action = "Nudge selected object(s) by 1 tile (Shift = 5 tiles)" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Ctrl+D", Action = "Duplicate selected object(s) and arm click-to-place" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Ctrl+Shift+D", Action = "Instant clone selected object(s) at +2, +2 offset" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Ctrl+T", Action = "Numeric translate / move selected object(s) to coordinates" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Ctrl+Alt+H / Ctrl+Alt+V", Action = "Mirror selected object(s), facing & Bézier routes horizontally / vertically" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "R  or  [ / ]", Action = "Rotate pending placement preview by 30° steps" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Delete", Action = "Delete selected object(s) or active waypoint" },
            new ShortcutEntry { Category = "Selection & Objects", Keys = "Esc / Right-Click Tap", Action = "Cancel active tool/placement or deselect" },

            // Routes & Waypoints
            new ShortcutEntry { Category = "Routes & Waypoints", Keys = "Ctrl+Shift+C", Action = "Copy selected object's waypoint route" },
            new ShortcutEntry { Category = "Routes & Waypoints", Keys = "Ctrl+Shift+V", Action = "Paste copied route onto selected object" },
            new ShortcutEntry { Category = "Routes & Waypoints", Keys = "Ctrl+Shift+R", Action = "Rotate selected route(s) around pivot" },
            new ShortcutEntry { Category = "Routes & Waypoints", Keys = "Shift+Drag Handle", Action = "Mirror opposite Bézier handle while dragging" },

            // Testing & Tools
            new ShortcutEntry { Category = "Testing & Tools", Keys = "F4", Action = "Open Mission Settings (levels.txt environment & slot assignment)" },
            new ShortcutEntry { Category = "Testing & Tools", Keys = "F5", Action = "Run Check Map (structural, asset, script & mission validation)" },
            new ShortcutEntry { Category = "Testing & Tools", Keys = "F6", Action = "Test Mission in-game (OpenAirStrike teleport, god mode & pause-to-exit)" },
            new ShortcutEntry { Category = "Testing & Tools", Keys = "F7", Action = "Headless Map Verification (OpenAirStrike runtime audit)" },
            new ShortcutEntry { Category = "Testing & Tools", Keys = "Ctrl+Shift+E / Ctrl+Alt+S", Action = "Open Script Studio (.scr decompiler, C compiler & assembler)" },
            new ShortcutEntry { Category = "Testing & Tools", Keys = "F1", Action = "Open this Help & Keyboard Shortcuts reference" },

            // Script Studio IDE
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "F5 / Ctrl+S", Action = "Compile C-Source (or Assemble ASM) and save .scr" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "F7", Action = "Check syntax without saving (highlights error line in red)" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "F12 / Alt+Left", Action = "Go to Definition (routine, var, API, entity .scr) / Navigate Back" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Ctrl+Space", Action = "Trigger Engine Built-in autocomplete popup (101 functions)" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Ctrl+F / Ctrl+H / Ctrl+G", Action = "Find / Find & Replace / Go to Line" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Ctrl+/  •  Ctrl+D", Action = "Toggle line comment  •  Duplicate line" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Alt+Up / Alt+Down", Action = "Move current line up / down" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Ctrl+B  •  Alt+Z", Action = "Toggle Script Explorer sidebar  •  Toggle word wrap" },
            new ShortcutEntry { Category = "Script Studio IDE", Keys = "Ctrl+ / Ctrl- / Ctrl+0", Action = "Zoom editor font in / out / reset" },
        };

        public const string Guide = @"AIRSTRIKE MAP STUDIO v1.7.0 — 3D WORKSPACE GUIDE

GETTING STARTED
• Open a .hsc map or create a new map with an environment preset (File -> New / Open).
• Mission Settings (F4) manages levels.txt mission slot assignment, fog, lighting, water, and textures separately from map saving.
• Auto-recovery saves an unsaved recovery copy every 60 seconds; overwriting an existing map creates a .bak backup.

3D VIEWPORT, GIZMO & ENCOUNTER GUIDE
• Only one editing mode is active at a time. Active mode buttons highlight in color matching the bottom status badge (Esc cancels back to Select).
• 3D Transform Gizmo: Red arrow = X move, Green arrow = Y move, Cyan/Gold ring = 30° facing rotation, Center diamond = planar move.
• Floating Pickups & Aircraft: Helicopters, planes, and floating pickups (items.obj scripts setting self.f5[2] = 100) render at world Z 100 with a cyan vertical ground drop-line when selected so tile alignment stays clear.
• Quick Find (Ctrl+F): Search placed objects by type, script override, drop item, #index, or X,Y position. Filter by Has Route, Has Script Override, Has Drop Item, or Outside Map Grid, and click Select All Matches for instant bulk editing.
• 3D Encounter & Corridor Guide (View -> Show Encounter & Corridor Guide):
  - Cyan rails (Z = 100): Player helicopter playable horizontal corridor (center ± 237 world units).
  - Soft amber band: Approximate in-game camera view window around your current CenterY.
  - Green line (+1000 ahead of mapPos): Exact engine spawn-activation horizon.
  - Red line (-64 behind mapPos): Behind-camera despawn edge.
  - Orange dashed line + tether: When an enemy is selected, shows where the player helicopter will be when that enemy activates.

OBJECTS & GROUPS
• Click to select; Ctrl+Click toggles multi-select; Alt+Click picks between overlapping objects; Box Select drags a marquee rectangle.
• Arrow keys nudge selected objects by 1 tile (Shift = 5 tiles).
• Align / Space, Rotate Group, Shared Settings, Clone +2,+2 (Ctrl+Shift+D), and Replace Object all support multi-object selections.";

        private const string RoutesAndTerrainGuide = @"ROUTES & BÉZIER WAYPOINTS
• Switch to the Routes tab and enable Edit route to drag waypoints and curve handles directly in 3D.
• Show routes for: Active object, Selected group, or All objects.
• Handle A (arrival) is cyan; Handle B (departure) is coral pink. Handles move independently by default — hold Shift while dragging to mirror both handles.
• Click ground: +WP lets you append waypoints directly by clicking the terrain.
• Route Tools & Transform: Reverse direction, Smooth Bézier curve, Rotate route (Ctrl+Shift+R), Copy/Paste route (Ctrl+Shift+C / V), Bulk-set wait times, and Export/Import Waypoints CSV.
• Move waypoints controls whether moving an object translates its route along with it.

TERRAIN SCULPTING & HEIGHTMAPS
• Switch to the Terrain tab and toggle Sculpt terrain (amber pill).
• Tools: Raise / Lower, Level / Flatten (sample start height or fixed 0–255 target), Smooth, Noise / Roughen, and 2-click Ramp / Slope.
• Level Presets quickly set flatten targets (Water Level, Lowland 64, Mid-Plains 128, Highland 192, Min 0, Max 255).
• Heightmap PNG/BMP Export & Import (Terrain -> Heightmap ▾ or Assets & export): Export the 8-bit elevation grid to edit in Photoshop/GIMP, then re-import without disturbing any ground tiles, roads, objects, or routes (full Ctrl+Z undo supported).

TILES & ROADS
• Switch to the Tiles & roads tab and toggle Paint tiles (violet pill).
• Paint ground/road tiles with rotation and erase support; tile-only edits use a fast terrain rebuild that keeps all 3D scenery loaded.
• Each mouse stroke commits as a single Ctrl+Z undo step; press Esc mid-stroke to cancel.";

        private const string TestingAndScriptsGuide = @"TESTING & VALIDATION
• Check Map (F5): Runs non-destructive structural, asset, script (.scr), drop-table, waypoint, and levels.txt cross-reference checks. Double-click any finding to jump the camera straight to that object or waypoint.
• Test Mission (F6): Temporarily assigns the saved map to a mission slot in levels.txt and launches your game EXE (remembered per data folder).
  - With OpenAirStrike (as3d_game.exe): launches directly into the mission (--test-mission) with full music, real Pause Screen on Esc (Quit exits straight back to Map Studio), optional God Mode (--god), and Start-Grid Teleport (--start-grid X,Y) to jump straight to any boss or encounter!
  - Use Restore previous assignment in Test Mission when finished testing.
• Headless Verification (F7): Runs OpenAirStrike's headless runtime audit in the background to catch runtime script/entity issues without leaving the editor.

SCRIPT STUDIO IDE (Ctrl+Shift+E / Ctrl+Alt+S)
• Browse all .scr scripts in the loaded data folder (★ = used on current map, [WP] = uses waypoint functions).
• Decompiles RCSL bytecode into readable C-like source and compiles back to standard AirStrike 3D / Sequel / OpenAirStrike .scr binaries (with automatic .bak backup on first save).
• Live API Hint Bar: Moving the caret onto or inside any of the 101 engine built-ins displays its signature with the active parameter highlighted, compatibility badge ([AS3D] vs [Sequel]), and description.
• Error Highlighting: Syntax errors on Check (F7) or Compile (F5) jump directly to the failing line and highlight both the line and gutter in red.
• Routine / Label Navigator: Jump between routines in C-Source mode or labels/.entry roles in Assembly mode; tracks the routine containing your caret.
• F12 Go to Definition resolves local routines, script variables, Engine API docs, and quoted entity names (opening that entity's .scr script); Alt+Left navigates back.";

        public static void Show(IWin32Window owner)
        {
            bool dark = (owner is GlTerrainWindow w && w.DarkModeEnabled);

            Color bgForm = dark ? Color.FromArgb(24, 30, 41) : SystemColors.Control;
            Color bgSurface = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252);
            Color bgInput = dark ? Color.FromArgb(15, 23, 42) : SystemColors.Window;
            Color fgPrimary = dark ? Color.FromArgb(226, 232, 240) : SystemColors.ControlText;
            Color fgMuted = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);

            using (var form = new Form
            {
                Text = "AirStrike Map Studio v1.7.0 — Help & Keyboard Shortcuts",
                Width = 860,
                Height = 680,
                MinimumSize = new Size(640, 460),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = bgForm,
                ForeColor = fgPrimary,
            })
            {
                var header = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 56,
                    BackColor = Color.FromArgb(28, 35, 48),
                    Padding = new Padding(14, 8, 14, 8),
                };
                header.Controls.Add(new Label
                {
                    Text = "AirStrike Map Studio — Help & Keyboard Shortcuts",
                    Font = EditorTheme.Font("Segoe UI", 12f, FontStyle.Bold),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(14, 8),
                });
                header.Controls.Add(new Label
                {
                    Text = "v1.7.0  •  Searchable hotkeys, 3D workspace guide, terrain/route workflows, and Script Studio IDE reference",
                    Font = EditorTheme.Font("Segoe UI", 8.5f),
                    ForeColor = Color.FromArgb(170, 195, 230),
                    AutoSize = true,
                    Location = new Point(15, 32),
                });

                var tabs = new TabControl { Dock = DockStyle.Fill, Font = EditorTheme.UiRegular };
                tabs.TabPages.Add(BuildShortcutsTab(bgForm, bgInput, fgPrimary, fgMuted, dark));
                tabs.TabPages.Add(BuildGuideTab("3D Workspace", Guide, bgForm, bgInput, fgPrimary));
                tabs.TabPages.Add(BuildGuideTab("Routes, Terrain & Tiles", RoutesAndTerrainGuide, bgForm, bgInput, fgPrimary));
                tabs.TabPages.Add(BuildGuideTab("Testing & Script Studio", TestingAndScriptsGuide, bgForm, bgInput, fgPrimary));

                var footer = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 44,
                    BackColor = bgSurface,
                    Padding = new Padding(10, 6, 10, 6),
                };
                var aboutBtn = new Button
                {
                    Text = "About…",
                    Width = 84,
                    Height = 30,
                    Dock = DockStyle.Left,
                };
                aboutBtn.Click += (s, e) => ShowAbout(form);

                var closeBtn = new Button
                {
                    Text = "Close (Esc)",
                    Width = 96,
                    Height = 30,
                    Dock = DockStyle.Right,
                    DialogResult = DialogResult.Cancel,
                };
                if (dark)
                {
                    foreach (var b in new[] { aboutBtn, closeBtn })
                    {
                        b.FlatStyle = FlatStyle.Flat;
                        b.BackColor = Color.FromArgb(51, 65, 85);
                        b.ForeColor = fgPrimary;
                        b.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
                    }
                }
                footer.Controls.Add(aboutBtn);
                footer.Controls.Add(closeBtn);

                form.Controls.Add(tabs);
                form.Controls.Add(header);
                form.Controls.Add(footer);
                form.CancelButton = closeBtn;
                form.ShowDialog(owner);
            }
        }

        private static TabPage BuildShortcutsTab(Color bgForm, Color bgInput, Color fgPrimary, Color fgMuted, bool dark)
        {
            var tab = new TabPage("Keyboard Shortcuts") { BackColor = bgForm, ForeColor = fgPrimary, Padding = new Padding(8) };

            var filterBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 34,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = bgForm,
                Padding = new Padding(0, 2, 0, 4),
            };
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var searchBox = new TextBox { Dock = DockStyle.Fill, BackColor = bgInput, ForeColor = fgPrimary, Font = EditorTheme.UiRegular };
            var catCombo = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = bgInput,
                ForeColor = fgPrimary,
                Font = EditorTheme.UiRegular,
            };
            catCombo.Items.Add("All categories");
            foreach (string cat in Shortcuts.Select(s => s.Category).Distinct())
                catCombo.Items.Add(cat);
            catCombo.SelectedIndex = 0;

            var countLbl = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = fgMuted, Padding = new Padding(6, 4, 0, 0) };

            filterBar.Controls.Add(new Label { Text = "Search:", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = fgPrimary, Padding = new Padding(0, 4, 4, 0) }, 0, 0);
            filterBar.Controls.Add(searchBox, 1, 0);
            filterBar.Controls.Add(catCombo, 2, 0);
            filterBar.Controls.Add(countLbl, 3, 0);

            var list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = !dark,
                BackColor = bgInput,
                ForeColor = fgPrimary,
                Font = EditorTheme.UiRegular,
            };
            list.Columns.Add("Category", 155);
            list.Columns.Add("Shortcut", 180);
            list.Columns.Add("Action", 460);

            Action refresh = () =>
            {
                string q = searchBox.Text.Trim();
                string cat = catCombo.SelectedItem as string ?? "All categories";
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    foreach (var s in Shortcuts)
                    {
                        if (cat != "All categories" && s.Category != cat) continue;
                        if (q.Length > 0
                            && s.Keys.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && s.Action.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && s.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        var row = new ListViewItem(s.Category);
                        row.SubItems.Add(s.Keys);
                        row.SubItems.Add(s.Action);
                        list.Items.Add(row);
                    }
                }
                finally
                {
                    list.EndUpdate();
                }
                countLbl.Text = list.Items.Count + " / " + Shortcuts.Length;
            };

            searchBox.TextChanged += (s, e) => refresh();
            catCombo.SelectedIndexChanged += (s, e) => refresh();
            refresh();

            tab.Controls.Add(list);
            tab.Controls.Add(filterBar);
            return tab;
        }

        private static TabPage BuildGuideTab(string title, string text, Color bgForm, Color bgInput, Color fgPrimary)
        {
            var tab = new TabPage(title) { BackColor = bgForm, ForeColor = fgPrimary, Padding = new Padding(8) };
            var box = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = bgInput,
                ForeColor = fgPrimary,
                Font = EditorTheme.Font("Segoe UI", 9.75f),
                Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n"),
            };
            tab.Controls.Add(box);
            return tab;
        }

        public static void ShowAbout(IWin32Window owner)
        {
            using (var form = new Form
            {
                Text = "About AirStrike Map Studio",
                Width = 590,
                Height = 520,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(245, 247, 250),
            })
            {
                var titlePanel = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 85,
                    BackColor = Color.FromArgb(28, 35, 48),
                };
                var appTitle = new Label
                {
                    Text = "AirStrike 3D Map Studio & Script Editor",
                    Font = EditorTheme.Font("Segoe UI", 13f, FontStyle.Bold),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(18, 16),
                };
                var appVersion = new Label
                {
                    Text = "Version 1.7.0 — Dual-Engine Edition (x86)",
                    Font = EditorTheme.Font("Segoe UI", 9.5f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(170, 195, 230),
                    AutoSize = true,
                    Location = new Point(20, 46),
                };
                titlePanel.Controls.Add(appTitle);
                titlePanel.Controls.Add(appVersion);

                var bottomPanel = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 52,
                    BackColor = Color.FromArgb(235, 238, 242),
                };
                var btnClose = new Button
                {
                    Text = "Close",
                    Width = 90,
                    Height = 32,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    Location = new Point(form.ClientSize.Width - 105, 10),
                    DialogResult = DialogResult.OK,
                };
                var btnGithub = new Button
                {
                    Text = "Open GitHub Repo",
                    Width = 145,
                    Height = 32,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                    Location = new Point(15, 10),
                };
                btnGithub.Click += (s, e) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/alfypeol/AirStrikeStudio") { UseShellExecute = true }); } catch (Exception logEx) { AppLog.Warn(logEx); }
                };
                bottomPanel.Controls.Add(btnClose);
                bottomPanel.Controls.Add(btnGithub);

                var content = new RichTextBox
                {
                    Dock = DockStyle.Fill,
                    ReadOnly = true,
                    BorderStyle = BorderStyle.None,
                    BackColor = Color.FromArgb(250, 252, 255),
                    Font = EditorTheme.Font("Segoe UI", 9.25f),
                    Padding = new Padding(12),
                    Text =
@"Created by alfypeol under the MIT License.

Dual-Engine 3D level editor, real-time terrain sculptor, Bézier flight route authoring suite, and RCSL bytecode script decompiler/compiler for classic helicopter combat games.

─────────────────────────────────────────────────────────────
ACKNOWLEDGEMENTS & CREDITS

• OpenAirStrike (https://github.com/propaint/openairstrike)
  Created by @propaint.
  A modern, from-scratch C++17 OpenGL engine reimplementation of AirStrike 3D.
  Powers Map Studio's instant headless map integrity verification (F7)
  and direct CLI test runner with teleport & pause-to-exit (F6).
  Web demo: https://propaint.github.io/openairstrike/

• DivoGames
  Original creators of the classic arcade helicopter combat trilogy:
  - AirStrike 3D (2002)
  - AirStrike II (2003)
  - AirStrike II: Gulf Thunder (2004)
"
                };

                form.Controls.Add(content);
                form.Controls.Add(bottomPanel);
                form.Controls.Add(titlePanel);
                form.AcceptButton = btnClose;
                form.CancelButton = btnClose;
                form.ShowDialog(owner);
            }
        }
    }

    /// <summary>
    /// One field shared across the <see cref="GlTerrainWindow"/> partials:
    /// the F5 "Check map" callback, wired by
    /// <see cref="GlTerrainWindow.ConnectMapChecks"/>.
    /// </summary>
    public sealed partial class GlTerrainWindow
    {
        System.Action runMapChecks;
    }
}
