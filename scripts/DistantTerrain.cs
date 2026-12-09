using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Coarse distant geometry with 3m border vertices, matching near tiles.</summary>
public static class DistantTerrain
{
    public sealed class BuildResult { public ArrayMesh Mesh; }
    public static ArrayMesh Build(float x0, float z0, float x1, float z1)
    {
        var result = new BuildResult();
        using var steps = BuildSteps(x0, z0, x1, z1, result).GetEnumerator();
        while (steps.MoveNext()) { }
        return result.Mesh;
    }
    public static IEnumerable<int> BuildSteps(float x0, float z0, float x1, float z1, BuildResult result, int cellsPerSlice = 16)
    {
        var vertices = new List<Vector3>(); var normals = new List<Vector3>();
        var colors = new List<Color>(); var uv = new List<Vector2>(); var indices = new List<int>();
        var lookup = new Dictionary<Vector2, int>();
        int Add(float x, float z)
        {
            var key = new Vector2(x, z);
            if (lookup.TryGetValue(key, out int old)) return old;
            float h = TerrainNoise.HeightAtFar(x, z);
            bool original = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) <= 210f;
            float H(float a, float b) => original ? TerrainNoise.HeightAt(a, b) : TerrainNoise.HeightAtFar(a, b);
            var n = new Vector3(-(H(x + 1, z) - H(x - 1, z)) / 2f, 1,
                -(H(x, z + 1) - H(x, z - 1)) / 2f).Normalized();
            var biome = BiomeGenerator.BiomeAt(x, z, h, 1f - n.Y);
            var c = BiomeGenerator.GroundColorAt(x, z, h, 1f - n.Y);
            if(WorldSeedManager.GeneratorVersion>=3&&WorldSeedManager.GeneratorVersion<8&&biome==Biome.Rocky)c=new Color("7c859c");
            if (biome is Biome.Grassland or Biome.Forest)
            {
                var to = biome == Biome.Forest ? new Color("356a50") : BiomeGenerator.GroundColor(Biome.DryPlains);
                c = c.Lerp(to, (float)TerrainNoise.VNoise(x * 0.09 + 71, z * 0.09 + 13) * 0.35f);
            }
            float d = (float)(TerrainNoise.VNoise(x * 0.5, z * 0.5) - 0.5) * 0.08f;
            c = new Color(Mathf.Clamp(c.R + d, 0, 1), Mathf.Clamp(c.G + d, 0, 1), Mathf.Clamp(c.B + d, 0, 1));
            int index = vertices.Count; lookup[key] = index;
            vertices.Add(new Vector3(x, h, z)); normals.Add(n); colors.Add(c);
            uv.Add(new Vector2(((int)biome + 0.5f) / 8f, 0)); return index;
        }
        int cells = 0;
        for (float z = z0; z < z1; z += 21f)
        for (float x = x0; x < x1; x += 21f)
        {
            float xe = Mathf.Min(x + 21f, x1), ze = Mathf.Min(z + 21f, z1);
            var border = new List<int>();
            // Clockwise as seen from above, matching the preserved terrain winding.
            float topStep = z == z0 ? 3 : 21;
            for (float q = x; q < xe; q += topStep) border.Add(Add(q, z));
            float rightStep = xe == x1 ? 3 : 21;
            for (float q = z; q < ze; q += rightStep) border.Add(Add(xe, q));
            float bottomStep = ze == z1 ? 3 : 21;
            for (float q = xe; q > x; q -= bottomStep) border.Add(Add(q, ze));
            float leftStep = x == x0 ? 3 : 21;
            for (float q = ze; q > z; q -= leftStep) border.Add(Add(x, q));
            int center = Add((x + xe) / 2f, (z + ze) / 2f);
            for (int k = 0; k < border.Count; k++)
            { indices.Add(center); indices.Add(border[k]); indices.Add(border[(k + 1) % border.Count]); }
            if (++cells % System.Math.Max(1,cellsPerSlice) == 0) yield return cells;
        }
        var arrays = new Godot.Collections.Array(); arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh(); mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, TerrainGenerator.SharedMaterial()); result.Mesh = mesh;
        yield return cells;
    }
}
