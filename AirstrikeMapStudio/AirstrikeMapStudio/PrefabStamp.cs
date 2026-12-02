using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AirstrikeStudio
{
    /// <summary>
    /// Reusable cross-map encounter / prefab stamp (<c>.as3dstamp</c>).
    /// Captures selected objects with relative coordinates, object type names,
    /// drop item names, facing, script overrides, and Bézier waypoint routes so
    /// formations can be saved and stamped onto any other map cleanly.
    /// </summary>
    public sealed class PrefabStamp
    {
        public sealed class Entry
        {
            public string TypeName = "";
            public string DropName = "";
            public int Dx;
            public int Dy;
            public byte Facing;
            public short Link = -1;
            public string Script = "";
            public List<Waypoint> Route = new List<Waypoint>(); // coordinates relative to stamp origin
        }

        public string Name = "Untitled Stamp";
        public List<Entry> Entries = new List<Entry>();

        /// <summary>
        /// Captures the selected placements from <paramref name="map"/> relative to
        /// their rounded centroid.
        /// </summary>
        public static PrefabStamp Capture(Map map, int[] indices, string name = null)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (indices == null || indices.Length == 0)
                throw new ArgumentException("Select at least one object to capture a prefab stamp.");

            var valid = indices
                .Where(i => i >= 0 && i < map.Objects.Count)
                .Distinct()
                .OrderBy(i => i)
                .ToArray();

            if (valid.Length == 0)
                throw new ArgumentException("No valid objects selected.");

            int originX = (int)Math.Round(valid.Average(i => (double)map.Objects[i].X));
            int originY = (int)Math.Round(valid.Average(i => (double)map.Objects[i].Y));

            var stamp = new PrefabStamp
            {
                Name = string.IsNullOrWhiteSpace(name) ? "Encounter Stamp" : name.Trim(),
            };

            foreach (int idx in valid)
            {
                var p = map.Objects[idx];
                string typeName = p.Type < map.Types.Count ? map.Types[p.Type] : "";
                string dropName = (p.Setting7 > 0 && p.Setting7 <= map.Drops.Count)
                    ? map.Drops[p.Setting7 - 1]
                    : "";

                var entry = new Entry
                {
                    TypeName = typeName,
                    DropName = dropName,
                    Dx = p.X - originX,
                    Dy = p.Y - originY,
                    Facing = p.Setting6,
                    Link = p.Link,
                    Script = p.Script ?? "",
                };

                foreach (var wp in p.Route)
                {
                    entry.Route.Add(new Waypoint
                    {
                        X = wp.X - originX,
                        Y = wp.Y - originY,
                        Mode = wp.Mode,
                        AX = wp.AX - originX,
                        AY = wp.AY - originY,
                        BX = wp.BX - originX,
                        BY = wp.BY - originY,
                        Value = wp.Value,
                    });
                }

                stamp.Entries.Add(entry);
            }

            return stamp;
        }

        /// <summary>
        /// Stamps all entries into <paramref name="map"/> centered at (<paramref name="targetX"/>, <paramref name="targetY"/>),
        /// resolving or registering object types and drop items by name. Returns the newly added object indices.
        /// </summary>
        public int[] StampInto(Map map, int targetX, int targetY)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (Entries.Count == 0) return new int[0];

            // Validate 16-bit coordinate bounds before mutating map
            foreach (var e in Entries)
            {
                int x = targetX + e.Dx;
                int y = targetY + e.Dy;
                if (x < short.MinValue || x > short.MaxValue || y < short.MinValue || y > short.MaxValue)
                    throw new ArgumentException("Stamping here would place an object outside the 16-bit coordinate range.");
            }

            var added = new int[Entries.Count];
            for (int i = 0; i < Entries.Count; i++)
            {
                var e = Entries[i];
                ushort typeId = map.TypeId(e.TypeName);
                byte dropIndex = ResolveDropIndex(map, e.DropName);

                var p = new Placement
                {
                    Type = typeId,
                    X = (short)(targetX + e.Dx),
                    Y = (short)(targetY + e.Dy),
                    Setting6 = e.Facing,
                    Setting7 = dropIndex,
                    Link = e.Link,
                    Script = e.Script ?? "",
                };

                foreach (var wp in e.Route)
                {
                    p.Route.Add(new Waypoint
                    {
                        X = wp.X + targetX,
                        Y = wp.Y + targetY,
                        Mode = wp.Mode,
                        AX = wp.AX + targetX,
                        AY = wp.AY + targetY,
                        BX = wp.BX + targetX,
                        BY = wp.BY + targetY,
                        Value = wp.Value,
                    });
                }

                added[i] = map.Objects.Count;
                map.Objects.Add(p);
            }

            return added;
        }

        private static byte ResolveDropIndex(Map map, string dropName)
        {
            if (string.IsNullOrWhiteSpace(dropName)) return 0;
            for (int i = 0; i < map.Drops.Count; i++)
            {
                if (string.Equals(map.Drops[i], dropName, StringComparison.OrdinalIgnoreCase))
                    return (byte)(i + 1);
            }
            if (map.Drops.Count >= 255) return 0;
            map.Drops.Add(dropName);
            return (byte)map.Drops.Count;
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            var ic = CultureInfo.InvariantCulture;
            sb.AppendLine("AS3D_PREFAB_V1");
            sb.Append("NAME\t").AppendLine(Escape(Name));

            foreach (var e in Entries)
            {
                sb.Append("OBJ\t")
                  .Append(Escape(e.TypeName)).Append('\t')
                  .Append(e.Dx.ToString(ic)).Append('\t')
                  .Append(e.Dy.ToString(ic)).Append('\t')
                  .Append(e.Facing.ToString(ic)).Append('\t')
                  .Append(Escape(e.DropName)).Append('\t')
                  .Append(e.Link.ToString(ic)).Append('\t')
                  .AppendLine(Escape(e.Script));

                foreach (var wp in e.Route)
                {
                    sb.Append("WP\t")
                      .Append(wp.X.ToString(ic)).Append('\t')
                      .Append(wp.Y.ToString(ic)).Append('\t')
                      .Append(wp.Mode.ToString(ic)).Append('\t')
                      .Append(wp.AX.ToString("R", ic)).Append('\t')
                      .Append(wp.AY.ToString("R", ic)).Append('\t')
                      .Append(wp.BX.ToString("R", ic)).Append('\t')
                      .Append(wp.BY.ToString("R", ic)).Append('\t')
                      .AppendLine(wp.Value.ToString("R", ic));
                }
            }

            return sb.ToString();
        }

        public static PrefabStamp Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new FormatException("Prefab file is empty.");

            var ic = CultureInfo.InvariantCulture;
            var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || lines[0].Trim() != "AS3D_PREFAB_V1")
                throw new FormatException("Unsupported prefab header (expected AS3D_PREFAB_V1).");

            var stamp = new PrefabStamp();
            Entry current = null;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split('\t');
                string tag = parts[0];

                if (tag == "NAME" && parts.Length >= 2)
                {
                    stamp.Name = Unescape(parts[1]);
                }
                else if (tag == "OBJ" && parts.Length >= 8)
                {
                    current = new Entry
                    {
                        TypeName = Unescape(parts[1]),
                        Dx = int.Parse(parts[2], ic),
                        Dy = int.Parse(parts[3], ic),
                        Facing = byte.Parse(parts[4], ic),
                        DropName = Unescape(parts[5]),
                        Link = short.Parse(parts[6], ic),
                        Script = Unescape(parts[7]),
                    };
                    stamp.Entries.Add(current);
                }
                else if (tag == "WP" && current != null && parts.Length >= 9)
                {
                    current.Route.Add(new Waypoint
                    {
                        X = int.Parse(parts[1], ic),
                        Y = int.Parse(parts[2], ic),
                        Mode = int.Parse(parts[3], ic),
                        AX = float.Parse(parts[4], ic),
                        AY = float.Parse(parts[5], ic),
                        BX = float.Parse(parts[6], ic),
                        BY = float.Parse(parts[7], ic),
                        Value = float.Parse(parts[8], ic),
                    });
                }
            }

            if (stamp.Entries.Count == 0)
                throw new FormatException("Prefab contains no objects.");

            return stamp;
        }

        private static string Escape(string s)
            => (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n");

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 't') sb.Append('\t');
                    else if (n == 'n') sb.Append('\n');
                    else sb.Append(n);
                }
                else
                {
                    sb.Append(s[i]);
                }
            }
            return sb.ToString();
        }
    }
}
