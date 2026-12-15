using Godot;
using System.Collections.Generic;

/// <summary>
/// Bakes an authored mesh into a height image, so a 3D model can arrive by the same road as an image: one bake,
/// then MapImport samples it. Triangles are rasterised in the XZ plane and their Y is interpolated by barycentric
/// weight, so a coarse mesh with big flat triangles still produces a smooth field rather than a grid of vertices.
/// No physics is involved, which matters because this world's terrain has no colliders.
/// </summary>
public static class MeshHeightBake
{
    /// <summary>Rasterise every visible MeshInstance3D under root into a grid covering size metres at res cells a side.</summary>
    public static float[,] Bake(Node root, float minX, float minZ, float size, int res)
    {
        var g = new float[res, res];
        var cnt = new int[res, res];
        for (int i = 0; i < res; i++) for (int j = 0; j < res; j++) g[i, j] = 0f;
        float cell = size / (res - 1);
        int tris = 0;
        void Walk(Node n)
        {
            // terrain only: a bake that also takes trees, stones and sticks turns every prop into a bump in the
            // height field, which is how the first bake got a 0.95 m disagreement at one sample.
            bool terrain = n.Name.ToString().StartsWith("Far_") || n.Name.ToString().StartsWith("Terrain") ||
                           (n.GetParent() != null && n.GetParent().Name.ToString().StartsWith("Terrain"));
            if (n is MeshInstance3D mi && terrain && mi.Mesh is ArrayMesh am && mi.IsVisibleInTree())
            {
                var xf = mi.GlobalTransform;
                for (int s = 0; s < am.GetSurfaceCount(); s++)
                {
                    var arr = am.SurfaceGetArrays(s);
                    if (arr.Count == 0) continue;
                    var verts = (Vector3[])arr[(int)Mesh.ArrayType.Vertex];
                    var idxV = arr[(int)Mesh.ArrayType.Index];
                    int[] idx = idxV.VariantType == Variant.Type.Nil ? null : idxV.AsInt32Array();
                    int n3 = idx != null ? idx.Length : verts.Length;
                    for (int t = 0; t + 2 < n3; t += 3)
                    {
                        Vector3 a = xf * verts[idx != null ? idx[t] : t];
                        Vector3 b = xf * verts[idx != null ? idx[t + 1] : t + 1];
                        Vector3 c = xf * verts[idx != null ? idx[t + 2] : t + 2];
                        Raster(g, cnt, a, b, c, minX, minZ, cell, res);
                        tris++;
                    }
                }
            }
            foreach (var ch in n.GetChildren()) Walk(ch);
        }
        Walk(root);
        // average the triangles that landed in each cell rather than keeping the highest: max turns a cliff
        // into a plateau and a valley into a shallow one. With a single triangle the average is that triangle.
        for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
            g[i, j] = cnt[i, j] > 0 ? g[i, j] / cnt[i, j] : float.NegativeInfinity;
        GD.Print($"OWSMAPBAKE tris={tris} res={res} size={size:F0}m cell={cell:F2}m");
        return g;
    }

    private static void Raster(float[,] g, int[,] cnt, Vector3 a, Vector3 b, Vector3 c, float minX, float minZ, float cell, int res)
    {
        float ax = (a.X - minX) / cell, az = (a.Z - minZ) / cell;
        float bx = (b.X - minX) / cell, bz = (b.Z - minZ) / cell;
        float cx = (c.X - minX) / cell, cz = (c.Z - minZ) / cell;
        int x0 = Mathf.Max(0, (int)Mathf.Floor(Mathf.Min(ax, Mathf.Min(bx, cx))));
        int x1 = Mathf.Min(res - 1, (int)Mathf.Ceil(Mathf.Max(ax, Mathf.Max(bx, cx))));
        int z0 = Mathf.Max(0, (int)Mathf.Floor(Mathf.Min(az, Mathf.Min(bz, cz))));
        int z1 = Mathf.Min(res - 1, (int)Mathf.Ceil(Mathf.Max(az, Mathf.Max(bz, cz))));
        float d = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
        if (Mathf.Abs(d) < 1e-9f) return;                       // vertical in XZ: nothing to fill
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f, pz = z + 0.5f;
                float w1 = ((bz - cz) * (px - cx) + (cx - bx) * (pz - cz)) / d;
                float w2 = ((cz - az) * (px - cx) + (ax - cx) * (pz - cz)) / d;
                float w3 = 1f - w1 - w2;
                if (w1 < -0.001f || w2 < -0.001f || w3 < -0.001f) continue;
                float y = w1 * a.Y + w2 * b.Y + w3 * c.Y;
                g[x, z] += y; cnt[x, z]++;
            }
    }

    /// <summary>Fill cells no triangle touched from their nearest filled neighbour, then normalise to 0..1.</summary>
    public static float[,] Finish(float[,] g, int res, out float lo, out float hi)
    {
        lo = float.MaxValue; hi = float.MinValue;
        for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
            if (!float.IsNegativeInfinity(g[i, j])) { lo = Mathf.Min(lo, g[i, j]); hi = Mathf.Max(hi, g[i, j]); }
        if (hi <= lo) { lo = 0; hi = 1; }
        var filled = (float[,])g.Clone();
        for (int pass = 0; pass < 40; pass++)
        {
            bool changed = false;
            for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
                if (float.IsNegativeInfinity(filled[i, j]))
                    for (int di = -1; di <= 1 && float.IsNegativeInfinity(filled[i, j]); di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            int ii = i + di, jj = j + dj;
                            if (ii < 0 || jj < 0 || ii >= res || jj >= res) continue;
                            if (float.IsNegativeInfinity(filled[ii, jj])) continue;
                            filled[i, j] = filled[ii, jj]; changed = true; break;
                        }
            if (!changed) break;
        }
        var norm = new float[res, res];
        for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
        {
            float v = float.IsNegativeInfinity(filled[i, j]) ? lo : filled[i, j];
            norm[i, j] = (v - lo) / (hi - lo);
        }
        return norm;
    }

    public static bool Save(float[,] norm, int res, string path)
    {
        var img = Image.CreateEmpty(res, res, false, Image.Format.Rgba8);
        for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
        {
            byte v = (byte)Mathf.RoundToInt(Mathf.Clamp(norm[i, j], 0f, 1f) * 255f);
            img.SetPixel(i, j, new Color(v / 255f, v / 255f, v / 255f));
        }
        var err = img.SavePng(path);
        GD.Print($"OWSMAPBAKE saved={path} ok={err == Error.Ok} res={res}");
        return err == Error.Ok;
    }
}
