using System;

namespace AirstrikeStudio
{
    /// <summary>
    /// Rectangular terrain height + tile region stamp captured from <see cref="Map.Cells"/>.
    /// Low byte (<c>0xFF</c>) is terrain elevation; upper 24 bits (<c>~0xFF</c>) are tile data.
    /// </summary>
    public sealed class TerrainRegionStamp
    {
        public const uint HeightMask = 0x000000FFu;
        public const uint TileMask   = 0xFFFFFF00u;

        public int Width { get; }
        public int Height { get; }
        public uint[] Cells { get; }

        public TerrainRegionStamp(int width, int height, uint[] cells)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
            if (cells == null || cells.Length != width * height) throw new ArgumentException("Invalid cell buffer.");
            Width = width;
            Height = height;
            Cells = (uint[])cells.Clone();
        }

        /// <summary>
        /// Captures a <paramref name="patchWidth"/> × <paramref name="patchHeight"/> region centered
        /// on (<paramref name="centerX"/>, <paramref name="centerY"/>), clamped to map bounds.
        /// </summary>
        public static TerrainRegionStamp CaptureCentered(Map map, int centerX, int centerY, int patchWidth, int patchHeight)
        {
            if (map == null || map.Cells == null) throw new ArgumentNullException(nameof(map));
            patchWidth = Math.Max(1, Math.Min(map.Width, patchWidth));
            patchHeight = Math.Max(1, Math.Min(map.Height, patchHeight));

            int x0 = Math.Max(0, Math.Min(map.Width - patchWidth, centerX - patchWidth / 2));
            int y0 = Math.Max(0, Math.Min(map.Height - patchHeight, centerY - patchHeight / 2));

            var buf = new uint[patchWidth * patchHeight];
            for (int dy = 0; dy < patchHeight; dy++)
            {
                int srcRow = (y0 + dy) * map.Width + x0;
                int dstRow = dy * patchWidth;
                Array.Copy(map.Cells, srcRow, buf, dstRow, patchWidth);
            }

            return new TerrainRegionStamp(patchWidth, patchHeight, buf);
        }

        /// <summary>
        /// Pastes this stamp into <paramref name="targetCells"/> centered on (<paramref name="centerX"/>, <paramref name="centerY"/>).
        /// Returns the number of cells modified.
        /// </summary>
        public int PasteInto(uint[] targetCells, int mapWidth, int mapHeight, int centerX, int centerY,
                             bool copyHeights = true, bool copyTiles = true)
        {
            if (targetCells == null || targetCells.Length < mapWidth * mapHeight) return 0;
            if (!copyHeights && !copyTiles) return 0;

            int x0 = centerX - Width / 2;
            int y0 = centerY - Height / 2;
            int changed = 0;

            for (int dy = 0; dy < Height; dy++)
            {
                int ty = y0 + dy;
                if (ty < 0 || ty >= mapHeight) continue;
                for (int dx = 0; dx < Width; dx++)
                {
                    int tx = x0 + dx;
                    if (tx < 0 || tx >= mapWidth) continue;

                    int dstIdx = ty * mapWidth + tx;
                    uint src = Cells[dy * Width + dx];
                    uint old = targetCells[dstIdx];
                    uint next = old;

                    if (copyHeights && copyTiles)
                        next = src;
                    else if (copyHeights)
                        next = (old & TileMask) | (src & HeightMask);
                    else if (copyTiles)
                        next = (old & HeightMask) | (src & TileMask);

                    if (next != old)
                    {
                        targetCells[dstIdx] = next;
                        changed++;
                    }
                }
            }

            return changed;
        }
    }
}
