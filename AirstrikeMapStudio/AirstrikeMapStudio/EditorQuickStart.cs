using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Describes one searchable action in the <see cref="CommandPaletteDialog"/> (Ctrl+P).
    /// </summary>
    public sealed class EditorCommandItem
    {
        public string Category { get; set; } = "";
        public string Title { get; set; } = "";
        public string Shortcut { get; set; } = "";
        public string Description { get; set; } = "";
        public Action Execute { get; set; }

        public EditorCommandItem(string category, string title, string shortcut, string description, Action execute)
        {
            Category = category ?? "";
            Title = title ?? "";
            Shortcut = shortcut ?? "";
            Description = description ?? "";
            Execute = execute;
        }
    }

    /// <summary>
    /// VS Code-style Command Palette (Ctrl+P): lets beginners and power users search every
    /// Map Studio action, tool, and shortcut in plain English and run it with Enter.
    /// </summary>
    public sealed class CommandPaletteDialog : Form
    {
        private readonly IList<EditorCommandItem> allCommands;
        private readonly TextBox txtSearch;
        private readonly ListView listCommands;
        private readonly Label lblDesc;

        public EditorCommandItem SelectedCommand { get; private set; }

        public CommandPaletteDialog(IList<EditorCommandItem> commands)
        {
            allCommands = commands ?? new List<EditorCommandItem>();

            Text = "Command Palette (Ctrl+P)";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(640, 440);
            Font = EditorTheme.UiRegular;

            var top = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 8, 10, 6) };
            txtSearch = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = EditorTheme.UiSubhead,
            };
            top.Controls.Add(txtSearch);

            listCommands = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Font = EditorTheme.UiRegular,
            };
            listCommands.Columns.Add("Category", 96);
            listCommands.Columns.Add("Command", 390);
            listCommands.Columns.Add("Shortcut", 120);

            lblDesc = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 32,
                Padding = new Padding(10, 6, 10, 4),
                Font = EditorTheme.UiCaption,
                Text = "Type to filter (e.g. 'fog', 'test', 'prefab', 'mirror', 'script', 'dark') — Enter to run, Esc to close.",
            };

            txtSearch.TextChanged += (s, e) => Populate();
            txtSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down)
                {
                    MoveSelection(1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Up)
                {
                    MoveSelection(-1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    CommitSelection();
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    e.Handled = true;
                }
            };

            listCommands.SelectedIndexChanged += (s, e) =>
            {
                if (listCommands.SelectedItems.Count > 0 && listCommands.SelectedItems[0].Tag is EditorCommandItem cmd)
                    lblDesc.Text = string.IsNullOrEmpty(cmd.Description) ? cmd.Title : cmd.Description;
            };
            listCommands.DoubleClick += (s, e) => CommitSelection();
            listCommands.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { CommitSelection(); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
            };

            Controls.Add(listCommands);
            Controls.Add(top);
            Controls.Add(lblDesc);

            Populate();
            EditorTheme.ApplyToDialog(this);
            Shown += (s, e) => txtSearch.Focus();
        }

        /// <summary>
        /// Filters <paramref name="commands"/> by whitespace-separated tokens matched against
        /// Category, Title, Description, and Shortcut, ranking Title prefix matches first.
        /// </summary>
        public static List<EditorCommandItem> FilterCommands(IList<EditorCommandItem> commands, string query)
        {
            if (commands == null || commands.Count == 0) return new List<EditorCommandItem>();
            string q = (query ?? "").Trim();
            if (q.Length == 0) return new List<EditorCommandItem>(commands);

            string[] terms = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var scored = new List<Tuple<int, EditorCommandItem>>();
            foreach (var c in commands)
            {
                string hay = (c.Category + " " + c.Title + " " + c.Description + " " + c.Shortcut);
                bool allMatch = true;
                for (int i = 0; i < terms.Length; i++)
                {
                    if (hay.IndexOf(terms[i], StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        allMatch = false;
                        break;
                    }
                }
                if (!allMatch) continue;

                int score = 0;
                if (c.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) score += 100;
                else if (c.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) score += 50;
                scored.Add(Tuple.Create(score, c));
            }

            return scored.OrderByDescending(t => t.Item1).Select(t => t.Item2).ToList();
        }

        private void Populate()
        {
            var filtered = FilterCommands(allCommands, txtSearch.Text);
            listCommands.BeginUpdate();
            listCommands.Items.Clear();
            foreach (var cmd in filtered)
            {
                var row = new ListViewItem(new[] { cmd.Category, cmd.Title, cmd.Shortcut }) { Tag = cmd };
                listCommands.Items.Add(row);
            }
            listCommands.EndUpdate();
            if (listCommands.Items.Count > 0)
            {
                listCommands.Items[0].Selected = true;
                listCommands.Items[0].Focused = true;
            }
        }

        private void MoveSelection(int delta)
        {
            if (listCommands.Items.Count == 0) return;
            int idx = listCommands.SelectedIndices.Count > 0 ? listCommands.SelectedIndices[0] : -1;
            int next = Math.Max(0, Math.Min(listCommands.Items.Count - 1, idx + delta));
            listCommands.Items[next].Selected = true;
            listCommands.Items[next].Focused = true;
            listCommands.EnsureVisible(next);
        }

        private void CommitSelection()
        {
            if (listCommands.SelectedItems.Count == 0) return;
            SelectedCommand = listCommands.SelectedItems[0].Tag as EditorCommandItem;
            if (SelectedCommand == null) return;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>
    /// Beginner-friendly Quick-Start Guide dialog (Help -> Quick-Start Guide...)
    /// presenting the 3-step workflow, essential controls, and 1-click starter actions.
    /// </summary>
    public sealed class QuickStartDialog : Form
    {
        public QuickStartDialog(
            Action onOpenMap,
            Action onNewMap,
            Action onOpenScriptStudio,
            Action onOpenLighting,
            Action onOpenPalette)
        {
            Text = "Welcome to AirStrike Map Studio — Quick-Start Guide";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(620, 440);
            Font = EditorTheme.UiRegular;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(16, 14, 16, 12),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblTitle = new Label
            {
                Text = "AirStrike 3D Map Studio — 3-Step Quick Start",
                Font = EditorTheme.UiHeading,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 8),
            };
            root.Controls.Add(lblTitle, 0, 0);

            var lblSteps = new Label
            {
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 12),
                Text =
                    "1. Open or Create a Map:  Open any vanilla .hsc mission (e.g. maps\\level1.hsc) or create a blank map.\r\n" +
                    "2. Place & Sculpt:  Use the right-hand Palette tab to place units, Terrain tab to sculpt hills, and ☀ Lighting to tune fog/sun/water.\r\n" +
                    "3. Playtest Instantly:  Press F6 to playtest from the start — or Shift+F6 to drop straight in at your current camera spot!",
            };
            root.Controls.Add(lblSteps, 0, 1);

            var btnRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 12),
            };
            AddActionCard(btnRow, "Open Map (.hsc)…", () => { Close(); onOpenMap?.Invoke(); });
            AddActionCard(btnRow, "New Blank Map…", () => { Close(); onNewMap?.Invoke(); });
            AddActionCard(btnRow, "☀ Lighting & Water…", () => { Close(); onOpenLighting?.Invoke(); });
            AddActionCard(btnRow, "Script Studio (.scr)", () => { Close(); onOpenScriptStudio?.Invoke(); });
            AddActionCard(btnRow, "Command Palette (Ctrl+P)", () => { Close(); onOpenPalette?.Invoke(); });
            root.Controls.Add(btnRow, 0, 2);

            var grpKeys = new GroupBox
            {
                Text = "Essential Controls Cheat Sheet",
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 6, 10, 6),
            };
            var lblKeys = new Label
            {
                Dock = DockStyle.Fill,
                Font = EditorTheme.MonoSmall,
                Text =
                    "Left-Drag (empty): Orbit camera        Right-Drag: Pan map\r\n" +
                    "Mouse Wheel:       Zoom in / out       Home:       Reset camera\r\n" +
                    "Left-Click unit:   Select & 3D Gizmo   Ctrl+Z/Y:   Named Undo / Redo\r\n" +
                    "F6 / Shift+F6:     Test Mission / Test Right Here at Camera\r\n" +
                    "F8 / F9:           Corridor Scroll Preview / Toggle Inspector\r\n" +
                    "Ctrl+P / F1:       Command Palette (search any tool) / Full Help",
            };
            grpKeys.Controls.Add(lblKeys);
            root.Controls.Add(grpKeys, 0, 3);

            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Margin = new Padding(0, 10, 0, 0),
            };
            var btnClose = new Button { Text = "Start Editing", AutoSize = true, Padding = new Padding(14, 4, 14, 4), DialogResult = DialogResult.OK };
            bottom.Controls.Add(btnClose);
            root.Controls.Add(bottom, 0, 4);

            Controls.Add(root);
            AcceptButton = btnClose;
            CancelButton = btnClose;
            EditorTheme.ApplyToDialog(this);
        }

        private static void AddActionCard(FlowLayoutPanel panel, string label, Action onClick)
        {
            var b = new Button
            {
                Text = label,
                AutoSize = true,
                Padding = new Padding(8, 5, 8, 5),
                Margin = new Padding(0, 0, 6, 6),
            };
            b.Click += (s, e) => onClick();
            panel.Controls.Add(b);
        }
    }
}
