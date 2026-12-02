using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public sealed partial class GlTerrainWindow
    {
        private ScriptStudioDialog scriptStudioWindow;

        /// <summary>
        /// Opens the built-in Script Studio window (modeless) for inspecting, editing,
        /// decompiling, and compiling .scr scripts side-by-side with the 3D map editor.
        /// </summary>
        public void OpenScriptInspector()
        {
            OpenScriptStudio(null);
        }

        /// <summary>
        /// Opens or focuses the modeless Script Studio window, optionally selecting <paramref name="targetScript"/>.
        /// </summary>
        public void OpenScriptStudio(string targetScript = null)
        {
            if (scriptStudioWindow != null && !scriptStudioWindow.IsDisposed)
            {
                if (scriptStudioWindow.WindowState == FormWindowState.Minimized)
                    scriptStudioWindow.WindowState = FormWindowState.Normal;
                scriptStudioWindow.BringToFront();
                scriptStudioWindow.Activate();
                if (!string.IsNullOrEmpty(targetScript))
                    scriptStudioWindow.OpenOrSelectScript(targetScript);
                return;
            }

            scriptStudioWindow = new ScriptStudioDialog(inspectorAssets, Preview, draft => Preview.ApplyProperties(draft), targetScript);
            scriptStudioWindow.FormClosed += (s, e) => scriptStudioWindow = null;
            scriptStudioWindow.Show(this);
        }

        /// <summary>
        /// Opens the dedicated GUI Cutscene Editor (.cut) window with its own 3D camera viewport.
        /// </summary>
        public void OpenCutsceneEditor(string initialCutscenePath = null)
        {
            string dataDir = inspectorAssets?.Root ?? "";
            using (var dialog = new CutsceneEditorDialog(dataDir, null, initialCutscenePath))
            {
                dialog.ShowDialog(this);
            }
        }
    }
}
