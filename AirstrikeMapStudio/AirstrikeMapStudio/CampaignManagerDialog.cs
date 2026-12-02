using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Campaign &amp; Mission Manager for <c>data\maps\levels.txt</c> and optional <c>texts_v170.txt</c>
    /// story/briefing text. Supports reordering, adding, duplicating, deleting, auditing, and opening missions.
    /// </summary>
    public sealed class CampaignManagerDialog : Form
    {
        private readonly string dataFolder;
        private readonly string openMapPath;
        private readonly Action<string> onOpenMapRequested;
        private readonly MissionDocument document;
        private readonly List<string> blocks;

        private readonly ListBox missionList;
        private readonly TextBox txtName;
        private readonly TextBox txtId;
        private readonly TextBox txtMap;
        private readonly Label lblMapExists;
        private readonly TextBox txtMusic;
        private readonly TextBox txtTextures;
        private readonly TextBox txtHelic;
        private readonly CheckBox chkNight;
        private readonly Label lblStatus;
        private readonly TextBox txtBriefingEditor;
        private readonly string textsFilePath;
        private bool briefingDirty;

        private bool syncing;
        private bool campaignDirty;
        private int selectedIndex = -1;

        public bool SavedCampaign { get; private set; }

        public CampaignManagerDialog(string gameDataFolder, string currentMapPath, Action<string> openMapCallback = null)
        {
            dataFolder = gameDataFolder ?? "";
            openMapPath = currentMapPath ?? "";
            onOpenMapRequested = openMapCallback;

            string levelsPath = Path.Combine(dataFolder, "maps", "levels.txt");
            if (!File.Exists(levelsPath))
                throw new FileNotFoundException("Could not find maps\\levels.txt in the game data folder.", levelsPath);

            document = new MissionDocument(levelsPath);
            blocks = document.Entries.Select(e => e.Block).ToList();
            textsFilePath = Path.Combine(dataFolder, "texts_v170.txt");

            Text = "Campaign & Levels Manager — levels.txt";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(780, 560);
            ClientSize = new Size(860, 580);
            Font = EditorTheme.UiRegular;

            var mainTabs = new TabControl { Dock = DockStyle.Fill };
            var tabMissions = new TabPage("Campaign Missions (levels.txt)");
            var tabBriefings = new TabPage("Story & Briefings (texts_v170.txt)");
            mainTabs.TabPages.Add(tabMissions);
            mainTabs.TabPages.Add(tabBriefings);

            // ── Tab 1: Campaign Missions ────────────────────────────────
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 310,
                FixedPanel = FixedPanel.Panel1,
            };

            var leftTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(4, 4, 4, 2),
                WrapContents = false,
            };
            var btnUp = MakeSmallBtn("▲ Up", (s, e) => MoveMission(-1));
            var btnDown = MakeSmallBtn("▼ Down", (s, e) => MoveMission(1));
            var btnAdd = MakeSmallBtn("+ Add", (s, e) => AddMission());
            var btnDup = MakeSmallBtn("⧉ Clone", (s, e) => DuplicateMission());
            var btnDel = MakeSmallBtn("✕ Del", (s, e) => DeleteMission());
            leftTop.Controls.AddRange(new Control[] { btnUp, btnDown, btnAdd, btnDup, btnDel });

            missionList = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                Font = EditorTheme.UiRegular,
            };
            missionList.SelectedIndexChanged += (s, e) =>
            {
                if (syncing) return;
                CommitCurrentFieldsToBlock();
                LoadMissionFields(missionList.SelectedIndex);
            };
            missionList.DoubleClick += (s, e) => OpenSelectedMapInEditor();

            split.Panel1.Controls.Add(missionList);
            split.Panel1.Controls.Add(leftTop);

            // Right side: selected mission editor
            var rightPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), AutoScroll = true };
            int y = 12;

            AddRowLabel(rightPanel, "Mission Name (name):", y);
            txtName = new TextBox { Location = new Point(150, y - 3), Size = new Size(340, 24) };
            rightPanel.Controls.Add(txtName);
            y += 34;

            AddRowLabel(rightPanel, "Mission ID (id):", y);
            txtId = new TextBox { Location = new Point(150, y - 3), Size = new Size(200, 24) };
            rightPanel.Controls.Add(txtId);
            y += 34;

            AddRowLabel(rightPanel, "Map File (map):", y);
            txtMap = new TextBox { Location = new Point(150, y - 3), Size = new Size(220, 24) };
            var btnBrowseMap = new Button { Text = "Browse…", Location = new Point(376, y - 4), Size = new Size(74, 26) };
            btnBrowseMap.Click += (s, e) => BrowseRelativeFile("Airstrike maps (*.hsc)|*.hsc", Path.Combine(dataFolder, "maps"), txtMap);
            var btnUseOpen = new Button { Text = "Open Map", Location = new Point(454, y - 4), Size = new Size(76, 26) };
            btnUseOpen.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(openMapPath) || !File.Exists(openMapPath))
                {
                    MessageBox.Show(this, "Save the open map first so it has a file path.", "Use Open Map", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                txtMap.Text = MissionSettings.RelativePath(dataFolder, openMapPath);
                UpdateMapExistsBadge();
                CommitCurrentFieldsToBlock();
            };
            rightPanel.Controls.AddRange(new Control[] { txtMap, btnBrowseMap, btnUseOpen });
            y += 26;

            lblMapExists = new Label { Location = new Point(150, y), Size = new Size(380, 18), Font = EditorTheme.UiCaption };
            rightPanel.Controls.Add(lblMapExists);
            y += 24;

            AddRowLabel(rightPanel, "Music Track (music):", y);
            txtMusic = new TextBox { Location = new Point(150, y - 3), Size = new Size(260, 24) };
            var btnBrowseMusic = new Button { Text = "Browse…", Location = new Point(416, y - 4), Size = new Size(74, 26) };
            btnBrowseMusic.Click += (s, e) => BrowseRelativeFile("Music files (*.mo3;*.it;*.xm;*.ogg;*.wav)|*.mo3;*.it;*.xm;*.ogg;*.wav|All files (*.*)|*.*", Path.Combine(dataFolder, "music"), txtMusic);
            rightPanel.Controls.AddRange(new Control[] { txtMusic, btnBrowseMusic });
            y += 34;

            AddRowLabel(rightPanel, "Textures (textures):", y);
            txtTextures = new TextBox { Location = new Point(150, y - 3), Size = new Size(260, 24) };
            var btnBrowseTex = new Button { Text = "Folder…", Location = new Point(416, y - 4), Size = new Size(74, 26) };
            btnBrowseTex.Click += (s, e) =>
            {
                if (FolderPicker.ShowDialog(this, "Choose terrain texture folder", Path.Combine(dataFolder, "textures"), out string dir))
                {
                    txtTextures.Text = MissionSettings.RelativePath(dataFolder, dir);
                    CommitCurrentFieldsToBlock();
                }
            };
            rightPanel.Controls.AddRange(new Control[] { txtTextures, btnBrowseTex });
            y += 34;

            AddRowLabel(rightPanel, "Unlock Helicopter:", y);
            txtHelic = new TextBox { Location = new Point(150, y - 3), Size = new Size(80, 24) };
            var lblHelicHint = new Label
            {
                Text = "(optional enableHelic index, e.g. 4 or 7)",
                Location = new Point(238, y),
                AutoSize = true,
                Font = EditorTheme.UiCaption,
            };
            rightPanel.Controls.AddRange(new Control[] { txtHelic, lblHelicHint });
            y += 34;

            chkNight = new CheckBox { Text = "Night mission (adds 'night' flag)", Location = new Point(150, y), AutoSize = true };
            rightPanel.Controls.Add(chkNight);
            y += 38;

            var btnOpenInEditor = new Button
            {
                Text = "Open Selected Map in 3D Editor",
                Location = new Point(150, y),
                Size = new Size(210, 30),
                Enabled = onOpenMapRequested != null,
            };
            btnOpenInEditor.Click += (s, e) => OpenSelectedMapInEditor();

            var btnAudit = new Button
            {
                Text = "Audit Campaign…",
                Location = new Point(368, y),
                Size = new Size(134, 30),
            };
            btnAudit.Click += (s, e) => RunCampaignAudit();
            rightPanel.Controls.AddRange(new Control[] { btnOpenInEditor, btnAudit });

            EventHandler onFieldEdited = (s, e) =>
            {
                if (syncing) return;
                UpdateMapExistsBadge();
                CommitCurrentFieldsToBlock();
            };
            txtName.TextChanged += onFieldEdited;
            txtId.TextChanged += onFieldEdited;
            txtMap.TextChanged += onFieldEdited;
            txtMusic.TextChanged += onFieldEdited;
            txtTextures.TextChanged += onFieldEdited;
            txtHelic.TextChanged += onFieldEdited;
            chkNight.CheckedChanged += onFieldEdited;

            split.Panel2.Controls.Add(rightPanel);
            tabMissions.Controls.Add(split);

            // ── Tab 2: Story & Briefings (texts_v170.txt) ───────────────
            var briefPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
            var lblBriefInfo = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = EditorTheme.UiCaption,
                Text = File.Exists(textsFilePath)
                    ? $"Editing {textsFilePath} (story pages, overview, and briefing strings — saved with .bak backup)."
                    : $"texts_v170.txt not found in {dataFolder}. Launch OpenAirStrike once next to AirStrike3D.exe to extract it automatically.",
            };
            txtBriefingEditor = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = EditorTheme.MonoSmall,
                ReadOnly = !File.Exists(textsFilePath),
                Text = File.Exists(textsFilePath) ? File.ReadAllText(textsFilePath, Encoding.UTF8) : "",
            };
            txtBriefingEditor.TextChanged += (s, e) => { if (!syncing) briefingDirty = true; };

            briefPanel.Controls.Add(txtBriefingEditor);
            briefPanel.Controls.Add(lblBriefInfo);
            tabBriefings.Controls.Add(briefPanel);

            // ── Bottom Bar ──────────────────────────────────────────────
            var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(10, 8, 10, 8) };
            lblStatus = new Label
            {
                Location = new Point(12, 16),
                Size = new Size(470, 20),
                Font = EditorTheme.UiCaption,
                Text = $"{blocks.Count} missions loaded from maps\\levels.txt.",
            };
            var btnSave = new Button
            {
                Text = "Save Campaign",
                Font = EditorTheme.UiBold,
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                Location = new Point(604, 10),
                Size = new Size(140, 30),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) => SaveAll();

            var btnClose = new Button
            {
                Text = "Close",
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                Location = new Point(752, 10),
                Size = new Size(92, 30),
            };
            btnClose.Click += (s, e) => Close();

            bottomBar.Controls.AddRange(new Control[] { lblStatus, btnSave, btnClose });

            Controls.Add(mainTabs);
            Controls.Add(bottomBar);

            RefreshMissionList(SelectInitialMission());
            EditorTheme.ApplyToDialog(this);
        }

        private int SelectInitialMission()
        {
            if (blocks.Count == 0) return -1;
            if (!string.IsNullOrWhiteSpace(openMapPath))
            {
                try
                {
                    string fullOpen = Path.GetFullPath(openMapPath);
                    for (int i = 0; i < blocks.Count; i++)
                    {
                        string rel = MissionPreset.Quoted(blocks[i], "map");
                        if (!string.IsNullOrEmpty(rel) && string.Equals(MissionSettings.FullPath(dataFolder, rel), fullOpen, StringComparison.OrdinalIgnoreCase))
                            return i;
                    }
                }
                catch (Exception logEx) { AppLog.Warn(logEx); }
            }
            return 0;
        }

        private void RefreshMissionList(int indexToSelect)
        {
            syncing = true;
            try
            {
                missionList.BeginUpdate();
                missionList.Items.Clear();
                for (int i = 0; i < blocks.Count; i++)
                {
                    string name = MissionPreset.Quoted(blocks[i], "name");
                    string map = MissionPreset.Quoted(blocks[i], "map");
                    missionList.Items.Add($"#{i + 1}  {(string.IsNullOrWhiteSpace(name) ? "(unnamed)" : name)}  [{Path.GetFileName(map)}]");
                }
                missionList.EndUpdate();

                int clamped = Math.Max(0, Math.Min(blocks.Count - 1, indexToSelect));
                if (blocks.Count > 0)
                    missionList.SelectedIndex = clamped;
                else
                    selectedIndex = -1;
            }
            finally
            {
                syncing = false;
            }

            if (blocks.Count > 0)
                LoadMissionFields(missionList.SelectedIndex);
        }

        private void LoadMissionFields(int index)
        {
            selectedIndex = index;
            if (index < 0 || index >= blocks.Count) return;

            syncing = true;
            try
            {
                string b = blocks[index];
                txtName.Text = MissionPreset.Quoted(b, "name");
                txtId.Text = MissionPreset.Quoted(b, "id");
                txtMap.Text = MissionPreset.Quoted(b, "map");
                txtMusic.Text = MissionPreset.Quoted(b, "music");
                txtTextures.Text = MissionPreset.Quoted(b, "textures");

                var helicMatch = Regex.Match(b, @"(?m)^[ \t]*enableHelic[ \t]+([^\r\n/]+)");
                txtHelic.Text = helicMatch.Success ? helicMatch.Groups[1].Value.Trim() : "";
                chkNight.Checked = Regex.IsMatch(b, @"(?m)^[ \t]*night(?:\s|$)");
                UpdateMapExistsBadge();
            }
            finally
            {
                syncing = false;
            }
        }

        private void CommitCurrentFieldsToBlock()
        {
            if (selectedIndex < 0 || selectedIndex >= blocks.Count) return;

            string b = blocks[selectedIndex];
            b = MissionDocument.ReplaceField(b, "name", "\"" + txtName.Text.Trim().Replace("\"", "") + "\"");
            b = MissionDocument.ReplaceField(b, "id", "\"" + txtId.Text.Trim().Replace("\"", "") + "\"");
            b = MissionDocument.ReplaceField(b, "map", "\"" + txtMap.Text.Trim().Replace("\"", "") + "\"");

            string music = txtMusic.Text.Trim().Replace("\"", "");
            b = MissionDocument.ReplaceField(b, "music", string.IsNullOrEmpty(music) ? null : "\"" + music + "\"");

            string tex = txtTextures.Text.Trim().Replace("\"", "");
            b = MissionDocument.ReplaceField(b, "textures", string.IsNullOrEmpty(tex) ? null : "\"" + tex + "\"");

            string helic = txtHelic.Text.Trim();
            b = MissionDocument.ReplaceField(b, "enableHelic", string.IsNullOrEmpty(helic) ? null : helic);
            b = MissionDocument.ReplaceField(b, "night", chkNight.Checked ? "" : null);

            if (b != blocks[selectedIndex])
            {
                blocks[selectedIndex] = b;
                campaignDirty = true;
                syncing = true;
                try
                {
                    string name = MissionPreset.Quoted(b, "name");
                    string map = MissionPreset.Quoted(b, "map");
                    missionList.Items[selectedIndex] = $"#{selectedIndex + 1}  {(string.IsNullOrWhiteSpace(name) ? "(unnamed)" : name)}  [{Path.GetFileName(map)}]";
                }
                finally
                {
                    syncing = false;
                }
            }
        }

        private void MoveMission(int delta)
        {
            CommitCurrentFieldsToBlock();
            int next = selectedIndex + delta;
            if (selectedIndex < 0 || next < 0 || next >= blocks.Count) return;

            string item = blocks[selectedIndex];
            blocks.RemoveAt(selectedIndex);
            blocks.Insert(next, item);
            campaignDirty = true;
            RefreshMissionList(next);
            lblStatus.Text = $"Moved mission to slot #{next + 1}.";
        }

        private void AddMission()
        {
            CommitCurrentFieldsToBlock();
            int num = blocks.Count + 1;
            string mapRel = @"maps\level1.hsc";
            if (!string.IsNullOrWhiteSpace(openMapPath) && File.Exists(openMapPath))
            {
                try { mapRel = MissionSettings.RelativePath(dataFolder, openMapPath); }
                catch (Exception logEx) { AppLog.Warn(logEx); }
            }
            string block = MissionDocument.CreateDefaultBlock($"Mission {num}: Custom", $"mission{num}", mapRel);
            blocks.Add(block);
            campaignDirty = true;
            RefreshMissionList(blocks.Count - 1);
            lblStatus.Text = $"Added new mission #{blocks.Count}.";
        }

        private void DuplicateMission()
        {
            CommitCurrentFieldsToBlock();
            if (selectedIndex < 0 || selectedIndex >= blocks.Count) return;

            string copy = blocks[selectedIndex];
            string oldName = MissionPreset.Quoted(copy, "name");
            string oldId = MissionPreset.Quoted(copy, "id");
            copy = MissionDocument.ReplaceField(copy, "name", "\"" + oldName + " (Copy)\"");
            copy = MissionDocument.ReplaceField(copy, "id", "\"" + oldId + "_copy\"");

            int insertAt = selectedIndex + 1;
            blocks.Insert(insertAt, copy);
            campaignDirty = true;
            RefreshMissionList(insertAt);
            lblStatus.Text = $"Duplicated mission into slot #{insertAt + 1}.";
        }

        private void DeleteMission()
        {
            if (selectedIndex < 0 || selectedIndex >= blocks.Count) return;
            if (blocks.Count <= 1)
            {
                MessageBox.Show(this, "A campaign must have at least one mission.", "Delete Mission", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string name = MissionPreset.Quoted(blocks[selectedIndex], "name");
            if (MessageBox.Show(this, $"Remove mission #{selectedIndex + 1} ('{name}') from levels.txt?", "Delete Mission", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            blocks.RemoveAt(selectedIndex);
            campaignDirty = true;
            RefreshMissionList(Math.Min(selectedIndex, blocks.Count - 1));
            lblStatus.Text = $"Removed '{name}' from campaign ({blocks.Count} missions remaining).";
        }

        private void OpenSelectedMapInEditor()
        {
            if (onOpenMapRequested == null || selectedIndex < 0 || selectedIndex >= blocks.Count) return;
            CommitCurrentFieldsToBlock();
            string rel = MissionPreset.Quoted(blocks[selectedIndex], "map");
            try
            {
                string full = MissionSettings.FullPath(dataFolder, rel);
                if (!File.Exists(full))
                {
                    MessageBox.Show(this, "Map file does not exist:\n" + full, "Open Map", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                onOpenMapRequested(full);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Open Map", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// Audits every mission block for missing map files, missing texture folders, missing music tracks, and duplicate IDs.
        /// </summary>
        public static List<string> AuditCampaignBlocks(string dataRoot, IList<string> missionBlocks)
        {
            var issues = new List<string>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < missionBlocks.Count; i++)
            {
                string b = missionBlocks[i];
                string label = $"Mission #{i + 1} ({MissionPreset.Quoted(b, "name")})";
                string id = MissionPreset.Quoted(b, "id");
                string map = MissionPreset.Quoted(b, "map");
                string tex = MissionPreset.Quoted(b, "textures");
                string music = MissionPreset.Quoted(b, "music");

                if (string.IsNullOrWhiteSpace(id))
                    issues.Add($"{label}: missing 'id' field.");
                else if (!seenIds.Add(id))
                    issues.Add($"{label}: duplicate mission id '{id}'.");

                if (string.IsNullOrWhiteSpace(map))
                    issues.Add($"{label}: missing 'map' field.");
                else if (!string.IsNullOrWhiteSpace(dataRoot) && !File.Exists(Path.Combine(dataRoot, map)))
                    issues.Add($"{label}: map file not found -> {map}");

                if (!string.IsNullOrWhiteSpace(tex) && !string.IsNullOrWhiteSpace(dataRoot) && !Directory.Exists(Path.Combine(dataRoot, tex)))
                    issues.Add($"{label}: texture folder not found -> {tex}");

                if (!string.IsNullOrWhiteSpace(music) && !string.IsNullOrWhiteSpace(dataRoot) && !File.Exists(Path.Combine(dataRoot, music)))
                    issues.Add($"{label}: music file not found -> {music}");
            }
            return issues;
        }

        private void RunCampaignAudit()
        {
            CommitCurrentFieldsToBlock();
            var issues = AuditCampaignBlocks(dataFolder, blocks);
            if (issues.Count == 0)
            {
                MessageBox.Show(
                    this,
                    $"All {blocks.Count} missions passed audit! No missing maps, texture folders, music tracks, or duplicate IDs.",
                    "Campaign Audit — Clean",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                string msg = $"Found {issues.Count} issue(s) across {blocks.Count} missions:\n\n" + string.Join("\n", issues.Take(25));
                if (issues.Count > 25) msg += $"\n… and {issues.Count - 25} more.";
                MessageBox.Show(this, msg, "Campaign Audit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveAll()
        {
            try
            {
                CommitCurrentFieldsToBlock();
                string backup = document.SaveCampaign(blocks);
                bool savedAnything = backup != null;

                if (briefingDirty && File.Exists(textsFilePath))
                {
                    string briefBak = textsFilePath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(textsFilePath, briefBak, overwrite: true);
                    File.WriteAllText(textsFilePath, txtBriefingEditor.Text, new UTF8Encoding(false));
                    briefingDirty = false;
                    savedAnything = true;
                }

                campaignDirty = false;
                if (savedAnything)
                {
                    SavedCampaign = true;
                    lblStatus.Text = backup != null
                        ? $"Saved {blocks.Count} missions to levels.txt (backup created)."
                        : "Saved story/briefings to texts_v170.txt (backup created).";
                }
                else
                {
                    lblStatus.Text = "No changes to save.";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not save campaign:\n\n" + ex.Message, "Save Campaign", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateMapExistsBadge()
        {
            string rel = txtMap.Text.Trim();
            if (string.IsNullOrEmpty(rel))
            {
                lblMapExists.Text = "Enter or browse a .hsc map path.";
                lblMapExists.ForeColor = Color.FromArgb(148, 163, 184);
                return;
            }
            bool ok = File.Exists(Path.Combine(dataFolder, rel));
            lblMapExists.Text = ok ? "✓ Map file found in game data folder" : "✗ Map file not found at data\\" + rel;
            lblMapExists.ForeColor = ok ? Color.FromArgb(34, 197, 94) : Color.FromArgb(248, 113, 113);
        }

        private void BrowseRelativeFile(string filter, string initialDir, TextBox target)
        {
            using (var d = new OpenFileDialog
            {
                Filter = filter,
                InitialDirectory = Directory.Exists(initialDir) ? initialDir : dataFolder,
            })
            {
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    target.Text = MissionSettings.RelativePath(dataFolder, d.FileName);
                    UpdateMapExistsBadge();
                    CommitCurrentFieldsToBlock();
                }
            }
        }

        private static void AddRowLabel(Panel host, string text, int y)
        {
            host.Controls.Add(new Label { Text = text, Location = new Point(12, y), Size = new Size(134, 20) });
        }

        private static Button MakeSmallBtn(string text, EventHandler onClick)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 26, Margin = new Padding(2) };
            b.Click += onClick;
            return b;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CommitCurrentFieldsToBlock();
            if (campaignDirty || briefingDirty)
            {
                var r = MessageBox.Show(
                    this,
                    "You have unsaved campaign changes. Save before closing?",
                    "Unsaved Campaign Changes",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) { e.Cancel = true; return; }
                if (r == DialogResult.Yes) SaveAll();
            }
            base.OnFormClosing(e);
        }
    }
}
