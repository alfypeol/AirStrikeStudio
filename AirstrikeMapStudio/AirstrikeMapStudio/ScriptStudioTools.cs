using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    public sealed class ScriptTemplateItem
    {
        public string Title { get; set; }
        public string SuggestedFileName { get; set; }
        public string Description { get; set; }
        public string SourceCode { get; set; }
        public override string ToString() => Title;
    }

    public sealed class ScriptDiagnosticItem
    {
        public string Severity { get; set; } // "Error" or "Warning"
        public int Line { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Built-in starter templates and static/compiler diagnostics for Script Studio v1.6.0.
    /// All templates use genuine AirStrike 3D / OpenAirStrike builtins and compile directly to RCSL bytecode.
    /// </summary>
    public static class ScriptStudioTools
    {
        public static readonly ScriptTemplateItem[] Templates =
        {
            new ScriptTemplateItem
            {
                Title = "Ground Turret / Tank (Burst Fire)",
                SuggestedFileName = "custom_turret.scr",
                Description = "Basic ground enemy that waits, fires a 3-round burst using a for-loop + consts, and repeats.",
                SourceCode =
@"// AirStrike 3D Script Template — Ground Turret / Tank
slots 20;
entry init = r0;
entry main = r1;
globals self;
functions sleep, Shoot;

const BURST_COUNT = 3;
const SHOT_DELAY  = 0.25;
const COOLDOWN    = 2.0;

var float v16 = 0;

routine r0 /* init */ {
    v16 = 0;
    return;
}

routine r1 /* main */ {
    while (1) {
        for (v16 = 0; v16 < BURST_COUNT; v16++) {
            Shoot(self, 0, 1);
            pushf(SHOT_DELAY);
            latent sleep();
        }
        pushf(COOLDOWN);
        latent sleep();
    }
    return;
}
"
            },
            new ScriptTemplateItem
            {
                Title = "Attack Helicopter / Patrol Craft",
                SuggestedFileName = "custom_heli.scr",
                Description = "Flying enemy that patrols with yaw turns and fires periodic bursts.",
                SourceCode =
@"// AirStrike 3D Script Template — Attack Helicopter
slots 20;
entry init = r0;
entry main = r1;
globals self;
functions sleep, rotatez, Shoot;

const TURN_STEP = 15;
const FIRE_WAIT = 1.5;

var float v16 = 0;

routine r0 /* init */ {
    v16 = 0;
    return;
}

routine r1 /* main */ {
    while (1) {
        rotatez(TURN_STEP);
        Shoot(self, 0, 1);
        v16++;
        pushf(FIRE_WAIT);
        latent sleep();
    }
    return;
}
"
            },
            new ScriptTemplateItem
            {
                Title = "Multi-Phase Boss (const + switch/case)",
                SuggestedFileName = "custom_boss.scr",
                Description = "3-phase boss state machine showcasing v1.6.0 const + switch/case/default + for-loop syntax.",
                SourceCode =
@"// AirStrike 3D Script Template — Multi-Phase Boss
slots 24;
entry init = r0;
entry main = r1;
entry damaged = r2;
globals self;
functions sleep, Shoot, rotatez;

const PHASE_PATROL = 0;
const PHASE_VOLLEY = 1;
const PHASE_RAGE   = 2;

var float v16 = 0; // current phase
var float v17 = 0; // hit counter
var float v18 = 0; // loop counter

routine r0 /* init */ {
    v16 = PHASE_PATROL;
    v17 = 0;
    return;
}

routine r1 /* main */ {
    while (1) {
        switch (v16) {
            case PHASE_PATROL:
                rotatez(10);
                Shoot(self, 0, 1);
                pushf(1.2);
                latent sleep();
                break;

            case PHASE_VOLLEY:
                for (v18 = 0; v18 < 4; v18++) {
                    Shoot(self, 0, 1);
                    pushf(0.2);
                    latent sleep();
                }
                pushf(1.0);
                latent sleep();
                break;

            case PHASE_RAGE:
            default:
                for (v18 = 0; v18 < 6; v18++) {
                    rotatez(20);
                    Shoot(self, 0, 1);
                    pushf(0.15);
                    latent sleep();
                }
                break;
        }
    }
    return;
}

routine r2 /* damaged */ {
    v17++;
    if (v17 >= 20) {
        v16 = PHASE_RAGE;
    } else if (v17 >= 10) {
        v16 = PHASE_VOLLEY;
    }
    return;
}
"
            },
            new ScriptTemplateItem
            {
                Title = "Destructible Prop / Explosive Barrel",
                SuggestedFileName = "custom_barrel.scr",
                Description = "Simple prop that tracks damage hits and removes itself cleanly when destroyed.",
                SourceCode =
@"// AirStrike 3D Script Template — Destructible Prop
slots 16;
entry init = r0;
entry damaged = r1;
globals self;
functions remove;

const MAX_HITS = 3;

var float v16 = 0;

routine r0 /* init */ {
    v16 = 0;
    return;
}

routine r1 /* damaged */ {
    v16++;
    if (v16 >= MAX_HITS) {
        remove(self);
    }
    return;
}
"
            }
        };

        private static readonly Regex LineErrorRegex = new Regex(@"Line\s+(\d+)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Verified AirStrike 3D / OpenAirStrike entity struct field descriptions (<c>self.f0</c>–<c>self.f52</c>).
        /// </summary>
        public static readonly Dictionary<string, string> EntityFieldDocs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "f0",  "self_ptr (pointer) — Internal engine back-pointer to this entity struct." },
            { "f1",  "age (float) — Seconds since spawn; incremented by frametime every unpaused tick." },
            { "f2",  "class (float) — Entity category: 1=player, 2=enemy, 4=projectile, 5=civilian (sequels)." },
            { "f3",  "flags (bitmask) — Behavior flags: 1=ONGROUND, 2=ONGROUND_NORMAL, 4=ONWATER, 16=NODRAW, 32=NOVIEWSTATE, 256=NONTARGET, 4096=PRECISE_COL." },
            { "f4",  "dead (float) — Non-zero (1.0) when dead/destroyed. Blocks further damage while non-zero." },
            { "f5",  "origin.x / origin (vec3 f5–f7) — World Position [X, Y, Z]. Modified by move*()." },
            { "f6",  "origin.y (float) — World Position Y component (corridor scroll axis)." },
            { "f7",  "origin.z (float) — World Position Z component (altitude)." },
            { "f8",  "attach_offset.x / attach_offset (vec3 f8–f10) — Local offset [X, Y, Z] of attached child in parent's axes." },
            { "f9",  "attach_offset.y (float) — Local Y offset from parent attachment socket." },
            { "f10", "attach_offset.z (float) — Local Z offset from parent attachment socket." },
            { "f11", "prev_origin.x / prev_origin (vec3 f11–f13) — Previous frame's world position." },
            { "f12", "prev_origin.y (float) — Previous frame's world Y position." },
            { "f13", "prev_origin.z (float) — Previous frame's world Z position." },
            { "f14", "angles.pitch / angles (vec3 f14–f16) — Euler Orientation [Pitch, Roll, Yaw] in degrees (f14[2]=180 faces South)." },
            { "f15", "angles.roll (float) — Roll angle in degrees." },
            { "f16", "angles.yaw (float) — Yaw heading in degrees (180 faces South toward player)." },
            { "f17", "velocity.x / velocity (vec3 f17–f19) — Velocity vector [Vx, Vy, Vz] in units/sec (applied via move(self.f17))." },
            { "f18", "velocity.y (float) — Velocity Y component." },
            { "f19", "velocity.z (float) — Velocity Z component." },
            { "f20", "scratch.x / scratch (vec3 f20–f22) — Free 3-float vector slot for script state / temporary vectors." },
            { "f21", "scratch.y (float) — Free scratch float Y." },
            { "f22", "scratch.z (float) — Free scratch float Z." },
            { "f23", "wp_speed (float) — Travel speed along waypoint path used by MoveToNextWP / lMoveToNextWP (units/sec)." },
            { "f24", "wp_turn_rate (float) — Turn rate in degrees/sec used by RotateTo* and RotateToNextWP." },
            { "f25", "wp_bank (float) — Banking factor during waypoint turns (bank = turn * wp_bank / 4.8)." },
            { "f28", "color.r / color (vec4 f28–f31) — RGBA render tint multiplier [R, G, B, A] (defaults to 1.0)." },
            { "f29", "color.g (float) — Green render tint multiplier." },
            { "f30", "color.b (float) — Blue render tint multiplier." },
            { "f31", "color.a (float) — Alpha opacity multiplier." },
            { "f32", "scale (float) — Uniform 3D model scale override (0.0 = default scale)." },
            { "f33", "frame (float) — Model animation frame index." },
            { "f34", "health (float) — Hit Points (HP). Subtracted by the engine before entry damaged runs." },
            { "f35", "damage (float) — Base damage dealt by this entity (used by touched handlers and Lightning)." },
            { "f36", "score (float) — Score points awarded when this entity is destroyed." },
            { "f37", "wp_wait (float) — Wait delay of the most recently reached waypoint (written by MoveToNextWP)." },
            { "f38", "render_type (int) — Internal renderer state block start." },
            { "f44", "axis (mat3 f44–f52) — 3x3 orientation rotation matrix (written by ClearAxis / AnglesToAxis)." },
        };

        /// <summary>
        /// Looks up a human-readable hint for an entity struct field token like <c>f34</c> or <c>self.f5</c>.
        /// </summary>
        public static string LookupEntityFieldHint(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            string key = token.Trim();
            int dot = key.LastIndexOf('.');
            if (dot >= 0 && dot + 1 < key.Length)
                key = key.Substring(dot + 1);
            return EntityFieldDocs.TryGetValue(key, out string doc) ? $"Entity Field {key}: {doc}" : null;
        }

        private static readonly Lazy<Dictionary<string, Tuple<int, string>>> BuiltinArityMap =
            new Lazy<Dictionary<string, Tuple<int, string>>>(BuildBuiltinArityMap);

        private static Dictionary<string, Tuple<int, string>> BuildBuiltinArityMap()
        {
            var map = new Dictionary<string, Tuple<int, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in EngineBuiltinCatalog.All)
            {
                int arity = ParseSignatureArity(b.Signature);
                if (arity >= 0)
                    map[b.Name] = Tuple.Create(arity, b.Signature);
            }
            return map;
        }

        public static int ParseSignatureArity(string signature)
        {
            if (string.IsNullOrWhiteSpace(signature)) return -1;
            int lp = signature.IndexOf('(');
            int rp = signature.LastIndexOf(')');
            if (lp < 0 || rp <= lp) return -1;
            string inner = signature.Substring(lp + 1, rp - lp - 1).Trim();
            if (inner.Length == 0) return 0;
            return inner.Split(',').Length;
        }

        private static int CountCallArguments(string line, int openParenIndex)
        {
            int depth = 0;
            bool inStr = false;
            int commas = 0;
            bool sawNonWs = false;
            for (int i = openParenIndex + 1; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"' && (i == 0 || line[i - 1] != '\\')) { inStr = !inStr; sawNonWs = true; continue; }
                if (inStr) continue;
                if (c == '(' || c == '[') { depth++; sawNonWs = true; continue; }
                if (c == ')' || c == ']')
                {
                    if (depth == 0)
                        return sawNonWs ? commas + 1 : 0;
                    depth--;
                    continue;
                }
                if (c == ',' && depth == 0) { commas++; continue; }
                if (!char.IsWhiteSpace(c)) sawNonWs = true;
            }
            return -1; // multi-line or unclosed call
        }

        /// <summary>
        /// Runs the native RCSL compiler, OpenAirStrike opcode/arity checks, and optional
        /// vanilla AirStrike 3D strict-compatibility checks against <paramref name="sourceText"/>.
        /// </summary>
        public static List<ScriptDiagnosticItem> AnalyzeSource(string sourceText, bool strictAs3d)
        {
            var items = new List<ScriptDiagnosticItem>();
            if (string.IsNullOrWhiteSpace(sourceText))
            {
                items.Add(new ScriptDiagnosticItem { Severity = "Error", Line = 1, Message = "Script source is empty." });
                return items;
            }

            try
            {
                var compiled = ScrFile.CompileSource(sourceText);
                byte[] built = compiled.Build();
                if (built.Length < 56)
                    items.Add(new ScriptDiagnosticItem { Severity = "Warning", Line = 1, Message = "Compiled bytecode is unusually small." });

                // Verify opcodes against OpenAirStrike's valid VM range (0x00..0x1E in script_internal.h)
                for (int i = 0; i < compiled.Code.Count; i++)
                {
                    int op = compiled.Code[i].Item1 & 0xFF;
                    if (op > 0x1E)
                    {
                        items.Add(new ScriptDiagnosticItem
                        {
                            Severity = "Error",
                            Line = 1,
                            Message = $"Instruction #{i} emitted unsupported VM opcode 0x{op:X2} (OpenAirStrike supports 0x00..0x1E).",
                        });
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                int line = 1;
                var m = LineErrorRegex.Match(ex.Message ?? "");
                if (m.Success) int.TryParse(m.Groups[1].Value, out line);
                items.Add(new ScriptDiagnosticItem
                {
                    Severity = "Error",
                    Line = Math.Max(1, line),
                    Message = ex.Message ?? "Unknown compiler error.",
                });
            }

            string[] lines = sourceText.Replace("\r\n", "\n").Split('\n');
            var sequelBuiltins = strictAs3d
                ? new HashSet<string>(EngineBuiltinCatalog.All.Where(b => b.IsSequelOnly).Select(b => b.Name), StringComparer.OrdinalIgnoreCase)
                : null;
            var arities = BuiltinArityMap.Value;

            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                int comment = ln.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) ln = ln.Substring(0, comment);

                foreach (Match call in Regex.Matches(ln, @"\b([A-Za-z_][A-Za-z0-9_]*)\s*\("))
                {
                    string fn = call.Groups[1].Value;
                    if (sequelBuiltins != null && sequelBuiltins.Contains(fn))
                    {
                        items.Add(new ScriptDiagnosticItem
                        {
                            Severity = "Warning",
                            Line = i + 1,
                            Message = $"'{fn}()' is a Sequel/OpenAirStrike builtin and will crash vanilla AirStrike 3D (2002).",
                        });
                    }

                    // Check builtin argument count against OpenAirStrike's builtins_meta.cpp signatures
                    if (arities.TryGetValue(fn, out var meta))
                    {
                        int openParen = call.Index + call.Length - 1;
                        int actualArgs = CountCallArguments(ln, openParen);
                        if (actualArgs >= 0 && actualArgs != meta.Item1)
                        {
                            // Allow latent sleep(dur) sugar (0 or 1 arg)
                            if (fn.Equals("sleep", StringComparison.OrdinalIgnoreCase) && actualArgs == 1)
                                continue;
                            items.Add(new ScriptDiagnosticItem
                            {
                                Severity = "Warning",
                                Line = i + 1,
                                Message = $"'{fn}' expects {meta.Item1} arg(s) in OpenAirStrike, got {actualArgs}. Signature: {meta.Item2}",
                            });
                        }
                    }
                }
            }

            return items;
        }

        /// <summary>
        /// Batch-decompiles every <c>.scr</c> file under <paramref name="scriptsRoot"/> into readable <c>.c</c> files
        /// inside <paramref name="outputRoot"/>, preserving subfolder structure.
        /// </summary>
        public static Tuple<int, int> BatchExportScriptsToC(string scriptsRoot, string outputRoot)
        {
            if (string.IsNullOrWhiteSpace(scriptsRoot) || !Directory.Exists(scriptsRoot))
                throw new DirectoryNotFoundException("Scripts directory not found: " + scriptsRoot);

            Directory.CreateDirectory(outputRoot);
            var files = Directory.GetFiles(scriptsRoot, "*.scr", SearchOption.AllDirectories);
            int exported = 0, failed = 0;
            var enc = new System.Text.UTF8Encoding(false);

            foreach (string full in files)
            {
                try
                {
                    string rel = full.Length > scriptsRoot.Length
                        ? full.Substring(scriptsRoot.Length).TrimStart('\\', '/')
                        : Path.GetFileName(full);
                    string outPath = Path.Combine(outputRoot, Path.ChangeExtension(rel, ".c"));
                    string dir = Path.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    var scr = ScrFile.Parse(File.ReadAllBytes(full));
                    File.WriteAllText(outPath, scr.DecompileToSource(), enc);
                    exported++;
                }
                catch (Exception ex)
                {
                    AppLog.Warn(ex);
                    failed++;
                }
            }
            return Tuple.Create(exported, failed);
        }

        /// <summary>
        /// Cleanly auto-indents C-like AirStrike 3D script source (<c>{ ... }</c> blocks,
        /// <c>if/else</c>, <c>for</c>, <c>while</c>, and <c>switch/case/default</c> labels)
        /// using 4-space indentation while ignoring braces inside strings and comments.
        /// </summary>
        public static string FormatScriptSource(string source)
        {
            if (string.IsNullOrEmpty(source)) return source ?? "";
            string[] lines = source.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            var result = new List<string>(lines.Length);
            int indent = 0;
            bool inBlockComment = false;

            for (int li = 0; li < lines.Length; li++)
            {
                string trimmed = lines[li].Trim();
                if (trimmed.Length == 0)
                {
                    result.Add("");
                    continue;
                }

                // Dedent closing brace lines before emitting
                int leadingCloses = 0;
                if (!inBlockComment)
                {
                    for (int k = 0; k < trimmed.Length && trimmed[k] == '}'; k++)
                        leadingCloses++;
                }

                bool isCaseLabel = !inBlockComment &&
                    (Regex.IsMatch(trimmed, @"^case\b.*:\s*(//.*)?$") || Regex.IsMatch(trimmed, @"^default\s*:\s*(//.*)?$"));

                int lineIndent = Math.Max(0, indent - leadingCloses - (isCaseLabel ? 1 : 0));
                result.Add(new string(' ', lineIndent * 4) + trimmed);

                // Scan braces outside strings and comments to compute next line's indent
                bool inStr = false;
                for (int i = 0; i < trimmed.Length; i++)
                {
                    char c = trimmed[i];
                    char next = i + 1 < trimmed.Length ? trimmed[i + 1] : '\0';

                    if (inBlockComment)
                    {
                        if (c == '*' && next == '/') { inBlockComment = false; i++; }
                        continue;
                    }
                    if (!inStr && c == '/' && next == '/') break;
                    if (!inStr && c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                    if (c == '"' && (i == 0 || trimmed[i - 1] != '\\')) { inStr = !inStr; continue; }
                    if (inStr) continue;

                    if (c == '{') indent++;
                    else if (c == '}') indent = Math.Max(0, indent - 1);
                }
            }

            return string.Join("\r\n", result);
        }

        /// <summary>
        /// Finds all object definitions in <paramref name="assets"/> and placed units in <paramref name="openMap"/>
        /// that reference <paramref name="scriptRelPath"/>.
        /// </summary>
        public static Tuple<List<string>, List<Tuple<int, string, int, int>>> FindScriptReferences(Assets assets, Map openMap, string scriptRelPath)
        {
            var matchingDefs = new List<string>();
            var placedHits = new List<Tuple<int, string, int, int>>();
            if (string.IsNullOrWhiteSpace(scriptRelPath))
                return Tuple.Create(matchingDefs, placedHits);

            string normTarget = NormalizeScriptPath(scriptRelPath);
            var defSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (assets != null && assets.Definitions != null)
            {
                foreach (var kv in assets.Definitions)
                {
                    string defScript = kv.Value?.Script;
                    if (string.IsNullOrWhiteSpace(defScript)) continue;
                    string normDef = NormalizeScriptPath(defScript);
                    if (normDef.Equals(normTarget, StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileName(normDef).Equals(Path.GetFileName(normTarget), StringComparison.OrdinalIgnoreCase)
                           && normTarget.IndexOf('\\') < 0)
                    {
                        matchingDefs.Add(kv.Key);
                        defSet.Add(kv.Key);
                    }
                }
            }

            matchingDefs.Sort(StringComparer.OrdinalIgnoreCase);

            if (openMap != null && openMap.Objects != null && defSet.Count > 0)
            {
                for (int i = 0; i < openMap.Objects.Count; i++)
                {
                    var obj = openMap.Objects[i];
                    string typeName = (obj.Type >= 0 && obj.Type < openMap.Types.Count) ? openMap.Types[obj.Type] : "";
                    if (defSet.Contains(typeName))
                        placedHits.Add(Tuple.Create(i, typeName, (int)obj.X, (int)obj.Y));
                }
            }

            return Tuple.Create(matchingDefs, placedHits);
        }

        private static string NormalizeScriptPath(string p)
        {
            string s = (p ?? "").Trim().Replace('/', '\\').TrimStart('\\');
            if (s.StartsWith("scripts\\", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("scripts\\".Length);
            return s;
        }
    }

    /// <summary>
    /// Search Across All Scripts (Ctrl+Shift+F) dialog: scans every .scr file in data\scripts\
    /// in a background thread and lets the user double-click any match to jump straight to that script and line.
    /// </summary>
    public sealed class FindAcrossScriptsDialog : Form
    {
        private readonly string scriptsRoot;
        private readonly Action<string, int> onOpenResult;
        private readonly TextBox txtQuery;
        private readonly CheckBox chkMatchCase;
        private readonly Button btnSearch;
        private readonly Label lblStatus;
        private readonly ListView resultsList;
        private CancellationTokenSource searchCts;

        public FindAcrossScriptsDialog(string scriptsDirectory, Action<string, int> openScriptAtLine)
        {
            scriptsRoot = scriptsDirectory ?? "";
            onOpenResult = openScriptAtLine;

            Text = "Find Across All Scripts (Ctrl+Shift+F)";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(680, 440);
            ClientSize = new Size(760, 490);
            Font = EditorTheme.UiRegular;

            var top = new Panel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(10, 8, 10, 6) };
            var lbl = new Label { Text = "Search:", Location = new Point(10, 14), AutoSize = true };
            txtQuery = new TextBox { Location = new Point(66, 10), Size = new Size(370, 24), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            chkMatchCase = new CheckBox { Text = "Match case", Location = new Point(448, 13), AutoSize = true, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            btnSearch = new Button { Text = "Search All .scr", Location = new Point(550, 9), Size = new Size(112, 26), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            var btnCancel = new Button { Text = "Close", Location = new Point(668, 9), Size = new Size(80, 26), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            btnCancel.Click += (s, e) => Close();
            btnSearch.Click += (s, e) => StartSearch();

            top.Controls.AddRange(new Control[] { lbl, txtQuery, chkMatchCase, btnSearch, btnCancel });

            resultsList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                Font = EditorTheme.MonoSmall,
            };
            resultsList.Columns.Add("Script", 210);
            resultsList.Columns.Add("Line", 58);
            resultsList.Columns.Add("Match", 460);
            resultsList.DoubleClick += (s, e) => OpenSelectedResult();
            resultsList.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    OpenSelectedResult();
                    e.Handled = true;
                }
            };

            lblStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                Padding = new Padding(10, 5, 10, 4),
                Font = EditorTheme.UiCaption,
                Text = "Enter a builtin name, variable, or string (e.g. Shoot, RadialDamagePlayer, self.f5) and press Enter.",
            };

            Controls.Add(resultsList);
            Controls.Add(top);
            Controls.Add(lblStatus);

            AcceptButton = btnSearch;
            CancelButton = btnCancel;
            EditorTheme.ApplyToDialog(this);
        }

        private async void StartSearch()
        {
            string query = txtQuery.Text.Trim();
            if (string.IsNullOrEmpty(query)) return;
            if (string.IsNullOrEmpty(scriptsRoot) || !Directory.Exists(scriptsRoot))
            {
                lblStatus.Text = "Scripts directory not found: " + scriptsRoot;
                return;
            }

            searchCts?.Cancel();
            searchCts?.Dispose();
            searchCts = new CancellationTokenSource();
            var ct = searchCts.Token;

            resultsList.Items.Clear();
            btnSearch.Enabled = false;
            lblStatus.Text = "Scanning .scr scripts…";

            StringComparison cmp = chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var matches = new List<Tuple<string, string, int, string>>();
            int scanned = 0;

            try
            {
                await Task.Run(() =>
                {
                    var files = Directory.GetFiles(scriptsRoot, "*.scr", SearchOption.AllDirectories);
                    foreach (string full in files)
                    {
                        if (ct.IsCancellationRequested) break;
                        scanned++;
                        try
                        {
                            byte[] raw = File.ReadAllBytes(full);
                            var scr = ScrFile.Parse(raw);
                            string src = scr.DecompileToSource();
                            string rel = full.Length > scriptsRoot.Length
                                ? full.Substring(scriptsRoot.Length).TrimStart('\\', '/')
                                : Path.GetFileName(full);

                            string[] lines = src.Replace("\r\n", "\n").Split('\n');
                            for (int i = 0; i < lines.Length; i++)
                            {
                                if (lines[i].IndexOf(query, cmp) >= 0)
                                {
                                    matches.Add(Tuple.Create(full, rel, i + 1, lines[i].Trim()));
                                    if (matches.Count >= 500) return;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            AppLog.Warn(ex);
                        }
                    }
                }, ct);

                if (IsDisposed) return;

                resultsList.BeginUpdate();
                foreach (var m in matches)
                {
                    var item = new ListViewItem(new[] { m.Item2, m.Item3.ToString(), m.Item4 }) { Tag = m };
                    resultsList.Items.Add(item);
                }
                resultsList.EndUpdate();

                lblStatus.Text = $"Found {matches.Count} match(es) across {scanned} script(s). Double-click a row to jump to that line.";
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) lblStatus.Text = "Search cancelled.";
            }
            catch (Exception ex)
            {
                AppLog.Warn(ex);
                if (!IsDisposed) lblStatus.Text = "Search failed: " + ex.Message;
            }
            finally
            {
                if (!IsDisposed) btnSearch.Enabled = true;
            }
        }

        private void OpenSelectedResult()
        {
            if (resultsList.SelectedItems.Count == 0) return;
            var m = resultsList.SelectedItems[0].Tag as Tuple<string, string, int, string>;
            if (m == null) return;
            onOpenResult?.Invoke(m.Item1, m.Item3);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            searchCts?.Cancel();
            searchCts?.Dispose();
            base.OnFormClosing(e);
        }
    }

    /// <summary>
    /// Clickable Problems &amp; Diagnostics dialog (F8): displays compiler syntax errors and
    /// vanilla AirStrike 3D compatibility warnings with double-click jump-to-line navigation.
    /// </summary>
    public sealed class ScriptDiagnosticsDialog : Form
    {
        public ScriptDiagnosticsDialog(IList<ScriptDiagnosticItem> items, Action<int> jumpToLine)
        {
            Text = "Script Problems & Diagnostics";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(560, 320);
            ClientSize = new Size(640, 360);
            Font = EditorTheme.UiRegular;

            var list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                Font = EditorTheme.MonoSmall,
            };
            list.Columns.Add("Severity", 84);
            list.Columns.Add("Line", 56);
            list.Columns.Add("Message", 470);

            foreach (var d in items)
            {
                var row = new ListViewItem(new[] { d.Severity, d.Line.ToString(), d.Message }) { Tag = d.Line };
                row.ForeColor = d.Severity == "Error" ? Color.FromArgb(248, 113, 113) : Color.FromArgb(250, 204, 21);
                list.Items.Add(row);
            }

            Action jump = () =>
            {
                if (list.SelectedItems.Count == 0) return;
                int ln = (int)list.SelectedItems[0].Tag;
                jumpToLine?.Invoke(ln);
                Close();
            };
            list.DoubleClick += (s, e) => jump();
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { jump(); e.Handled = true; } };

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(10, 8, 10, 8) };
            var lbl = new Label
            {
                Location = new Point(10, 14),
                AutoSize = true,
                Font = EditorTheme.UiCaption,
                Text = items.Count == 0
                    ? "✔ No compiler errors or compatibility warnings found!"
                    : $"{items.Count} diagnostic(s). Double-click any item to jump to that line.",
            };
            var btnClose = new Button { Text = "Close", Anchor = AnchorStyles.Right | AnchorStyles.Top, Location = new Point(544, 8), Size = new Size(84, 28) };
            btnClose.Click += (s, e) => Close();
            bottom.Controls.AddRange(new Control[] { lbl, btnClose });

            Controls.Add(list);
            Controls.Add(bottom);
            CancelButton = btnClose;
            EditorTheme.ApplyToDialog(this);
        }
    }

    /// <summary>
    /// New Script from Template dialog with live code preview and direct RCSL compilation.
    /// </summary>
    public sealed class NewScriptTemplateDialog : Form
    {
        private readonly ListBox templateList;
        private readonly Label lblDesc;
        private readonly TextBox txtPreview;
        private readonly TextBox txtFileName;

        public string ChosenFileName => txtFileName.Text.Trim();
        public ScriptTemplateItem ChosenTemplate => templateList.SelectedItem as ScriptTemplateItem;

        public NewScriptTemplateDialog()
        {
            Text = "New Script from Template";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(700, 480);
            ClientSize = new Size(760, 510);
            Font = EditorTheme.UiRegular;

            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 240, FixedPanel = FixedPanel.Panel1 };
            templateList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            foreach (var t in ScriptStudioTools.Templates)
                templateList.Items.Add(t);
            split.Panel1.Controls.Add(templateList);

            lblDesc = new Label { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6, 6, 6, 4), Font = EditorTheme.UiCaption };
            txtPreview = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = EditorTheme.MonoSmall,
            };
            split.Panel2.Controls.Add(txtPreview);
            split.Panel2.Controls.Add(lblDesc);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(10, 8, 10, 8) };
            var lblFile = new Label { Text = "Script filename:", Location = new Point(10, 15), AutoSize = true };
            txtFileName = new TextBox { Location = new Point(112, 11), Size = new Size(340, 24), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            var btnCreate = new Button
            {
                Text = "Create && Compile",
                Font = EditorTheme.UiBold,
                Location = new Point(474, 9),
                Size = new Size(168, 30),
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
            };
            btnCreate.FlatAppearance.BorderSize = 0;
            var btnCancel = new Button { Text = "Cancel", Location = new Point(652, 9), Size = new Size(92, 30), Anchor = AnchorStyles.Right | AnchorStyles.Top, DialogResult = DialogResult.Cancel };
            bottom.Controls.AddRange(new Control[] { lblFile, txtFileName, btnCreate, btnCancel });

            templateList.SelectedIndexChanged += (s, e) =>
            {
                if (ChosenTemplate == null) return;
                lblDesc.Text = ChosenTemplate.Description;
                txtPreview.Text = ChosenTemplate.SourceCode.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                txtFileName.Text = ChosenTemplate.SuggestedFileName;
            };
            if (templateList.Items.Count > 0) templateList.SelectedIndex = 0;

            Controls.Add(split);
            Controls.Add(bottom);
            AcceptButton = btnCreate;
            CancelButton = btnCancel;
            EditorTheme.ApplyToDialog(this);
        }
    }

    /// <summary>
    /// Interactive AirStrike 3D entity flag bitmask calculator for <c>self.f3</c>.
    /// </summary>
    public sealed class FlagBitmaskDialog : Form
    {
        private static readonly Tuple<int, string, string>[] KnownFlags =
        {
            Tuple.Create(0x0001, "FL_ONGROUND (1)",        "Snap Z to terrain height"),
            Tuple.Create(0x0002, "FL_ONGROUND_NORMAL (2)", "Align orientation to terrain slope"),
            Tuple.Create(0x0004, "FL_ONWATER (4)",         "Snap to water surface"),
            Tuple.Create(0x0008, "FL_ONWATER_WAVE (8)",    "Tilt with water waves (Sequels/OpenAS)"),
            Tuple.Create(0x0010, "FL_NODRAW (16)",         "Hidden from rendering"),
            Tuple.Create(0x0020, "FL_NOVIEWSTATE (32)",    "Ignore viewport visibility culling"),
            Tuple.Create(0x0100, "FL_NONTARGET (256)",     "Excluded from enemy count & targeting"),
            Tuple.Create(0x0200, "FL_ONWATER_FLAT (512)",  "Flat water snap without tilt (Sequels/OpenAS)"),
            Tuple.Create(0x1000, "FL_PRECISE_COL (4096)",  "Precise collision detection"),
        };

        private readonly CheckBox[] boxes;
        private readonly Label lblPreview;
        public int ComputedMask { get; private set; }
        public string InsertSnippet => $"self.f3 = SetFlag(self.f3, {ComputedMask}); // 0x{ComputedMask:X4}";

        public FlagBitmaskDialog()
        {
            Text = "Entity Flags Calculator (self.f3)";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(460, 360);
            Font = EditorTheme.UiRegular;

            int y = 12;
            boxes = new CheckBox[KnownFlags.Length];
            for (int i = 0; i < KnownFlags.Length; i++)
            {
                var f = KnownFlags[i];
                var cb = new CheckBox
                {
                    Text = $"{f.Item2} — {f.Item3}",
                    Location = new Point(16, y),
                    Size = new Size(428, 22),
                    Tag = f.Item1,
                };
                cb.CheckedChanged += (s, e) => Recalc();
                boxes[i] = cb;
                Controls.Add(cb);
                y += 26;
            }

            lblPreview = new Label
            {
                Location = new Point(16, y + 8),
                Size = new Size(428, 24),
                Font = EditorTheme.MonoSmall,
                Text = "Mask: 0 (0x0000)",
            };
            Controls.Add(lblPreview);

            var btnInsert = new Button
            {
                Text = "Insert SetFlag(…)",
                Font = EditorTheme.UiBold,
                Location = new Point(16, y + 40),
                Size = new Size(165, 30),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
            };
            btnInsert.FlatAppearance.BorderSize = 0;
            var btnCancel = new Button { Text = "Cancel", Location = new Point(352, y + 40), Size = new Size(92, 30), DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { btnInsert, btnCancel });

            AcceptButton = btnInsert;
            CancelButton = btnCancel;
            EditorTheme.ApplyToDialog(this);
        }

        private void Recalc()
        {
            int mask = 0;
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i].Checked) mask |= (int)boxes[i].Tag;
            ComputedMask = mask;
            lblPreview.Text = $"Mask: {mask} (0x{mask:X4})  →  {InsertSnippet}";
        }
    }

    /// <summary>
    /// Shows every .obj unit definition and placed map object that uses the current .scr script.
    /// </summary>
    public sealed class ScriptReferencesDialog : Form
    {
        public ScriptReferencesDialog(
            string scriptName,
            IList<string> objectDefs,
            IList<Tuple<int, string, int, int>> placedUnits,
            Action<int> focusMapUnit = null)
        {
            Text = $"Units Using '{scriptName}'";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(560, 400);
            ClientSize = new Size(640, 440);
            Font = EditorTheme.UiRegular;

            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 165 };

            var lblDefs = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(8, 4, 8, 2),
                Font = EditorTheme.UiBold,
                Text = $"Object Definitions (.obj) referencing this script ({objectDefs.Count}):",
            };
            var defList = new ListBox { Dock = DockStyle.Fill, Font = EditorTheme.MonoSmall };
            foreach (var d in objectDefs) defList.Items.Add(d);
            split.Panel1.Controls.Add(defList);
            split.Panel1.Controls.Add(lblDefs);

            var lblPlaced = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(8, 4, 8, 2),
                Font = EditorTheme.UiBold,
                Text = $"Placed Units in Open Map ({placedUnits.Count}) — double-click to focus in 3D:",
            };
            var placedList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                Font = EditorTheme.MonoSmall,
            };
            placedList.Columns.Add("#", 64);
            placedList.Columns.Add("Unit Type", 260);
            placedList.Columns.Add("Position (X, Y)", 160);
            foreach (var u in placedUnits)
                placedList.Items.Add(new ListViewItem(new[] { "#" + u.Item1, u.Item2, $"{u.Item3}, {u.Item4}" }) { Tag = u.Item1 });

            placedList.DoubleClick += (s, e) =>
            {
                if (focusMapUnit == null || placedList.SelectedItems.Count == 0) return;
                focusMapUnit((int)placedList.SelectedItems[0].Tag);
            };

            split.Panel2.Controls.Add(placedList);
            split.Panel2.Controls.Add(lblPlaced);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8) };
            var btnClose = new Button { Text = "Close", Anchor = AnchorStyles.Right | AnchorStyles.Top, Location = new Point(540, 8), Size = new Size(88, 28) };
            btnClose.Click += (s, e) => Close();
            bottom.Controls.Add(btnClose);

            Controls.Add(split);
            Controls.Add(bottom);
            CancelButton = btnClose;
            EditorTheme.ApplyToDialog(this);
        }
    }
}
