using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarsNeedsWater.Earth
{
    /// <summary>
    /// The layered look's helpers on the Unity side: turn block faces (Core/Voxel.cs) into a Unity mesh, rebuild an
    /// existing mesh out of small blocks, and the player's chunky figure.
    /// </summary>
    public static class VoxelMesh
    {
        /// <summary>Block faces as a Unity mesh for EarthVoxel.shader.</summary>
        public static Mesh ToMesh(MeshData d, string name)
        {
            int n = d.Count;
            var v = new Vector3[n]; var nrm = new Vector3[n]; var uv = new Vector2[n]; var u1 = new Vector4[n]; var u2 = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(d.P[i * 3], d.P[i * 3 + 1], d.P[i * 3 + 2]);
                nrm[i] = new Vector3(d.N[i * 3], d.N[i * 3 + 1], d.N[i * 3 + 2]);
                uv[i] = new Vector2(d.U[i * 2], d.U[i * 2 + 1]);
                u1[i] = new Vector4(d.X[i * 4], d.X[i * 4 + 1], d.X[i * 4 + 2], d.X[i * 4 + 3]);
                u2[i] = new Vector4(d.Y[i * 4], d.Y[i * 4 + 1], d.Y[i * 4 + 2], d.Y[i * 4 + 3]);
            }
            var mesh = new Mesh { name = name };
            if (n > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = v; mesh.normals = nrm; mesh.uv = uv;
            mesh.SetUVs(1, u1); mesh.SetUVs(2, u2);
            mesh.triangles = d.I.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        static uint Pack(Color c)
        {
            return ((uint)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255) << 16) | ((uint)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255) << 8) | (uint)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
        }

        /// <summary>A smooth mesh rebuilt out of blocks of the given size; colour gives each vertex its colour.</summary>
        public static Mesh Blocks(Mesh src, Func<Vector2, Color> colour, float block, float seed)
        {
            Vector3[] v = src.vertices; Vector2[] uv = src.uv; int[] tri = src.triangles;
            var p = new float[v.Length * 3];
            for (int i = 0; i < v.Length; i++) { p[i * 3] = v[i].x; p[i * 3 + 1] = v[i].y; p[i * 3 + 2] = v[i].z; }
            var d = new MeshData { X = new List<float>(), Y = new List<float>() };
            Voxel.FromMesh(d, p, tri, i => Pack(colour(i < uv.Length ? uv[i] : Vector2.zero)), block, block, block, seed);
            return ToMesh(d, src.name + " (blocks)");
        }

        // ------------------------------------------------------------ the player

        static void Box(MeshData m, float px, float x0, float y0, float z0, float x1, float y1, float z1, uint col, float seed)
        {
            var q = new float[12];
            // the six faces; block coordinates are the figure's own pixels, so every pixel has its own shade
            for (int f = 0; f < 6; f++)
            {
                int d = f / 2, sign = f % 2 == 0 ? -1 : 1;
                int a = d == 0 ? 2 : 0, b = d == 1 ? 2 : 1;
                float[] lo = { x0, y0, z0 }, hi = { x1, y1, z1 };
                for (int k = 0; k < 4; k++)
                {
                    q[k * 3 + d] = (sign > 0 ? hi[d] : lo[d]) * px;
                    q[k * 3 + a] = ((k & 1) != 0 ? hi[a] : lo[a]) * px;
                    q[k * 3 + b] = (k >= 2 ? hi[b] : lo[b]) * px;
                }
                Voxel.Quad(m, q, d == 0 ? sign : 0, d == 1 ? sign : 0, d == 2 ? sign : 0, lo[a], lo[b], hi[a], hi[b], col, 0, 0, seed + f * 3.1f + d);
            }
        }

        /// <summary>
        /// The player as a chunky little figure, 'height' tall with its middle at the origin, facing +z: a big
        /// round-eyed helmet, a short orange suit, stubby legs and a water tank on the back.
        /// </summary>
        public static Mesh Figure(float height)
        {
            float px = height / 32f;
            var m = new MeshData { X = new List<float>(), Y = new List<float>() };
            const uint suit = 0xe6733a, suitDark = 0xc25a26, boot = 0x2b3038, glove = 0xf0ebe0, helmet = 0xf4f1ea, rim = 0xd9d4c8, visor = 0x1f3550, shine = 0x7fb2d9,
                tank = 0x3f9bd1, tankCap = 0xe8e4da, strap = 0x4a515a;
            float y = -16f;
            // stubby legs and big boots
            Box(m, px, -5, y, -3, -0.6f, y + 3, 4, boot, 1); Box(m, px, 0.6f, y, -3, 5, y + 3, 4, boot, 2);
            Box(m, px, -4.4f, y + 3, -2.4f, -0.8f, y + 8, 2.4f, suitDark, 3); Box(m, px, 0.8f, y + 3, -2.4f, 4.4f, y + 8, 2.4f, suitDark, 4);
            // a short round body, belt, arms held a little out, mittens
            Box(m, px, -5.5f, y + 8, -3.5f, 5.5f, y + 17, 3.5f, suit, 5);
            Box(m, px, -4.5f, y + 17, -3, 4.5f, y + 19, 3, suit, 6);
            Box(m, px, -5.8f, y + 8, -3.8f, 5.8f, y + 10, 3.8f, strap, 7);
            Box(m, px, -8.5f, y + 11, -2, -5.5f, y + 17.5f, 2, suitDark, 8); Box(m, px, 5.5f, y + 11, -2, 8.5f, y + 17.5f, 2, suitDark, 9);
            Box(m, px, -9, y + 8.5f, -2.3f, -5.6f, y + 11, 2.3f, glove, 10); Box(m, px, 5.6f, y + 8.5f, -2.3f, 9, y + 11, 2.3f, glove, 11);
            // the water tank on the back
            Box(m, px, -3.5f, y + 9, -7.5f, 3.5f, y + 18, -3.5f, tank, 12);
            Box(m, px, -2, y + 18, -6.5f, 2, y + 19.5f, -4.5f, tankCap, 13);
            // a big helmet, stepped at the corners so it reads round, with a wide visor
            Box(m, px, -6, y + 19, -5, 6, y + 31, 5, helmet, 14);
            Box(m, px, -7, y + 21, -4, 7, y + 29, 4, helmet, 15);
            Box(m, px, -5, y + 20, -6, 5, y + 30, 6, helmet, 16);
            Box(m, px, -4.5f, y + 31, -3.5f, 4.5f, y + 32, 3.5f, rim, 17);
            Box(m, px, -4.2f, y + 22, 5.6f, 4.2f, y + 28, 6.5f, visor, 18);
            Box(m, px, -3.2f, y + 26, 6.3f, -1.2f, y + 27.2f, 6.7f, shine, 19);
            return ToMesh(m, "Player (blocks)");
        }
    }
}
