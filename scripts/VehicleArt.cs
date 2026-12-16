using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>His vehicle models, flattened for the city: every surface of a GLB is merged into one mesh with the
/// material colour baked into vertex colours, so a rickshaw costs one draw call instead of nine and a parked
/// row of bicycles is one MultiMesh instead of eleven surfaces per cycle.</summary>
public static class VehicleArt
{
    public sealed class Art
    {
        public ArrayMesh Mesh;
        public Aabb Box;
        public int Triangles;
    }

    private static readonly Dictionary<string, Art> Cache = new();

    private static readonly Dictionary<string, Art> LowCache = new();

    /// <summary>A cheap copy for rows of parked cycles: the same shape with every triangle smaller than a 4 cm
    /// cell welded away, so the spokes and tyre segments that carry the detail cost nothing at street distance.</summary>
    public static Art GetLow(string name, float cell = 0.04f)
    {
        string key = name + "@" + cell.ToString("F2");
        if (LowCache.TryGetValue(key, out var cached)) return cached;
        var full = Get(name);
        Art low = full;
        if (full != null)
        {
            var mesh = Decimate(full.Mesh, cell);
            if (mesh != null) low = new Art { Mesh = mesh, Box = mesh.GetAabb(), Triangles = CountTriangles(mesh) };
        }
        LowCache[key] = low;
        return low;
    }

    private static int CountTriangles(ArrayMesh mesh)
    {
        int n = 0;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            n += (idx != null && idx.Length > 0 ? idx.Length : (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()?.Length ?? 0)) / 3;
        }
        return n;
    }

    private static ArrayMesh Decimate(ArrayMesh src, float cell)
    {
        if (src == null || src.GetSurfaceCount() == 0) return null;
        var arrays = src.SurfaceGetArrays(0);
        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var cols = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
        var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        if (verts == null || verts.Length == 0) return null;
        bool indexed = idx != null && idx.Length > 0;
        int count = indexed ? idx.Length : verts.Length;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int t = 0; t + 2 < count; t += 3)
        {
            int a = indexed ? idx[t] : t, b = indexed ? idx[t + 1] : t + 1, c = indexed ? idx[t + 2] : t + 2;
            if (a >= verts.Length || b >= verts.Length || c >= verts.Length) continue;
            var qa = Quantise(verts[a], cell); var qb = Quantise(verts[b], cell); var qc = Quantise(verts[c], cell);
            if (qa == qb || qb == qc || qa == qc) continue;      // the triangle is smaller than the cell
            var normal = (qb - qa).Cross(qc - qa);
            if (normal.LengthSquared() < 1e-10f) continue;
            normal = normal.Normalized();
            var colour = cols != null && a < cols.Length ? cols[a] : Colors.White;
            st.SetColor(colour);
            st.SetNormal(normal);
            st.AddVertex(qa); st.AddVertex(qb); st.AddVertex(qc);
        }
        var mesh = st.Commit();
        if (mesh == null || mesh.GetSurfaceCount() == 0) return null;
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.6f, Metallic = 0.1f });
        return mesh;
    }

    private static Vector3 Quantise(Vector3 v, float cell) =>
        new Vector3(Mathf.Round(v.X / cell) * cell, Mathf.Round(v.Y / cell) * cell, Mathf.Round(v.Z / cell) * cell);

    public static Art Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        Art art = null;
        string path = $"res://assets/vehicles/{name}.glb";
        if (ResourceLoader.Exists(path))
        {
            var scene = GD.Load<PackedScene>(path);
            if (scene != null)
            {
                var root = scene.Instantiate<Node3D>();
                var parts = new List<(MeshInstance3D mi, Transform3D xf)>();
                Collect(root, Transform3D.Identity, parts);
                var st = new SurfaceTool();
                st.Begin(Mesh.PrimitiveType.Triangles);
                int tris = 0;
                foreach (var (mi, xf) in parts)
                {
                    var mesh = mi.Mesh;
                    for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    {
                        var mat = mi.GetActiveMaterial(s) as StandardMaterial3D;
                        Color col = mat != null ? mat.AlbedoColor : Colors.White;
                        col.A = 1f;
                        tris += AddSurface(st, mesh, s, xf, col);
                    }
                }
                var merged = st.Commit();
                if (merged != null && merged.GetSurfaceCount() > 0)
                {
                    var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.55f, Metallic = 0.15f };
                    merged.SurfaceSetMaterial(0, material);
                    art = new Art { Mesh = merged, Box = merged.GetAabb(), Triangles = tris };
                }
                root.Free();
            }
        }
        Cache[name] = art;
        return art;
    }

    private static void Collect(Node node, Transform3D parent, List<(MeshInstance3D, Transform3D)> into)
    {
        var xf = node is Node3D n3 ? parent * n3.Transform : parent;
        if (node is MeshInstance3D mi && mi.Mesh != null) into.Add((mi, xf));
        foreach (var child in node.GetChildren()) Collect(child, xf, into);
    }

    private static int AddSurface(SurfaceTool st, Mesh mesh, int surface, Transform3D xf, Color colour)
    {
        var arrays = mesh.SurfaceGetArrays(surface);
        if (arrays == null || arrays.Count == 0) return 0;
        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        if (verts == null || verts.Length == 0) return 0;
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var basis = xf.Basis;
        bool indexed = indices != null && indices.Length > 0;
        int count = indexed ? indices.Length : verts.Length;
        for (int i = 0; i < count; i++)
        {
            int v = indexed ? indices[i] : i;
            if (v < 0 || v >= verts.Length) continue;
            st.SetColor(colour);
            st.SetNormal(normals != null && v < normals.Length ? (basis * normals[v]).Normalized() : Vector3.Up);
            if (uvs != null && v < uvs.Length) st.SetUV(uvs[v]);
            st.AddVertex(xf * verts[v]);
        }
        return count / 3;
    }
}
