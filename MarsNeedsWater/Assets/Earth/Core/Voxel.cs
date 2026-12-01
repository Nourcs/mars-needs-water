using System;
using System.Collections.Generic;

namespace MarsNeedsWater.Earth
{
    /// <summary>
    /// The layered look (an experiment, branch voxel-style): the world as a chunky hand-made model. Set On to false
    /// and everything is built the smooth way again.
    ///
    /// The ground is cut into flat terraces joined by short sloping banks, whose edges follow the land's contour
    /// lines (see Terrace). Buildings are stacked blocks on a half-metre grid with framed, rounded windows; trees are
    /// faceted shapes; bridges and landmarks are rebuilt in blocks. Nothing is tiled or repeated: every block, face
    /// and tree takes its shade from its own place.
    /// </summary>
    public static class Voxel
    {
        public static bool On = true;

        /// <summary>How far the water surface sits under the top of its block, game metres.</summary>
        public const float WaterDrop = 0.12f;
        public const short Dry = short.MinValue;

        /// <summary>Block size (game metres) at a map zoom: half a metre up close, bigger for the far rings.</summary>
        public static float BlockFor(int z) { return z >= 14 ? 0.5f : z >= 12 ? 4f : z >= 10 ? 16f : 64f; }

        static int ColumnsFor(TileResult t)
        {
            float b = BlockFor(t.Z);
            int n = (int)Math.Round(t.Size / b / 4.0) * 4;
            return Math.Max(64, Math.Min(1024, n));
        }

        // ------------------------------------------------------------ terrain: layered terraces

        /// <summary>Height of one terrace (game metres) at a map zoom.</summary>
        public static float StepFor(int z) { return z >= 14 ? 1f : z >= 12 ? 2f : z >= 10 ? 8f : 32f; }

        /// <summary>The share of each terrace's height range that is its sloping bank (the rest lies flat).</summary>
        public const float Bank = 0.3f;

        /// <summary>
        /// Our own take on stepped ground: not cubes but layers, like a relief model cut from stacked sheets. Smooth
        /// height e becomes a flat terrace every 'step' metres, joined to the next by a short sloping bank. Because
        /// it depends on the height alone, terrace edges follow the land's own contour lines in smooth curves.
        /// </summary>
        public static float Terrace(float e, float step)
        {
            float q = e / step, k = (float)Math.Floor(q), f = q - k;
            float r = (f - (1f - Bank)) / Bank;
            if (r < 0) r = 0;
            return (k + r * r * (3f - 2f * r)) * step;       // the bank eases out of one terrace and into the next
        }

        /// <summary>How many flat strips a bank's curve is drawn with.</summary>
        const int BankStrips = 4;

        /// <summary>A number on a grid of n x n cells at u, v (0..1), read the way the ground mesh is cut (each cell in two triangles).</summary>
        internal static float Read(float[] a, int n, double u, double v)
        {
            double gx = u * n, gy = v * n;
            int i = (int)Math.Floor(gx), j = (int)Math.Floor(gy);
            if (i < 0) i = 0; else if (i > n - 1) i = n - 1;
            if (j < 0) j = 0; else if (j > n - 1) j = n - 1;
            float fx = (float)(gx - i), fy = (float)(gy - j);
            int k = j * (n + 1) + i;
            float p = a[k], q = a[k + 1], r = a[k + n + 1], s = a[k + n + 2];
            if (fx + fy <= 1f) return p + fx * (q - p) + fy * (r - p);
            return s + (1f - fx) * (r - s) + (1f - fy) * (q - s);
        }

        /// <summary>
        /// Turn the square's smooth ground (t.Pos) and water into terraces, and build the ground and water meshes.
        /// elev: game metres above sea level at each grid point.
        /// </summary>
        public static void Terrain(TileResult t, float[] elev)
        {
            const int G = TileResult.Grid, GV = G + 1;
            int F = t.Z == 14 ? G * 3 : G, FV = F + 1;
            float S = StepFor(t.Z);
            // very steep country: taller terraces, so a square never holds a great many
            double rise = 0;
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                    rise += Math.Abs(elev[j * GV + i + 1] - elev[j * GV + i]) + Math.Abs(elev[(j + 1) * GV + i] - elev[j * GV + i]);
            while (rise / S > 30000) S *= 2;

            var bas = new float[GV * GV * 3];
            for (int k = 0; k < GV * GV; k++) { bas[k * 3] = t.Pos[k * 3]; bas[k * 3 + 1] = t.Pos[k * 3 + 1] - elev[k]; bas[k * 3 + 2] = t.Pos[k * 3 + 2]; }

            // heights and water at the points of a finer grid
            var E = new float[FV * FV];
            var W = new float[FV * FV];
            var wet = new bool[FV * FV];
            bool anyWater = false;
            double off = 0.25 / F;
            for (int j = 0; j <= F; j++)
                for (int i = 0; i <= F; i++)
                {
                    double u = (double)i / F, v = (double)j / F;
                    float x, y, z, bx, by, bz, wy;
                    t.Bed(u, v, out x, out y, out z);
                    TileResult.Interp(bas, u, v, out bx, out by, out bz);
                    int k = j * FV + i;
                    E[k] = y - by; W[k] = float.NaN;
                    if (t.WPos == null) continue;
                    // wet where the water stands over the bed here or right beside (narrow streams count too)
                    int hits = 0; float level = 0;
                    for (int q = 0; q < 5; q++)
                    {
                        double uu = u + (q == 1 ? off : q == 2 ? -off : 0), vv = v + (q == 3 ? off : q == 4 ? -off : 0);
                        float gx, gy, gz;
                        t.Bed(uu, vv, out gx, out gy, out gz);
                        if (t.WaterAt(uu, vv, out wy) && wy > gy + 0.02f) { hits += q == 0 ? 2 : 1; level = Math.Max(level, wy - by); if (hits == 1 || q == 0) level = wy - by; }
                    }
                    if (hits >= 2) { wet[k] = true; W[k] = level; anyWater = true; }
                }
            // water lies a whole terrace under its banks: beds are pushed under the water's level, banks up to it
            if (anyWater)
            {
                var near = new float[FV * FV];
                for (int k = 0; k < near.Length; k++) near[k] = float.NaN;
                for (int j = 0; j <= F; j++)
                    for (int i = 0; i <= F; i++)
                    {
                        int k = j * FV + i;
                        if (wet[k]) continue;
                        float best = float.NaN;
                        for (int dj = -1; dj <= 1; dj++)
                            for (int di = -1; di <= 1; di++)
                            {
                                int ni = i + di, nj = j + dj;
                                if (ni < 0 || nj < 0 || ni > F || nj > F) continue;
                                int nk = nj * FV + ni;
                                if (wet[nk] && !(W[nk] <= best)) best = W[nk];
                            }
                        near[k] = best;
                    }
                for (int k = 0; k < E.Length; k++)
                {
                    if (wet[k])
                    {
                        float bank = (float)Math.Ceiling(W[k] / S - 1e-4) * S;
                        if (E[k] > bank - S + 0.01f) E[k] = bank - S + 0.01f;
                    }
                    else if (!float.IsNaN(near[k]))
                    {
                        float bank = (float)Math.Ceiling(near[k] / S - 1e-4) * S;
                        if (E[k] < bank + 0.01f) E[k] = bank + 0.01f;
                        W[k] = near[k];          // so every corner of a wet cell knows the level
                    }
                }
            }

            t.VF = F; t.VS = S; t.VE = E; t.VBase = bas;
            t.VW = anyWater ? W : null;
            t.VWetCell = null;
            if (anyWater)
            {
                t.VWetCell = new bool[F * F];
                for (int j = 0; j < F; j++)
                    for (int i = 0; i < F; i++)
                    {
                        int k = j * FV + i;
                        t.VWetCell[j * F + i] = wet[k] || wet[k + 1] || wet[k + FV] || wet[k + FV + 1];
                    }
            }

            // the column grid the buildings and trees stand on
            if (t.Z == 14)
            {
                int N = ColumnsFor(t); float B = BlockFor(t.Z);
                var top = new short[N * N];
                short[] wat = anyWater ? new short[N * N] : null;
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        double u = (i + 0.5) / N, v = (j + 0.5) / N;
                        float g = Terrace(Read(E, F, u, v), S);
                        int c = j * N + i;
                        top[c] = (short)Math.Round(g / B);
                        if (wat == null) continue;
                        wat[c] = Dry;
                        int fi = Math.Min(F - 1, (int)(u * F)), fj = Math.Min(F - 1, (int)(v * F));
                        if (!t.VWetCell[fj * F + fi]) continue;
                        float w = Read(W, F, u, v) - WaterDrop;
                        if (w > g) wat[c] = (short)Math.Round(w / B);
                    }
                t.VN = N; t.VB = B; t.VTop = top; t.VWat = wat;
            }
            else { t.VN = 0; t.VB = BlockFor(t.Z); t.VTop = new short[0]; t.VWat = null; }

            int P = t.Z == 14 ? 1 : 4;
            t.Patches = P;
            t.Ground = new MeshData[P * P];
            t.Water = anyWater ? new MeshData[P * P] : null;
            int pc = F / P;
            var cut = new Cutter(t, bas, E, F, S);
            for (int pj = 0; pj < P; pj++)
                for (int pi = 0; pi < P; pi++)
                {
                    int i0 = pi * pc, i1 = i0 + pc, j0 = pj * pc, j1 = j0 + pc;
                    var m = new MeshData { X = new List<float>(), Y = new List<float>() };
                    cut.M = m;
                    for (int j = j0; j < j1; j++)
                    {
                        for (int i = i0; i < i1; i++)
                        {
                            // a run of cells lying flat on one terrace is one rectangle (close up only: far squares follow the globe's curve)
                            int run = 0;
                            float lvl = 0;
                            if (t.Z == 14) while (i + run < i1 && cut.Flat(i + run, j, out float l2) && (run == 0 || l2 == lvl)) { lvl = l2; run++; }
                            if (run > 0) { cut.Rect(i, j, i + run, j + 1, lvl); i += run - 1; continue; }
                            cut.Tri(i, j, i + 1, j, i, j + 1);
                            cut.Tri(i + 1, j, i + 1, j + 1, i, j + 1);
                        }
                    }
                    float deep = Math.Max(3f, S * 2.5f);
                    for (int k = i0; k < i1; k++) { cut.Skirt(k, j0, k + 1, j0, 0, 1, deep); cut.Skirt(k, j1, k + 1, j1, 0, -1, deep); }
                    for (int k = j0; k < j1; k++) { cut.Skirt(i0, k, i0, k + 1, -1, 0, deep); cut.Skirt(i1, k, i1, k + 1, 1, 0, deep); }
                    t.Ground[pj * P + pi] = m;
                    if (!anyWater) continue;
                    var w = new MeshData();
                    var index = new Dictionary<int, int>();
                    for (int j = j0; j < j1; j++)
                        for (int i = i0; i < i1; i++)
                        {
                            if (!t.VWetCell[j * F + i]) continue;
                            int a = WaterVert(t, w, index, bas, E, W, F, S, i, j), b = WaterVert(t, w, index, bas, E, W, F, S, i + 1, j);
                            int c = WaterVert(t, w, index, bas, E, W, F, S, i, j + 1), d = WaterVert(t, w, index, bas, E, W, F, S, i + 1, j + 1);
                            w.Tri(a, b, c, 0, 1, 0); w.Tri(b, d, c, 0, 1, 0);
                        }
                    t.Water[pj * P + pi] = w.I.Count > 0 ? w : null;
                }
        }

        static int WaterVert(TileResult t, MeshData w, Dictionary<int, int> index, float[] bas, float[] E, float[] W, int F, float S, int i, int j)
        {
            int k = j * (F + 1) + i, vi;
            if (index.TryGetValue(k, out vi)) return vi;
            float x, y, z;
            TileResult.Interp(bas, (double)i / F, (double)j / F, out x, out y, out z);
            float level = float.IsNaN(W[k]) ? Terrace(E[k], S) : W[k] - WaterDrop;
            bool lake = t.LakeAt(x, z);
            vi = w.Add(x, y + level, z, 0, 1, 0, level - Terrace(E[k], S), lake ? 1f : 0f);
            index[k] = vi;
            return vi;
        }

        /// <summary>Cuts the ground's triangles along the terrace lines and writes the pieces.</summary>
        sealed class Cutter
        {
            public MeshData M;
            readonly TileResult t; readonly float[] bas, E; readonly int F; readonly float S;
            // a piece being cut: grid place (i, j) and height of each corner
            float[] pi = new float[16], pj = new float[16], pe = new float[16], qi = new float[16], qj = new float[16], qe = new float[16];
            int pn;

            public Cutter(TileResult t, float[] bas, float[] E, int F, float S) { this.t = t; this.bas = bas; this.E = E; this.F = F; this.S = S; }

            float At(int i, int j) { return E[j * (F + 1) + i]; }

            /// <summary>True when the whole cell lies on the flat of one terrace.</summary>
            public bool Flat(int i, int j, out float level)
            {
                float a = At(i, j), b = At(i + 1, j), c = At(i, j + 1), d = At(i + 1, j + 1);
                float lo = Math.Min(Math.Min(a, b), Math.Min(c, d)), hi = Math.Max(Math.Max(a, b), Math.Max(c, d));
                float k = (float)Math.Floor(lo / S);
                level = k * S;
                return hi < (k + 1f - Bank) * S;
            }

            int Vert(float gi, float gj, float y, float nx, float ny, float nz, float ramp, float isRamp, float level)
            {
                float x, by, z;
                TileResult.Interp(bas, gi / F, gj / F, out x, out by, out z);
                int v = M.Add(x, by + y, z, nx, ny, nz, gi / F, gj / F);
                M.X.Add(ramp); M.X.Add(isRamp); M.X.Add(level); M.X.Add(0);
                M.Y.Add(0); M.Y.Add(0); M.Y.Add(0); M.Y.Add(0);
                return v;
            }

            public void Rect(int i0, int j0, int i1, int j1, float level)
            {
                float par = Parity(level);
                int a = Vert(i0, j0, level, 0, 1, 0, 0, 0, par), b = Vert(i1, j0, level, 0, 1, 0, 0, 0, par), c = Vert(i0, j1, level, 0, 1, 0, 0, 0, par), d = Vert(i1, j1, level, 0, 1, 0, 0, 0, par);
                M.Tri(a, b, c, 0, 1, 0); M.Tri(b, d, c, 0, 1, 0);
            }

            float Parity(float level) { return Math.Abs((float)Math.Round(level / S)) % 2f; }

            /// <summary>Keep the part of the piece where the height is at least lo (keepAbove) or at most hi.</summary>
            void Clip(float bound, bool keepAbove)
            {
                int n = 0;
                for (int a = 0; a < pn; a++)
                {
                    int b = (a + 1) % pn;
                    bool ina = keepAbove ? pe[a] >= bound : pe[a] <= bound, inb = keepAbove ? pe[b] >= bound : pe[b] <= bound;
                    if (ina) { qi[n] = pi[a]; qj[n] = pj[a]; qe[n] = pe[a]; n++; }
                    if (ina != inb)
                    {
                        float f = (bound - pe[a]) / (pe[b] - pe[a]);
                        qi[n] = pi[a] + (pi[b] - pi[a]) * f; qj[n] = pj[a] + (pj[b] - pj[a]) * f; qe[n] = bound; n++;
                    }
                }
                float[] s;
                s = pi; pi = qi; qi = s; s = pj; pj = qj; qj = s; s = pe; pe = qe; qe = s;
                pn = n;
            }

            readonly float[] ti = new float[3], tj = new float[3], te = new float[3];

            public void Tri(int ai, int aj, int bi, int bj, int ci, int cj)
            {
                ti[0] = ai; tj[0] = aj; te[0] = At(ai, aj); ti[1] = bi; tj[1] = bj; te[1] = At(bi, bj); ti[2] = ci; tj[2] = cj; te[2] = At(ci, cj);
                float lo = Math.Min(te[0], Math.Min(te[1], te[2])), hi = Math.Max(te[0], Math.Max(te[1], te[2]));
                int k0 = (int)Math.Floor(lo / S), k1 = (int)Math.Floor(hi / S);
                if (k1 - k0 > 400) k1 = k0 + 400;
                // the slope of the land across this triangle (height gained per metre east and north)
                float x0, y0, z0, x1, y1, z1, x2, y2, z2;
                TileResult.Interp(bas, ti[0] / F, tj[0] / F, out x0, out y0, out z0);
                TileResult.Interp(bas, ti[1] / F, tj[1] / F, out x1, out y1, out z1);
                TileResult.Interp(bas, ti[2] / F, tj[2] / F, out x2, out y2, out z2);
                float ux = x1 - x0, uz = z1 - z0, vx = x2 - x0, vz = z2 - z0, de1 = te[1] - te[0], de2 = te[2] - te[0];
                float det = ux * vz - uz * vx;
                gradX = gradZ = 0;
                if (Math.Abs(det) > 1e-9f) { gradX = (de1 * vz - de2 * uz) / det; gradZ = (ux * de2 - vx * de1) / det; }
                for (int k = k0; k <= k1; k++)
                {
                    float flatTop = (k + 1f - Bank) * S;
                    // the flat of terrace k
                    Load(); Clip(k * S, true); if (pn >= 3) Clip(flatTop, false);
                    if (pn >= 3) Emit(k * S, false, flatTop);
                    // and its bank up to the next, a curve drawn in a few strips
                    for (int q = 0; q < BankStrips; q++)
                    {
                        Load(); Clip(flatTop + Bank * S * q / BankStrips, true); if (pn >= 3) Clip(flatTop + Bank * S * (q + 1) / BankStrips, false);
                        if (pn >= 3) Emit(k * S, true, flatTop);
                    }
                }
            }

            float gradX, gradZ;

            void Load() { pn = 3; for (int q = 0; q < 3; q++) { pi[q] = ti[q]; pj[q] = tj[q]; pe[q] = te[q]; } }

            void Emit(float level, bool bank, float flatTop)
            {
                float par = Parity(level);
                int first = -1, prev = -1;
                for (int q = 0; q < pn; q++)
                {
                    float r = bank ? Math.Max(0f, Math.Min(1f, (pe[q] - flatTop) / (Bank * S))) : 0f;
                    // the surface turns smoothly: flat where the bank meets a terrace, steepest half way up
                    float steep = bank ? 6f * r * (1f - r) / Bank : 0f;
                    float nx = -gradX * steep, nz = -gradZ * steep, len = (float)Math.Sqrt(nx * nx + nz * nz + 1f);
                    int v = Vert(pi[q], pj[q], level + r * r * (3f - 2f * r) * S, nx / len, 1f / len, nz / len, r, bank ? 1 : 0, par);
                    if (q == 0) first = v;
                    else if (q >= 2) M.Tri(first, prev, v, 0, 1, 0);
                    prev = v;
                }
            }

            readonly List<float> cuts = new List<float>();

            /// <summary>A curtain hanging from the ground's edge between two grid points, facing (ox, oz) in grid terms: hides hairline gaps to the neighbours.</summary>
            public void Skirt(int ai, int aj, int bi, int bj, int ox, int oz, float deep)
            {
                float ea = At(ai, aj), eb = At(bi, bj);
                cuts.Clear(); cuts.Add(0); cuts.Add(1);
                if (ea != eb)
                {
                    float lo = Math.Min(ea, eb), hi = Math.Max(ea, eb);
                    int k0 = (int)Math.Floor(lo / S), k1 = Math.Min(k0 + 400, (int)Math.Floor(hi / S));
                    for (int k = k0; k <= k1 + 1; k++)
                        for (int h = 0; h < BankStrips; h++)
                        {
                            float bound = (k + 1f - Bank + Bank * h / BankStrips) * S;
                            if (bound > lo && bound < hi) cuts.Add((bound - ea) / (eb - ea));
                        }
                    cuts.Sort();
                }
                float nx = ox, nz = -oz;
                for (int q = 0; q + 1 < cuts.Count; q++)
                {
                    float f0 = cuts[q], f1 = cuts[q + 1];
                    float e0 = ea + (eb - ea) * f0, e1 = ea + (eb - ea) * f1;
                    float y0 = Terrace(e0, S), y1 = Terrace(e1, S);
                    float gi0 = ai + (bi - ai) * f0, gj0 = aj + (bj - aj) * f0, gi1 = ai + (bi - ai) * f1, gj1 = aj + (bj - aj) * f1;
                    int a = Vert(gi0, gj0, y0, nx, 0, nz, 0.5f, 1, 0), b = Vert(gi1, gj1, y1, nx, 0, nz, 0.5f, 1, 0);
                    int c = Vert(gi0, gj0, y0 - deep, nx, 0, nz, 0.5f, 1, 0), d = Vert(gi1, gj1, y1 - deep, nx, 0, nz, 0.5f, 1, 0);
                    M.Tri(a, b, c, nx, 0, nz); M.Tri(b, d, c, nx, 0, nz);
                }
            }
        }

        // ------------------------------------------------------------ faces of the shared block shader (EarthVoxel.shader)

        /// <summary>
        /// One flat rectangle of block faces. Corners in order: (u0,v0) (u1,v0) (u0,v1) (u1,v1) of the block
        /// coordinates the shader shades by. col2, kind, seed, f, p, rows, shift: see EarthVoxel.shader.
        /// </summary>
        public static void Quad(MeshData m, float[] p, float nx, float ny, float nz, float u0, float v0, float u1, float v1,
            uint col, uint col2 = 0, float kind = 0, float seed = 0, float f = 0, float bay = 0, float rows = 0, float shift = 0)
        {
            int a = m.Count;
            for (int k = 0; k < 4; k++)
            {
                m.Add(p[k * 3], p[k * 3 + 1], p[k * 3 + 2], nx, ny, nz, (k & 1) == 0 ? u0 : u1, k < 2 ? v0 : v1);
                m.X.Add(col); m.X.Add(col2); m.X.Add(kind); m.X.Add(seed);
                m.Y.Add(f); m.Y.Add(bay); m.Y.Add(rows); m.Y.Add(shift);
            }
            m.Tri(a, a + 1, a + 2, nx, ny, nz);
            m.Tri(a + 1, a + 3, a + 2, nx, ny, nz);
        }

        static readonly uint[] Panes = { 0x35506a, 0x2c4650, 0x4a4234, 0x232e38, 0x47708c, 0x3a5a48, 0x50586a, 0x2e3e5e };
        [ThreadStatic] static float[] quadTL;
        static float[] quad { get { return quadTL ?? (quadTL = new float[12]); } }

        // ------------------------------------------------------------ buildings

        /// <summary>
        /// One building (or part of one) as blocks: its outline filled into the square's columns, walls straight up
        /// with windows drawn block by block, and a stepped roof. rings: the outline and its holes as u, v pairs
        /// (0..1 across the square). top, bottom: tile-local heights. floating: the bottom is in the air (a part
        /// resting on another).
        /// </summary>
        public static void Building(TileResult t, MeshData walls, MeshData roofs, List<double[]> rings, float top, float bottom, bool floating, Look k, uint hash, double floors)
        {
            int N = t.VN; float B = t.VB;
            double minU = 1e9, minV = 1e9, maxU = -1e9, maxV = -1e9, su = 0, sv = 0; int sn = 0;
            foreach (double[] r in rings)
                for (int i = 0; i < r.Length; i += 2)
                {
                    if (r[i] < minU) minU = r[i]; if (r[i] > maxU) maxU = r[i];
                    if (r[i + 1] < minV) minV = r[i + 1]; if (r[i + 1] > maxV) maxV = r[i + 1];
                    if (r == rings[0]) { su += r[i]; sv += r[i + 1]; sn++; }
                }
            int i0 = (int)Math.Floor(minU * N) - 1, i1 = (int)Math.Ceiling(maxU * N) + 1, j0 = (int)Math.Floor(minV * N) - 1, j1 = (int)Math.Ceiling(maxV * N) + 1;
            int W = i1 - i0, H = j1 - j0;
            if (W <= 0 || H <= 0 || W > 2000 || H > 2000) return;
            var inside = new bool[W * H];
            int cells = 0;
            var xs = new List<double>();
            for (int j = 1; j < H - 1; j++)
            {
                double v = (j0 + j + 0.5) / N;
                xs.Clear();
                foreach (double[] r in rings)
                    for (int a = 0, n = r.Length / 2, b = n - 1; a < n; b = a, a++)
                    {
                        double va = r[a * 2 + 1], vb = r[b * 2 + 1];
                        if ((va > v) == (vb > v)) continue;
                        xs.Add(r[a * 2] + (v - va) / (vb - va) * (r[b * 2] - r[a * 2]));
                    }
                xs.Sort();
                for (int q = 0; q + 1 < xs.Count; q += 2)
                {
                    int a = (int)Math.Ceiling(xs[q] * N - 0.5) - i0, b = (int)Math.Ceiling(xs[q + 1] * N - 0.5) - i0;
                    for (int i = Math.Max(a, 1); i < b && i < W - 1; i++) if (!inside[j * W + i]) { inside[j * W + i] = true; cells++; }
                }
            }
            if (cells == 0)
            {
                // smaller than a block: it still gets one
                int ci = (int)Math.Floor(su / sn * N) - i0, cj = (int)Math.Floor(sv / sn * N) - j0;
                if (ci < 1 || cj < 1 || ci >= W - 1 || cj >= H - 1) return;
                inside[cj * W + ci] = true; cells = 1;
            }

            // the ground under it
            int gMin = int.MaxValue, gMax = int.MinValue; long gSum = 0;
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    if (!inside[j * W + i]) continue;
                    int ci = Math.Min(N - 1, Math.Max(0, i0 + i)), cj = Math.Min(N - 1, Math.Max(0, j0 + j));
                    int g = t.VTop[cj * N + ci];
                    if (t.VWat != null && t.VWat[cj * N + ci] != Dry) g = t.VWat[cj * N + ci];
                    if (g < gMin) gMin = g; if (g > gMax) gMax = g;
                    gSum += g;
                }
            float bx, by, bz;
            TileResult.Interp(t.VBase, su / sn, sv / sn, out bx, out by, out bz);
            int foot = (int)Math.Round((double)gSum / cells);
            int topI = (int)Math.Round((top - by) / B);
            int botI = floating ? (int)Math.Round((bottom - by) / B) : gMin - 1;
            if (topI < gMax + 2) topI = gMax + 2;
            if (botI >= topI) botI = gMin - 1;
            if (floating && botI < foot) { botI = gMin - 1; floating = false; }
            int footRow = floating ? botI : foot;

            // how far each block is from the edge of the outline (1 on the edge itself)
            var dist = new int[W * H];
            int deepest = 0;
            bool gableX = W > H;      // a gable roof's ridge runs along the longer side
            int shape = k.Struct != BK.StNone ? BK.ShFlat : k.RoofShape;
            bool gable = shape == BK.ShGable || shape == BK.ShGableAcross;
            for (int pass = 1; pass < 64; pass++)
            {
                bool any = false;
                for (int j = 1; j < H - 1; j++)
                    for (int i = 1; i < W - 1; i++)
                    {
                        int c = j * W + i;
                        if (!inside[c] || dist[c] != 0) continue;
                        bool edge;
                        if (gable) edge = gableX ? (Open(inside, dist, c - W, pass) || Open(inside, dist, c + W, pass)) : (Open(inside, dist, c - 1, pass) || Open(inside, dist, c + 1, pass));
                        else edge = Open(inside, dist, c - 1, pass) || Open(inside, dist, c + 1, pass) || Open(inside, dist, c - W, pass) || Open(inside, dist, c + W, pass);
                        if (edge) { dist[c] = pass; any = true; deepest = pass; }
                    }
                if (!any) break;
            }
            for (int c = 0; c < W * H; c++) if (inside[c] && dist[c] == 0) dist[c] = deepest + 1;

            uint s = hash * 2654435761u + 12345u; if (s == 0) s = 1;
            int body = topI - footRow;
            int layers = 0;
            if (shape != BK.ShFlat && deepest >= 2)
            {
                layers = shape == BK.ShPyramid ? deepest - 1 : shape == BK.ShMansard ? Math.Min(2, deepest - 1) : Math.Min(k.Cat == BK.CatHouse ? 4 : 3, deepest - 1);
                layers = Math.Max(0, Math.Min(layers, body - 2));
            }
            int wallTop = topI - layers;
            // per block: how high its top is
            var hgt = new int[W * H];
            bool parapet = layers == 0 && shape == BK.ShFlat && deepest >= 3 && k.Struct == BK.StNone && body >= 3;
            for (int c = 0; c < W * H; c++)
            {
                if (!inside[c]) { hgt[c] = int.MinValue; continue; }
                if (layers > 0) hgt[c] = wallTop + Math.Min(dist[c] - 1, layers);
                else hgt[c] = parapet && dist[c] > 1 ? topI - 1 : topI;
            }
            // things on a flat roof: a plant room or two, stepping up from the middle
            if (parapet && deepest >= 4 && k.Cat != BK.CatHouse)
            {
                int boxes = 1 + (int)(Next(ref s) % 2);
                for (int b = 0; b < boxes; b++)
                {
                    int bw = 2 + (int)(Next(ref s) % 3), bh = 2 + (int)(Next(ref s) % 3), up = 1 + (int)(Next(ref s) % 2);
                    int ci = 1 + (int)(Next(ref s) % (uint)Math.Max(1, W - 2 - bw)), cj = 1 + (int)(Next(ref s) % (uint)Math.Max(1, H - 2 - bh));
                    bool fits = true;
                    for (int j = cj; j < cj + bh && fits; j++) for (int i = ci; i < ci + bw; i++) if (j >= H || i >= W || dist[j * W + i] < 3) { fits = false; break; }
                    if (!fits) continue;
                    for (int j = cj; j < cj + bh; j++) for (int i = ci; i < ci + bw; i++) hgt[j * W + i] = topI - 1 + up + 1;
                }
            }

            // what the walls say to the shader
            float seed = (hash % 9973u) * 0.1f;
            float kind = 1;
            if (k.Struct != BK.StNone || k.Win == BK.WNone) kind = 0;
            else if (k.Mat == BK.Glass || k.Win == BK.WCurtain || k.Win == BK.WRibbon) kind = 3;
            int rows = wallTop - footRow;
            float F = Math.Max(2, Math.Min(4, (int)Math.Round(rows / Math.Max(1.0, floors))));
            float bayBlocks = Math.Max(2, Math.Min(4, (int)Math.Round(k.BayReal / Geo.Scale / B + 0.6)));
            float shift = Next(ref s) % 4;
            uint wallCol = k.Wall, roofCol = k.RoofCol, pane = Panes[(k.Glass + (int)(hash >> 5 & 1)) % Panes.Length];
            if (k.Struct != BK.StNone) roofCol = wallCol;

            // ---- tops, equal neighbours joined
            var seen = new bool[W * H];
            for (int j = 1; j < H - 1; j++)
                for (int i = 1; i < W - 1; i++)
                {
                    int c = j * W + i;
                    if (!inside[c] || seen[c]) continue;
                    int h = hgt[c], w = 1, hh = 1;
                    while (i + w < W - 1 && inside[c + w] && !seen[c + w] && hgt[c + w] == h) w++;
                    for (; j + hh < H - 1; hh++)
                    {
                        int r = c + hh * W, q = 0;
                        for (; q < w; q++) if (!inside[r + q] || seen[r + q] || hgt[r + q] != h) break;
                        if (q < w) break;
                    }
                    for (int b = 0; b < hh; b++) for (int a = 0; a < w; a++) seen[c + b * W + a] = true;
                    Corner(t, i0 + i, j0 + j, h, 0); Corner(t, i0 + i + w, j0 + j, h, 1); Corner(t, i0 + i, j0 + j + hh, h, 2); Corner(t, i0 + i + w, j0 + j + hh, h, 3);
                    Quad(roofs, quad, 0, 1, 0, i0 + i, j0 + j, i0 + i + w, j0 + j + hh, roofCol, 0, 0, seed + 1);
                    if (floating)
                    {
                        Corner(t, i0 + i, j0 + j, botI, 0); Corner(t, i0 + i + w, j0 + j, botI, 1); Corner(t, i0 + i, j0 + j + hh, botI, 2); Corner(t, i0 + i + w, j0 + j + hh, botI, 3);
                        Quad(roofs, quad, 0, -1, 0, i0 + i, j0 + j, i0 + i + w, j0 + j + hh, wallCol, 0, 0, seed + 2);
                    }
                }

            // ---- upright faces: outer walls, and the steps of the roof
            for (int dir = 0; dir < 2; dir++)
            {
                int A = dir == 0 ? W : H, Bn = dir == 0 ? H : W;
                for (int a = 1; a < A; a++)
                {
                    int runStart = -1, runHi = 0, runLo = 0, runSign = 0;
                    for (int b = 0; b <= Bn; b++)
                    {
                        int hi = 0, lo = 0, sign = 0;
                        if (b < Bn)
                        {
                            int here = dir == 0 ? hgt[b * W + a] : hgt[a * W + b], back = dir == 0 ? hgt[b * W + a - 1] : hgt[(a - 1) * W + b];
                            if (back > here) { hi = back; lo = here == int.MinValue ? botI : here; sign = 1; }
                            else if (here > back) { hi = here; lo = back == int.MinValue ? botI : back; sign = -1; }
                        }
                        if (sign != runSign || hi != runHi || lo != runLo)
                        {
                            if (runSign != 0)
                            {
                                float nx = dir == 0 ? runSign : 0, nz = dir == 0 ? 0 : -runSign;
                                int ia = i0 + (dir == 0 ? a : runStart), ja = j0 + (dir == 0 ? runStart : a), ib = i0 + (dir == 0 ? a : b), jb = j0 + (dir == 0 ? b : a);
                                float al0 = dir == 0 ? ja : ia, al1 = dir == 0 ? jb : ib;
                                // the part of the face under the eaves is wall, the rest roof
                                int split = Math.Max(runLo, Math.Min(runHi, runLo == botI ? wallTop : runLo));
                                if (split > runLo)
                                {
                                    Corner(t, ia, ja, split, 0); Corner(t, ib, jb, split, 1); Corner(t, ia, ja, runLo, 2); Corner(t, ib, jb, runLo, 3);
                                    Quad(walls, quad, nx, 0, nz, al0, split - footRow, al1, runLo - footRow, wallCol, pane, kind, seed + dir * 3 + runSign, F, bayBlocks, rows, shift);
                                }
                                if (runHi > split)
                                {
                                    Corner(t, ia, ja, runHi, 0); Corner(t, ib, jb, runHi, 1); Corner(t, ia, ja, split, 2); Corner(t, ib, jb, split, 3);
                                    Quad(roofs, quad, nx, 0, nz, al0, runHi, al1, split, layers > 0 ? roofCol : wallCol, 0, 0, seed + 4 + dir);
                                }
                            }
                            runStart = b; runHi = hi; runLo = lo; runSign = sign;
                        }
                    }
                }
            }
        }

        static bool Open(bool[] inside, int[] dist, int c, int pass) { return !inside[c] || (dist[c] != 0 && dist[c] < pass); }

        static uint Next(ref uint s) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s >> 4; }

        /// <summary>Corner i, j of the square's column grid at a height in blocks, into slot k of the scratch quad.</summary>
        static void Corner(TileResult t, int i, int j, int h, int k)
        {
            float x, y, z;
            TileResult.Interp(t.VBase, (double)i / t.VN, (double)j / t.VN, out x, out y, out z);
            quad[k * 3] = x; quad[k * 3 + 1] = y + h * t.VB; quad[k * 3 + 2] = z;
        }
    
        // ------------------------------------------------------------ trees

        static readonly uint[] LeafCol =
        {
            0x2f5d3a, 0x2b5a40, 0x3f6b3a, 0x4a7a3a, 0x4f8a34, 0x5a9a38, 0x7aab46, 0x2f5a3c,
            0x5a9440, 0x6a8f48, 0x7a9a4a, 0x6a8f70, 0x2f7a34, 0x7a8a50,
        };
        static readonly uint[] BarkCol =
        {
            0x5a4030, 0x5a4030, 0x6b4a2e, 0x7a5236, 0x5e4630, 0x6b4a2e, 0xd8d4c8, 0x5a4636,
            0x8a7458, 0x7a6248, 0x6b5438, 0xb8a890, 0x5e4a36, 0x6b5a3e,
        };

        static uint Tinted(uint c, uint tint, float k)
        {
            float r = ((c >> 16) & 255) * ((tint >> 16) & 255) / 128f * k, g = ((c >> 8) & 255) * ((tint >> 8) & 255) / 128f * k, b = (c & 255) * (tint & 255) / 128f * k;
            // calmer than the paint box: leaves a little greyer and darker, or the bright look turns them neon
            float grey = (r + g + b) / 3f;
            r = (r + (grey - r) * 0.3f) * 0.8f; g = (g + (grey - g) * 0.3f) * 0.8f; b = (b + (grey - b) * 0.3f) * 0.8f;
            return ((uint)Math.Min(255f, r) << 16) | ((uint)Math.Min(255f, g) << 8) | (uint)Math.Min(255f, b);
        }

        /// <summary>
        /// A faceted ring of faces between two levels: 'sides' flat faces round (x0, z0) with radius r0 at height y0,
        /// up to (x1, z1) with radius r1 at y1 (a radius of nothing makes a point). Every face is one plain colour
        /// with its own slight shade.
        /// </summary>
        static void Facets(MeshData m, float x0, float y0, float z0, float r0, float x1, float y1, float z1, float r1, int sides, float turn, uint col, float kind, float seed, bool lid, bool floor)
        {
            float[] p = quad;
            sides += 4;      // rounder
            float run = r0 - r1, riseY = y1 - y0, nl = (float)Math.Sqrt(riseY * riseY + run * run);
            float outw = nl > 1e-6f ? riseY / nl : 0, up = nl > 1e-6f ? run / nl : 1;
            for (int k = 0; k < sides; k++)
            {
                double a0 = turn + k * 2 * Math.PI / sides, a1 = turn + (k + 1) * 2 * Math.PI / sides;
                float c0 = (float)Math.Cos(a0), s0 = (float)Math.Sin(a0), c1 = (float)Math.Cos(a1), s1 = (float)Math.Sin(a1);
                p[0] = x1 + c0 * r1; p[1] = y1; p[2] = z1 + s0 * r1; p[3] = x1 + c1 * r1; p[4] = y1; p[5] = z1 + s1 * r1;
                p[6] = x0 + c0 * r0; p[7] = y0; p[8] = z0 + s0 * r0; p[9] = x0 + c1 * r0; p[10] = y0; p[11] = z0 + s1 * r0;
                float mx = (c0 + c1) * 0.5f, mz = (s0 + s1) * 0.5f;
                Quad(m, p, mx * outw, up, mz * outw, 0, 0, 0, 0, col, 0, kind, seed);
                // each corner looks straight out from the middle, so light rolls round the shape instead of breaking at every face
                int o = (m.Count - 4) * 3;
                for (int q = 0; q < 4; q++)
                {
                    float c = (q & 1) == 0 ? c0 : c1, sn = (q & 1) == 0 ? s0 : s1;
                    m.N[o + q * 3] = c * outw; m.N[o + q * 3 + 1] = up; m.N[o + q * 3 + 2] = sn * outw;
                }
                if (lid && r1 > 1e-4f)
                {
                    p[0] = x1; p[1] = y1; p[2] = z1; p[3] = x1 + c0 * r1; p[4] = y1; p[5] = z1 + s0 * r1;
                    p[6] = x1 + c1 * r1; p[7] = y1; p[8] = z1 + s1 * r1; p[9] = p[6]; p[10] = p[7]; p[11] = p[8];
                    Quad(m, p, 0, 1, 0, 0, 0, 0, 0, col, 0, kind, seed);
                }
                if (floor && r0 > 1e-4f)
                {
                    p[0] = x0; p[1] = y0; p[2] = z0; p[3] = x0 + c0 * r0; p[4] = y0; p[5] = z0 + s0 * r0;
                    p[6] = x0 + c1 * r0; p[7] = y0; p[8] = z0 + s1 * r0; p[9] = p[6]; p[10] = p[7]; p[11] = p[8];
                    Quad(m, p, 0, -1, 0, 0, 0, 0, 0, col, 0, kind, seed);
                }
            }
        }

        static float Rnd(ref uint s) { return (Next(ref s) % 10000u) / 10000f; }

        /// <summary>
        /// Every tree of the square as a chunky faceted shape, by its kind: a cut-gem crown on a trunk, tiers of cones
        /// for firs, a slim spindle for cypress, a parasol for palms. Each tree has its own turn, lean, size and green.
        /// </summary>
        public static void Trees(TileResult t)
        {
            var m = new MeshData { X = new List<float>(), Y = new List<float>() };
            t.Trees = m;
            if (t.TreeSpots == null) return;
            foreach (TreeSpot sp in t.TreeSpots)
            {
                double u = sp.X / t.Size + 0.5, v = 0.5 - sp.Z / t.Size;
                if (u < 0 || v < 0 || u > 1 || v > 1) continue;
                float x, g, z, wy;
                t.Bed(u, v, out x, out g, out z);
                if (t.WaterAt(u, v, out wy) && wy > g) continue;
                uint s = (uint)(sp.X * 913f + 400000f) * 73856093u ^ (uint)(sp.Z * 771f + 400000f) * 19349663u ^ (uint)(sp.Rand * 65535f) * 83492791u; if (s == 0) s = 1;
                Next(ref s); Next(ref s);
                float H = Math.Max(1.2f, sp.Height);
                float seed = (s % 9973u) * 0.1f;
                int kind = sp.Species;
                uint leaf = Tinted(LeafCol[kind % LeafCol.Length], sp.Tint, 0.9f + 0.25f * Rnd(ref s));
                uint bark = BarkCol[kind % BarkCol.Length];
                float wide = Math.Max(0.6f, Math.Min(1.5f, sp.Width));
                float turn = Rnd(ref s) * 6.2832f;
                g -= 0.15f;       // the foot goes a little into the ground, so it stands firm on a bank
                if (kind == TreeSpecies.Scrub)
                {
                    float R = H * 0.42f * wide;
                    Facets(m, x, g, z, R * 0.7f, x, g + H * 0.35f, z, R, 6, turn, leaf, 2, seed, false, false);
                    Facets(m, x, g + H * 0.35f, z, R, x + (Rnd(ref s) - 0.5f) * R * 0.4f, g + H * 0.75f, z + (Rnd(ref s) - 0.5f) * R * 0.4f, R * 0.4f, 6, turn, leaf, 2, seed, true, false);
                }
                else if (kind == TreeSpecies.Spruce || kind == TreeSpecies.Fir)
                {
                    float R = Math.Min(2.6f, H * 0.2f * wide), bare = H * 0.1f;
                    Facets(m, x, g, z, H * 0.035f, x, g + bare + 0.3f, z, H * 0.03f, 5, turn, bark, 0, seed, false, false);
                    int tiers = H > 5 ? 3 : 2;
                    float y = g + bare, span = (H - bare) / tiers;
                    for (int k = 0; k < tiers; k++)
                    {
                        float r = R * (1f - 0.27f * k), top = k == tiers - 1 ? 0f : r * 0.42f;
                        Facets(m, x, y, z, r, x, y + span * (k == tiers - 1 ? 1f : 1.25f), z, top, 6, turn + k * 0.5f, leaf, 2, seed, false, true);
                        y += span;
                    }
                }
                else if (kind == TreeSpecies.Cypress)
                {
                    float R = Math.Max(0.3f, H * 0.085f * wide);
                    Facets(m, x, g, z, H * 0.03f, x, g + H * 0.1f, z, H * 0.03f, 5, turn, bark, 0, seed, false, false);
                    Facets(m, x, g + H * 0.07f, z, R * 0.55f, x, g + H * 0.35f, z, R, 6, turn, leaf, 2, seed, false, true);
                    Facets(m, x, g + H * 0.35f, z, R, x, g + H * 0.75f, z, R * 0.7f, 6, turn, leaf, 2, seed, false, false);
                    Facets(m, x, g + H * 0.75f, z, R * 0.7f, x, g + H, z, 0, 6, turn, leaf, 2, seed, false, false);
                }
                else if (kind == TreeSpecies.Palm || kind == TreeSpecies.DatePalm)
                {
                    float lx = (Rnd(ref s) - 0.5f) * H * 0.18f, lz = (Rnd(ref s) - 0.5f) * H * 0.18f;      // palms lean
                    Facets(m, x, g, z, H * 0.035f, x + lx, g + H * 0.9f, z + lz, H * 0.025f, 5, turn, bark, 0, seed, false, false);
                    float R = Math.Min(2.2f, H * 0.3f * wide);
                    Facets(m, x + lx, g + H * 0.8f, z + lz, R, x + lx, g + H, z + lz, R * 0.12f, 8, turn, leaf, 2, seed, true, true);
                }
                else
                {
                    // a crown like a cut gem on a trunk; umbrella kinds (stone pine, acacia) carry it high and flat
                    bool flat = kind == TreeSpecies.StonePine || kind == TreeSpecies.Acacia;
                    bool tall = kind == TreeSpecies.Eucalyptus || kind == TreeSpecies.Birch || kind == TreeSpecies.Pine;
                    float th = H * (flat ? 0.62f : tall ? 0.48f : 0.34f);
                    float R = Math.Min(3.2f, H * (flat ? 0.42f : tall ? 0.21f : 0.33f) * wide);
                    float ch = H - th;
                    int sides = 6 + (int)(Next(ref s) % 3);
                    float lx = (Rnd(ref s) - 0.5f) * R * 0.5f, lz = (Rnd(ref s) - 0.5f) * R * 0.5f;       // the crown sits a little off the trunk
                    float cx = x + lx * 0.5f, cz = z + lz * 0.5f;
                    Facets(m, x, g, z, H * 0.045f, cx, g + th + ch * 0.2f, cz, H * 0.03f, 5, turn, bark, 0, seed, false, false);
                    float y0 = g + th - ch * 0.08f, y1 = g + th + ch * (flat ? 0.3f : 0.34f), y2 = g + th + ch * (flat ? 0.6f : 0.72f), y3 = g + H;
                    float r1 = R * (0.92f + 0.16f * Rnd(ref s)), r2 = R * (flat ? 0.9f : 0.74f) * (0.9f + 0.2f * Rnd(ref s));
                    Facets(m, cx, y0, cz, R * (flat ? 0.45f : 0.5f), cx, y1, cz, r1, sides, turn, leaf, 2, seed, false, true);
                    Facets(m, cx, y1, cz, r1, cx + lx * 0.5f, y2, cz + lz * 0.5f, r2, sides, turn, leaf, 2, seed, false, false);
                    Facets(m, cx + lx * 0.5f, y2, cz + lz * 0.5f, r2, x + lx, y3, z + lz, r2 * (flat ? 0.5f : 0.36f), sides, turn, leaf, 2, seed, true, false);
                }
            }
        }

        // ------------------------------------------------------------ any mesh into blocks

        /// <summary>
        /// Rebuild a mesh out of blocks. Every block a triangle passes through is filled with that triangle's colour
        /// (colour: from the triangle's first vertex), hollows are closed, and the outside faces are drawn, equal
        /// neighbours joined. Blocks are bx, by, bz across, lined up on whole multiples from the mesh's own origin.
        /// from, to: only triangles whose first vertex lies in this range (a part of the mesh).
        /// </summary>
        public static void FromMesh(MeshData dst, IList<float> P, IList<int> I, Func<int, uint> colour, float bx, float by, float bz, float seed, int from = 0, int to = int.MaxValue, float kind = 0)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            bool any = false;
            for (int q = 0; q + 2 < I.Count; q += 3)
            {
                if (I[q] < from || I[q] >= to) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = I[q + k] * 3;
                    float x = P[v], y = P[v + 1], z = P[v + 2];
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                    if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
                }
                any = true;
            }
            if (!any) return;
            // too big to hold: use bigger blocks
            while ((double)((maxX - minX) / bx + 3) * ((maxY - minY) / by + 3) * ((maxZ - minZ) / bz + 3) > 9e7) { bx *= 2; by *= 2; bz *= 2; }
            int ox = (int)Math.Floor(minX / bx) - 1, oy = (int)Math.Floor(minY / by) - 1, oz = (int)Math.Floor(minZ / bz) - 1;
            int nx = (int)Math.Floor(maxX / bx) - ox + 2, ny = (int)Math.Floor(maxY / by) - oy + 2, nz = (int)Math.Floor(maxZ / bz) - oz + 2;
            var cell = new int[nx * ny * nz];      // 0 empty, colour + 1, or -1 for the closed-in hollow
            int sx = 1, sy = nx, sz = nx * ny;
            for (int q = 0; q + 2 < I.Count; q += 3)
            {
                if (I[q] < from || I[q] >= to) continue;
                int a = I[q] * 3, b = I[q + 1] * 3, c = I[q + 2] * 3;
                float ax = P[a] / bx - ox, ay = P[a + 1] / by - oy, az = P[a + 2] / bz - oz;
                float ux = P[b] / bx - ox - ax, uy = P[b + 1] / by - oy - ay, uz = P[b + 2] / bz - oz - az;
                float vx = P[c] / bx - ox - ax, vy = P[c + 1] / by - oy - ay, vz = P[c + 2] / bz - oz - az;
                float lu = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz), lv = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
                int n = Math.Max(1, (int)Math.Ceiling(Math.Max(lu, lv) / 0.45f));
                int val = (int)(colour(I[q]) & 0xffffff) + 1;
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n - i; j++)
                    {
                        float fu = (float)i / n, fv = (float)j / n;
                        int cx = (int)(ax + ux * fu + vx * fv), cy = (int)(ay + uy * fu + vy * fv), cz = (int)(az + uz * fu + vz * fv);
                        if (cx < 1) cx = 1; else if (cx > nx - 2) cx = nx - 2;
                        if (cy < 1) cy = 1; else if (cy > ny - 2) cy = ny - 2;
                        if (cz < 1) cz = 1; else if (cz > nz - 2) cz = nz - 2;
                        cell[cz * sz + cy * sy + cx] = val;
                    }
            }
            // what the outside can reach stays empty; the rest of the empty blocks are inside something
            var outside = new bool[cell.Length];
            var stack = new Stack<int>();
            stack.Push(0); outside[0] = true;
            while (stack.Count > 0)
            {
                int k = stack.Pop();
                int x = k % nx, y = k / nx % ny, z = k / sz;
                if (x > 0) Reach(cell, outside, stack, k - sx);
                if (x < nx - 1) Reach(cell, outside, stack, k + sx);
                if (y > 0) Reach(cell, outside, stack, k - sy);
                if (y < ny - 1) Reach(cell, outside, stack, k + sy);
                if (z > 0) Reach(cell, outside, stack, k - sz);
                if (z < nz - 1) Reach(cell, outside, stack, k + sz);
            }
            for (int k = 0; k < cell.Length; k++) if (cell[k] == 0 && !outside[k]) cell[k] = -1;
            outside = null;

            // faces, one direction and one layer at a time
            int[] dim = { nx, ny, nz }, step = { sx, sy, sz };
            float[] size = { bx, by, bz };
            int[] org = { ox, oy, oz };
            float[] p = quad;
            for (int d = 0; d < 3; d++)
            {
                // the two axes across the face: the second is "up" where there is one, so windows and rows read right
                int a = d == 0 ? 2 : 0, b = d == 1 ? 2 : 1;
                int na = dim[a], nb = dim[b];
                var mask = new int[na * nb];
                for (int sign = -1; sign <= 1; sign += 2)
                    for (int layer = 1; layer < dim[d] - 1; layer++)
                    {
                        bool some = false;
                        for (int jb = 0; jb < nb; jb++)
                            for (int ia = 0; ia < na; ia++)
                            {
                                int k = layer * step[d] + ia * step[a] + jb * step[b];
                                int v = cell[k];
                                mask[jb * na + ia] = v > 0 && cell[k + sign * step[d]] == 0 ? v : 0;
                                if (mask[jb * na + ia] != 0) some = true;
                            }
                        if (!some) continue;
                        float at = (layer + org[d] + (sign > 0 ? 1 : 0)) * size[d];
                        for (int jb = 0; jb < nb; jb++)
                            for (int ia = 0; ia < na; ia++)
                            {
                                int v = mask[jb * na + ia];
                                if (v == 0) continue;
                                int w = 1, h = 1;
                                while (ia + w < na && mask[jb * na + ia + w] == v) w++;
                                for (; jb + h < nb; h++)
                                {
                                    int r = (jb + h) * na + ia, q = 0;
                                    for (; q < w; q++) if (mask[r + q] != v) break;
                                    if (q < w) break;
                                }
                                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) mask[(jb + y) * na + ia + x] = 0;
                                for (int k = 0; k < 4; k++)
                                {
                                    float ca = (ia + ((k & 1) != 0 ? w : 0) + org[a]) * size[a], cb = (jb + (k >= 2 ? h : 0) + org[b]) * size[b];
                                    p[k * 3 + d] = at; p[k * 3 + a] = ca; p[k * 3 + b] = cb;
                                }
                                Quad(dst, p, d == 0 ? sign : 0, d == 1 ? sign : 0, d == 2 ? sign : 0, ia + org[a], jb + org[b], ia + org[a] + w, jb + org[b] + h,
                                    (uint)(v - 1), 0, kind, seed + layer * 0.61f + d * 7.3f + sign);
                            }
                    }
            }
        }

        static void Reach(int[] cell, bool[] outside, Stack<int> stack, int k)
        {
            if (outside[k] || cell[k] != 0) return;
            outside[k] = true; stack.Push(k);
        }

        /// <summary>A mesh coloured from a 16 x 16 swatch (texture coordinates point at a cell of 'palette') rebuilt in blocks.</summary>
        public static MeshData FromPalette(MeshData src, uint[] palette, float bx, float by, float bz, float seed)
        {
            var dst = new MeshData { X = new List<float>(), Y = new List<float>() };
            if (src == null || src.I.Count == 0) return dst;
            FromMesh(dst, src.P, src.I, v => palette[Math.Min(15, (int)(src.U[v * 2] * 16)) + 16 * Math.Min(15, (int)(src.U[v * 2 + 1] * 16))], bx, by, bz, seed);
            return dst;
        }

        /// <summary>A landmark model rebuilt in blocks, part by part (each part still settles on the ground by itself).</summary>
        public static LandmarkMesh Landmark(LandmarkMesh src, float block)
        {
            var dst = new MeshData { X = new List<float>(), Y = new List<float>() };
            var start = new int[src.Start.Length];
            MeshData sm = src.Mesh;
            for (int part = 0; part < src.Parts; part++)
            {
                start[part] = dst.Count;
                FromMesh(dst, sm.P, sm.I, v => src.Palette[Math.Min(15, (int)(sm.U[v * 2] * 16)) + 16 * Math.Min(15, (int)(sm.U[v * 2 + 1] * 16))], block, block, block, part * 17.3f, src.Start[part], src.Start[part + 1]);
            }
            start[src.Parts] = dst.Count;
            return new LandmarkMesh { Mesh = dst, Palette = src.Palette, Start = start, Stand = src.Stand };
        }
    }
}
