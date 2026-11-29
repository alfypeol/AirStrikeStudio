using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AirstrikeStudio
{
    public sealed class CutsceneKeyframe
    {
        public float Time { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Pitch { get; set; } = -45f;
        public float Yaw { get; set; }
        public float Roll { get; set; }
        public float Fov { get; set; } = 60f;
        public bool Cut { get; set; }

        public CutsceneKeyframe Clone() => new CutsceneKeyframe
        {
            Time = Time,
            X = X,
            Y = Y,
            Z = Z,
            Pitch = Pitch,
            Yaw = Yaw,
            Roll = Roll,
            Fov = Fov,
            Cut = Cut,
        };
    }

    public sealed class CutsceneEvent
    {
        public float Time { get; set; }
        public string Kind { get; set; } = "title"; // sound, flash, quake, title, subtitle
        public string Text { get; set; } = "";
        public float Value { get; set; } = 2.5f;

        public CutsceneEvent Clone() => new CutsceneEvent
        {
            Time = Time,
            Kind = Kind,
            Text = Text,
            Value = Value,
        };
    }

    public struct CutscenePose
    {
        public float X, Y, Z;
        public float Pitch, Yaw, Roll;
        public float Fov;
    }

    public struct CutsceneOverlaySample
    {
        public float Letterbox;
        public float Flash;
        public float FadeIn;
        public string Title;
        public float TitleAlpha;
        public string Subtitle;
        public float SubtitleAlpha;
    }

    public sealed class CutsceneFile
    {
        public string Map { get; set; } = "intro5";
        public bool Letterbox { get; set; } = true;
        public bool Skippable { get; set; } = true;
        public string HeroLine { get; set; } // preserves optional `hero ...` choreography line
        public List<CutsceneKeyframe> Keyframes { get; } = new List<CutsceneKeyframe>();
        public List<CutsceneEvent> Events { get; } = new List<CutsceneEvent>();

        public float Duration
        {
            get
            {
                float d = 0f;
                foreach (var k in Keyframes)
                    if (k.Time > d) d = k.Time;
                foreach (var e in Events)
                {
                    if (string.Equals(e.Kind, "title", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(e.Kind, "subtitle", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(e.Kind, "fadeout", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(e.Kind, "fadein", StringComparison.OrdinalIgnoreCase))
                    {
                        float end = e.Time + Math.Max(e.Value, 0.3f);
                        if (end > d) d = end;
                    }
                    else if (e.Time > d)
                    {
                        d = e.Time;
                    }
                }
                return Math.Max(d, 0.25f);
            }
        }

        public void SortByTime()
        {
            Keyframes.Sort((a, b) => a.Time.CompareTo(b.Time));
            Events.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        public static CutsceneFile Load(string path)
        {
            var cut = new CutsceneFile();
            if (!File.Exists(path)) return cut;

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;

                var tokens = Tokenize(line);
                if (tokens.Count == 0) continue;

                string cmd = tokens[0].ToLowerInvariant();
                if (cmd == "map" && tokens.Count >= 2)
                {
                    cut.Map = tokens[1];
                }
                else if (cmd == "letterbox" && tokens.Count >= 2 && TryF(tokens[1], out float lb))
                {
                    cut.Letterbox = lb > 0.5f;
                }
                else if (cmd == "skippable" && tokens.Count >= 2 && TryF(tokens[1], out float sk))
                {
                    cut.Skippable = sk > 0.5f;
                }
                else if (cmd == "hero")
                {
                    cut.HeroLine = line;
                }
                else if ((cmd == "keyframe" || cmd == "kf") && tokens.Count >= 8)
                {
                    if (TryF(tokens[1], out float t) &&
                        TryF(tokens[2], out float x) &&
                        TryF(tokens[3], out float y) &&
                        TryF(tokens[4], out float z) &&
                        TryF(tokens[5], out float pitch) &&
                        TryF(tokens[6], out float yaw) &&
                        TryF(tokens[7], out float roll))
                    {
                        float fov = 60f;
                        if (tokens.Count >= 9 && TryF(tokens[8], out float parsedFov))
                            fov = Clamp(parsedFov, 20f, 120f);
                        bool isCut = tokens.Count >= 10 &&
                            (string.Equals(tokens[9], "cut", StringComparison.OrdinalIgnoreCase) ||
                             tokens[9] == "1" ||
                             string.Equals(tokens[9], "true", StringComparison.OrdinalIgnoreCase));
                        cut.Keyframes.Add(new CutsceneKeyframe
                        {
                            Time = t,
                            X = x,
                            Y = y,
                            Z = z,
                            Pitch = pitch,
                            Yaw = yaw,
                            Roll = roll,
                            Fov = fov,
                            Cut = isCut,
                        });
                    }
                }
                else if ((cmd == "event" || cmd == "ev") && tokens.Count >= 3 && TryF(tokens[1], out float et))
                {
                    string kind = tokens[2].ToLowerInvariant();
                    if (kind == "sound" && tokens.Count >= 4)
                    {
                        cut.Events.Add(new CutsceneEvent { Time = et, Kind = "sound", Text = tokens[3], Value = 0f });
                    }
                    else if (kind == "flash")
                    {
                        float v = (tokens.Count >= 4 && TryF(tokens[3], out float fv)) ? fv : 0.8f;
                        cut.Events.Add(new CutsceneEvent { Time = et, Kind = "flash", Value = v });
                    }
                    else if (kind == "quake")
                    {
                        float v = (tokens.Count >= 4 && TryF(tokens[3], out float qv)) ? qv : 1.0f;
                        cut.Events.Add(new CutsceneEvent { Time = et, Kind = "quake", Value = v });
                    }
                    else if (kind == "fadeout" || kind == "fadein")
                    {
                        float v = (tokens.Count >= 4 && TryF(tokens[3], out float fv)) ? fv : 0.6f;
                        cut.Events.Add(new CutsceneEvent { Time = et, Kind = kind, Value = v });
                    }
                    else if ((kind == "title" || kind == "subtitle") && tokens.Count >= 4)
                    {
                        float v = (tokens.Count >= 5 && TryF(tokens[4], out float dv)) ? dv : 2.5f;
                        cut.Events.Add(new CutsceneEvent { Time = et, Kind = kind, Text = tokens[3], Value = v });
                    }
                }
            }

            cut.SortByTime();
            return cut;
        }

        public void Save(string path)
        {
            SortByTime();
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;

            sb.AppendLine("# AirStrike 3D Cutscene Script (created in AirstrikeMapStudio Cutscene Editor)");
            sb.AppendLine("# keyframe <time> <x> <y> <z> <pitch> <yaw> <roll> <fov>");
            sb.AppendLine("# event <time> sound|flash|quake|title|subtitle ...");
            sb.AppendLine();
            sb.AppendLine($"map \"{Escape(Map ?? "intro5")}\"");
            sb.AppendLine($"letterbox {(Letterbox ? 1 : 0)}");
            sb.AppendLine($"skippable {(Skippable ? 1 : 0)}");
            if (!string.IsNullOrWhiteSpace(HeroLine))
                sb.AppendLine(HeroLine.Trim());
            sb.AppendLine();

            foreach (var k in Keyframes)
            {
                sb.AppendFormat(inv, "keyframe {0:0.###}  {1:0.##}  {2:0.##}  {3:0.##}   {4:0.##}  {5:0.##}  {6:0.##}  {7:0.##}{8}",
                    k.Time, k.X, k.Y, k.Z, k.Pitch, k.Yaw, k.Roll, k.Fov, k.Cut ? "  cut" : "");
                sb.AppendLine();
            }

            if (Events.Count > 0)
            {
                sb.AppendLine();
                foreach (var e in Events)
                {
                    string kind = (e.Kind ?? "title").ToLowerInvariant();
                    if (kind == "sound")
                        sb.AppendFormat(inv, "event {0:0.###}  sound \"{1}\"", e.Time, Escape(e.Text ?? ""));
                    else if (kind == "flash" || kind == "quake" || kind == "fadeout" || kind == "fadein")
                        sb.AppendFormat(inv, "event {0:0.###}  {1} {2:0.###}", e.Time, kind, e.Value);
                    else
                        sb.AppendFormat(inv, "event {0:0.###}  {1} \"{2}\" {3:0.###}", e.Time, kind, Escape(e.Text ?? ""), e.Value);
                    sb.AppendLine();
                }
            }

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public CutscenePose SamplePose(float t)
        {
            if (Keyframes.Count == 0)
                return new CutscenePose { X = 400, Y = 256, Z = 260, Pitch = -50, Yaw = 0, Roll = 20, Fov = 60 };
            if (Keyframes.Count == 1 || t <= Keyframes[0].Time)
                return PoseOf(Keyframes[0]);
            if (t >= Keyframes[Keyframes.Count - 1].Time)
                return PoseOf(Keyframes[Keyframes.Count - 1]);

            int idx = 0;
            while (idx + 1 < Keyframes.Count && Keyframes[idx + 1].Time <= t) idx++;
            if (idx + 1 >= Keyframes.Count)
                return PoseOf(Keyframes[Keyframes.Count - 1]);

            var k1 = Keyframes[idx];
            var k2 = Keyframes[idx + 1];
            if (k2.Cut) return PoseOf(k1);

            float span = Math.Max(k2.Time - k1.Time, 1e-4f);
            float u = Clamp((t - k1.Time) / span, 0f, 1f);
            float s = SmoothStep(u);

            if (Keyframes.Count == 2)
            {
                return new CutscenePose
                {
                    X = Lerp(k1.X, k2.X, s),
                    Y = Lerp(k1.Y, k2.Y, s),
                    Z = Lerp(k1.Z, k2.Z, s),
                    Pitch = Lerp(k1.Pitch, k2.Pitch, s),
                    Yaw = Lerp(k1.Yaw, k2.Yaw, s),
                    Roll = Lerp(k1.Roll, k2.Roll, s),
                    Fov = Clamp(Lerp(k1.Fov, k2.Fov, s), 20f, 120f),
                };
            }

            var k0 = (idx > 0 && !k1.Cut) ? Keyframes[idx - 1] : k1;
            var k3 = (idx + 2 < Keyframes.Count && !Keyframes[idx + 2].Cut) ? Keyframes[idx + 2] : k2;
            return new CutscenePose
            {
                X = CatmullRom(k0.X, k1.X, k2.X, k3.X, s),
                Y = CatmullRom(k0.Y, k1.Y, k2.Y, k3.Y, s),
                Z = CatmullRom(k0.Z, k1.Z, k2.Z, k3.Z, s),
                Pitch = CatmullRom(k0.Pitch, k1.Pitch, k2.Pitch, k3.Pitch, s),
                Yaw = CatmullRom(k0.Yaw, k1.Yaw, k2.Yaw, k3.Yaw, s),
                Roll = CatmullRom(k0.Roll, k1.Roll, k2.Roll, k3.Roll, s),
                Fov = Clamp(CatmullRom(k0.Fov, k1.Fov, k2.Fov, k3.Fov, s), 20f, 120f),
            };
        }

        public CutsceneOverlaySample SampleOverlay(float t)
        {
            float dur = Duration;
            var o = new CutsceneOverlaySample
            {
                FadeIn = Clamp(1f - t / 0.65f, 0f, 1f),
            };
            if (Letterbox)
            {
                float inT = Clamp(t / 0.45f, 0f, 1f);
                float outT = Clamp((dur - t) / 0.50f, 0f, 1f);
                o.Letterbox = SmoothStep(Math.Min(inT, outT));
            }
            foreach (var ev in Events)
            {
                if (t < ev.Time) continue;
                string kind = (ev.Kind ?? "").ToLowerInvariant();
                if (kind == "flash")
                {
                    float a = Clamp(ev.Value - (t - ev.Time) * 1.85f, 0f, 1f);
                    if (a > o.Flash) o.Flash = a;
                }
                else if (kind == "fadeout")
                {
                    float d = Math.Max(ev.Value, 0.1f);
                    o.FadeIn = Clamp((t - ev.Time) / d, 0f, 1f);
                }
                else if (kind == "fadein")
                {
                    float d = Math.Max(ev.Value, 0.1f);
                    o.FadeIn = 1f - Clamp((t - ev.Time) / d, 0f, 1f);
                }
                else if (kind == "title")
                {
                    float d = Math.Max(ev.Value, 0.4f);
                    float rel = t - ev.Time;
                    if (rel >= 0f && rel <= d)
                    {
                        o.Title = ev.Text;
                        o.TitleAlpha = SmoothStep(Math.Min(Clamp(rel / 0.45f, 0f, 1f), Clamp((d - rel) / 0.55f, 0f, 1f)));
                    }
                }
                else if (kind == "subtitle")
                {
                    float d = Math.Max(ev.Value, 0.4f);
                    float rel = t - ev.Time;
                    if (rel >= 0f && rel <= d)
                    {
                        o.Subtitle = ev.Text;
                        o.SubtitleAlpha = SmoothStep(Math.Min(Clamp(rel / 0.45f, 0f, 1f), Clamp((d - rel) / 0.55f, 0f, 1f)));
                    }
                }
            }
            return o;
        }

        private static CutscenePose PoseOf(CutsceneKeyframe k) => new CutscenePose
        {
            X = k.X,
            Y = k.Y,
            Z = k.Z,
            Pitch = k.Pitch,
            Yaw = k.Yaw,
            Roll = k.Roll,
            Fov = k.Fov,
        };

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        private static float SmoothStep(float t) { t = Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
        private static float CatmullRom(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static bool TryF(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        private static string Escape(string s) => s.Replace("\"", "\\\"");

        private static List<string> Tokenize(string line)
        {
            var result = new List<string>();
            int i = 0;
            while (i < line.Length)
            {
                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                if (i >= line.Length) break;
                if (line[i] == '"')
                {
                    i++;
                    var sb = new StringBuilder();
                    while (i < line.Length && line[i] != '"')
                    {
                        if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i += 2; }
                        else sb.Append(line[i++]);
                    }
                    if (i < line.Length && line[i] == '"') i++;
                    result.Add(sb.ToString());
                }
                else
                {
                    int start = i;
                    while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
                    result.Add(line.Substring(start, i - start));
                }
            }
            return result;
        }
    }
}
