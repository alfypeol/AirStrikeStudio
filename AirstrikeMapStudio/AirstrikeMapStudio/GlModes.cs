using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public enum EditingMode
    {
        Select,
        Move,
        Route,
        Box,
        Terrain,
        Tiles,
    }

    public sealed partial class GlTerrainControl
    {
        private EditingMode editingMode;

        public event EventHandler EditingModeChanged;

        public EditingMode ActiveEditingMode => editingMode;

        public bool MoveMode       { get => editingMode == EditingMode.Move;    set => ToggleMode(EditingMode.Move,    value); }
        public bool EditRoute      { get => editingMode == EditingMode.Route;   set => ToggleMode(EditingMode.Route,   value); }
        public bool BoxSelectMode  { get => editingMode == EditingMode.Box;     set => ToggleMode(EditingMode.Box,     value); }
        public bool TerrainMode    { get => editingMode == EditingMode.Terrain; set => ToggleMode(EditingMode.Terrain, value); }
        public bool TileMode       { get => editingMode == EditingMode.Tiles;   set => ToggleMode(EditingMode.Tiles,   value); }

        private void ToggleMode(EditingMode mode, bool active)
        {
            if (active) SetEditingMode(mode);
            else if (editingMode == mode) SetEditingMode(EditingMode.Select);
        }

        /// <summary>Cancel any active mode and return to selection.</summary>
        public void CancelEditingAction() => SetEditingMode(EditingMode.Select);

        /// <summary>
        /// Switches to <paramref name="mode"/>. Discards any in-progress
        /// stroke (sculpt, tile, route-drag, object-drag) without committing.
        /// </summary>
        public void SetEditingMode(EditingMode mode)
        {
            if (!Enum.IsDefined(typeof(EditingMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));

            boxDragging = false;
            EndTileStroke(false);
            EndSculpt(false);
            EndRouteDrag(false);
            EndObjectDrag(false);
            dragging = false;
            Capture = false;

            editingMode = mode;
            CancelPlacement();

            if (mode == EditingMode.Route) ShowRoute = true;

            EditingModeChanged?.Invoke(this, EventArgs.Empty);
            Changed();
        }

        /// <summary>
        /// One-line instructions for the status bar describing the current
        /// mode and its primary control.
        /// </summary>
        public string EditingInstructions
        {
            get
            {
                string action =
                    PlacementPending
                        ? "Place object — click ground"
                        : editingMode == EditingMode.Move
                            ? "Move objects — drag selected object"
                        : editingMode == EditingMode.Route
                            ? "Edit route — drag waypoint / handle"
                        : editingMode == EditingMode.Box
                            ? "Box select — drag rectangle; Ctrl toggles"
                        : editingMode == EditingMode.Terrain
                            ? "Sculpt terrain — drag brush; release applies"
                        : editingMode == EditingMode.Tiles
                            ? (EraseTile ? "Erase tiles — drag brush" : "Paint tiles — drag brush")
                        : "Select — click object; drag to orbit";

                return action
                     + " • Right-drag: pan • Wheel: zoom"
                     + (editingMode != EditingMode.Select || PlacementPending ? " • Esc: cancel / select" : "");
            }
        }
    }

    public sealed partial class GlTerrainWindow
    {
        private readonly Dictionary<EditingMode, CheckBox> editingChecks = new Dictionary<EditingMode, CheckBox>();
        private bool syncingEditingChecks;

        /// <summary>
        /// Wires a checkbox to an editing mode. The guard prevents an infinite
        /// loop when <see cref="GlTerrainControl.EditingModeChanged"/> sets
        /// the checkbox states.
        /// </summary>
        private void RegisterEditingCheck(CheckBox check, EditingMode mode)
        {
            editingChecks[mode] = check;

            check.Appearance = Appearance.Button;
            check.FlatStyle = FlatStyle.Flat;
            check.AutoSize = true;
            check.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            check.Padding = new Padding(6, 1, 6, 1);
            check.Margin = new Padding(3, 2, 3, 2);
            check.Cursor = Cursors.Hand;
            StyleEditingModeCheck(check, mode, check.Checked);

            check.CheckedChanged += (s, e) =>
            {
                StyleEditingModeCheck(check, mode, check.Checked);
                if (syncingEditingChecks) return;
                if (check.Checked) Preview.SetEditingMode(mode);
                else if (Preview.ActiveEditingMode == mode) Preview.SetEditingMode(EditingMode.Select);
            };

            Preview.EditingModeChanged += (s, e) =>
            {
                syncingEditingChecks = true;
                try
                {
                    foreach (var item in editingChecks)
                    {
                        bool active = Preview.ActiveEditingMode == item.Key;
                        item.Value.Checked = active;
                        StyleEditingModeCheck(item.Value, item.Key, active);
                    }
                }
                finally { syncingEditingChecks = false; }
            };
        }

        internal void RefreshEditingModeToggles()
        {
            foreach (var kv in editingChecks)
                StyleEditingModeCheck(kv.Value, kv.Key, kv.Value.Checked);
        }

        private void StyleEditingModeCheck(CheckBox check, EditingMode mode, bool active)
        {
            if (check == null || check.IsDisposed) return;

            if (!active)
            {
                check.Font = EditorTheme.UiRegular;
                check.BackColor = DarkModeEnabled
                    ? System.Drawing.Color.FromArgb(51, 65, 85)
                    : System.Drawing.Color.FromArgb(241, 245, 249);
                check.ForeColor = DarkModeEnabled
                    ? System.Drawing.Color.FromArgb(226, 232, 240)
                    : System.Drawing.SystemColors.ControlText;
                check.FlatAppearance.BorderColor = DarkModeEnabled
                    ? System.Drawing.Color.FromArgb(71, 85, 105)
                    : System.Drawing.Color.FromArgb(180, 190, 204);
                check.FlatAppearance.BorderSize = 1;
                return;
            }

            check.Font = EditorTheme.UiBold;
            check.FlatAppearance.BorderSize = 1;

            switch (mode)
            {
                case EditingMode.Terrain:
                    check.BackColor = DarkModeEnabled ? System.Drawing.Color.FromArgb(180, 83, 9) : System.Drawing.Color.FromArgb(254, 243, 199);
                    check.ForeColor = DarkModeEnabled ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(146, 64, 14);
                    check.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(217, 119, 6);
                    break;
                case EditingMode.Tiles:
                    check.BackColor = DarkModeEnabled ? System.Drawing.Color.FromArgb(109, 40, 217) : System.Drawing.Color.FromArgb(243, 232, 255);
                    check.ForeColor = DarkModeEnabled ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(107, 33, 168);
                    check.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(147, 51, 234);
                    break;
                case EditingMode.Route:
                    check.BackColor = DarkModeEnabled ? System.Drawing.Color.FromArgb(3, 105, 161) : System.Drawing.Color.FromArgb(224, 242, 254);
                    check.ForeColor = DarkModeEnabled ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(3, 105, 161);
                    check.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(2, 132, 199);
                    break;
                case EditingMode.Box:
                    check.BackColor = DarkModeEnabled ? System.Drawing.Color.FromArgb(185, 28, 28) : System.Drawing.Color.FromArgb(254, 226, 226);
                    check.ForeColor = DarkModeEnabled ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(153, 27, 27);
                    check.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(220, 38, 38);
                    break;
                case EditingMode.Move:
                default:
                    check.BackColor = DarkModeEnabled ? System.Drawing.Color.FromArgb(161, 98, 7) : System.Drawing.Color.FromArgb(254, 249, 195);
                    check.ForeColor = DarkModeEnabled ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(133, 77, 14);
                    check.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(202, 138, 4);
                    break;
            }
        }

        /// <summary>
        /// True if the focused control is a text, numeric, dropdown, or
        /// property editor (which retain their own Escape behavior).
        /// </summary>
        private bool ValueEditorHasFocus()
        {
            Control focused = ActiveControl;
            while (focused != null)
            {
                Control child = null;
                foreach (Control candidate in focused.Controls)
                {
                    if (candidate.ContainsFocus) { child = candidate; break; }
                }
                if (child == null) break;
                focused = child;
            }

            for (Control at = focused; at != null && at != this; at = at.Parent)
            {
                if (at is TextBoxBase || at is NumericUpDown || at is PropertyGrid || at is ComboBox)
                    return true;
            }
            return false;
        }

        private bool HandleEditingEscape()
        {
            if (ValueEditorHasFocus()) return false;
            if (Preview.PlacementPending)
            {
                Preview.CancelPlacement();
            }
            else if (Preview.SelectedIndex >= 0 || Preview.SelectedObjects.Length > 0)
            {
                Preview.SetObjectSelection(new int[0]);
            }
            else
            {
                Preview.CancelEditingAction();
            }
            Preview.Focus();
            return true;
        }
    }
}