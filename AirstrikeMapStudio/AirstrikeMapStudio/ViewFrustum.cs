using System;

namespace AirstrikeStudio
{
    /// <summary>
    /// 6-plane viewing frustum extracted from OpenGL column-major projection and
    /// modelview matrices using the Gribb-Hartmann method. Plane normals point
    /// inward so any point with <c>A*x + B*y + C*z + D &gt;= 0</c> for all 6 planes
    /// lies inside the frustum.
    /// </summary>
    public readonly struct ViewFrustum
    {
        private readonly double p0a, p0b, p0c, p0d; // Left
        private readonly double p1a, p1b, p1c, p1d; // Right
        private readonly double p2a, p2b, p2c, p2d; // Bottom
        private readonly double p3a, p3b, p3c, p3d; // Top
        private readonly double p4a, p4b, p4c, p4d; // Near
        private readonly double p5a, p5b, p5c, p5d; // Far

        public readonly bool IsValid;

        private ViewFrustum(
            double p0a, double p0b, double p0c, double p0d,
            double p1a, double p1b, double p1c, double p1d,
            double p2a, double p2b, double p2c, double p2d,
            double p3a, double p3b, double p3c, double p3d,
            double p4a, double p4b, double p4c, double p4d,
            double p5a, double p5b, double p5c, double p5d,
            bool isValid)
        {
            this.p0a = p0a; this.p0b = p0b; this.p0c = p0c; this.p0d = p0d;
            this.p1a = p1a; this.p1b = p1b; this.p1c = p1c; this.p1d = p1d;
            this.p2a = p2a; this.p2b = p2b; this.p2c = p2c; this.p2d = p2d;
            this.p3a = p3a; this.p3b = p3b; this.p3c = p3c; this.p3d = p3d;
            this.p4a = p4a; this.p4b = p4b; this.p4c = p4c; this.p4d = p4d;
            this.p5a = p5a; this.p5b = p5b; this.p5c = p5c; this.p5d = p5d;
            IsValid = isValid;
        }

        /// <summary>
        /// Multiplies OpenGL column-major <paramref name="proj"/> by
        /// <paramref name="modelView"/> (<c>clip = proj * modelView</c>) and
        /// extracts the 6 normalized frustum planes.
        /// </summary>
        public static ViewFrustum FromMatrices(double[] proj, double[] modelView, double[] clipBuffer = null)
        {
            if (proj == null || proj.Length < 16 || modelView == null || modelView.Length < 16)
                return default;

            // Column-major 4x4 multiply: C[col*4 + row] = sum_k P[k*4 + row] * M[col*4 + k]
            double[] clip = (clipBuffer != null && clipBuffer.Length >= 16) ? clipBuffer : new double[16];
            for (int col = 0; col < 4; col++)
            {
                int colOff = col * 4;
                double m0 = modelView[colOff];
                double m1 = modelView[colOff + 1];
                double m2 = modelView[colOff + 2];
                double m3 = modelView[colOff + 3];

                clip[colOff]     = proj[0] * m0 + proj[4] * m1 + proj[8]  * m2 + proj[12] * m3;
                clip[colOff + 1] = proj[1] * m0 + proj[5] * m1 + proj[9]  * m2 + proj[13] * m3;
                clip[colOff + 2] = proj[2] * m0 + proj[6] * m1 + proj[10] * m2 + proj[14] * m3;
                clip[colOff + 3] = proj[3] * m0 + proj[7] * m1 + proj[11] * m2 + proj[15] * m3;
            }

            return FromClipMatrix(clip);
        }

        /// <summary>
        /// Extracts the 6 normalized frustum planes from an OpenGL column-major
        /// 4x4 clip matrix (<c>proj * modelView</c>).
        /// </summary>
        public static ViewFrustum FromClipMatrix(double[] m)
        {
            if (m == null || m.Length < 16)
                return default;

            // Row r of a column-major 4x4 matrix is (m[r], m[4+r], m[8+r], m[12+r]).
            Normalize(m[3] + m[0], m[7] + m[4], m[11] + m[8],  m[15] + m[12], out double l0, out double l1, out double l2, out double l3);
            Normalize(m[3] - m[0], m[7] - m[4], m[11] - m[8],  m[15] - m[12], out double r0, out double r1, out double r2, out double r3);
            Normalize(m[3] + m[1], m[7] + m[5], m[11] + m[9],  m[15] + m[13], out double b0, out double b1, out double b2, out double b3);
            Normalize(m[3] - m[1], m[7] - m[5], m[11] - m[9],  m[15] - m[13], out double t0, out double t1, out double t2, out double t3);
            Normalize(m[3] + m[2], m[7] + m[6], m[11] + m[10], m[15] + m[14], out double n0, out double n1, out double n2, out double n3);
            Normalize(m[3] - m[2], m[7] - m[6], m[11] - m[10], m[15] - m[14], out double f0, out double f1, out double f2, out double f3);

            return new ViewFrustum(
                l0, l1, l2, l3,
                r0, r1, r2, r3,
                b0, b1, b2, b3,
                t0, t1, t2, t3,
                n0, n1, n2, n3,
                f0, f1, f2, f3,
                isValid: true);
        }

        private static void Normalize(double a, double b, double c, double d,
            out double oa, out double ob, out double oc, out double od)
        {
            double len = Math.Sqrt(a * a + b * b + c * c);
            if (len > 1e-12)
            {
                double inv = 1.0 / len;
                oa = a * inv;
                ob = b * inv;
                oc = c * inv;
                od = d * inv;
            }
            else
            {
                oa = 0; ob = 0; oc = 0; od = 1;
            }
        }

        /// <summary>
        /// Returns true if the world-space axis-aligned bounding box intersects or
        /// lies inside the frustum (conservative p-vertex test against all 6 planes).
        /// </summary>
        public bool IntersectsAabb(double minX, double minY, double minZ,
                                   double maxX, double maxY, double maxZ)
        {
            if (!IsValid) return true;

            if (p0a * (p0a >= 0 ? maxX : minX) + p0b * (p0b >= 0 ? maxY : minY) + p0c * (p0c >= 0 ? maxZ : minZ) + p0d < 0) return false;
            if (p1a * (p1a >= 0 ? maxX : minX) + p1b * (p1b >= 0 ? maxY : minY) + p1c * (p1c >= 0 ? maxZ : minZ) + p1d < 0) return false;
            if (p2a * (p2a >= 0 ? maxX : minX) + p2b * (p2b >= 0 ? maxY : minY) + p2c * (p2c >= 0 ? maxZ : minZ) + p2d < 0) return false;
            if (p3a * (p3a >= 0 ? maxX : minX) + p3b * (p3b >= 0 ? maxY : minY) + p3c * (p3c >= 0 ? maxZ : minZ) + p3d < 0) return false;
            if (p4a * (p4a >= 0 ? maxX : minX) + p4b * (p4b >= 0 ? maxY : minY) + p4c * (p4c >= 0 ? maxZ : minZ) + p4d < 0) return false;
            if (p5a * (p5a >= 0 ? maxX : minX) + p5b * (p5b >= 0 ? maxY : minY) + p5c * (p5c >= 0 ? maxZ : minZ) + p5d < 0) return false;
            return true;
        }

        /// <summary>
        /// Returns true if the sphere <c>(cx, cy, cz, radius)</c> intersects or lies
        /// inside the frustum.
        /// </summary>
        public bool IntersectsSphere(double cx, double cy, double cz, double radius)
        {
            if (!IsValid) return true;

            double negR = -Math.Max(0.0, radius);
            if (p0a * cx + p0b * cy + p0c * cz + p0d < negR) return false;
            if (p1a * cx + p1b * cy + p1c * cz + p1d < negR) return false;
            if (p2a * cx + p2b * cy + p2c * cz + p2d < negR) return false;
            if (p3a * cx + p3b * cy + p3c * cz + p3d < negR) return false;
            if (p4a * cx + p4b * cy + p4c * cz + p4d < negR) return false;
            if (p5a * cx + p5b * cy + p5c * cz + p5d < negR) return false;
            return true;
        }

        public bool ContainsPoint(double x, double y, double z)
            => IntersectsSphere(x, y, z, 0.0);
    }
}
