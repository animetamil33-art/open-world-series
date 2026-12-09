using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>Generator 10 water: one mesh per terrain tile on the same lattice as the ground. A quad is
/// drawn when any of its corners carries water; corners that are dry drop to the ground height, so the
/// sheet always ends where the terrain rises through it instead of hanging off the mask edge.</summary>
public static class WaterSurface
{
    private static ShaderMaterial _mat;

    private static ShaderMaterial Mat()
    {
        if (_mat != null) return _mat;
        _mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode blend_mix,cull_disabled;
uniform vec3 shallow=vec3(0.46,0.78,0.84);uniform vec3 deep=vec3(0.12,0.42,0.62);
void fragment(){float d=clamp(UV.y,0.0,1.0);vec3 c=mix(shallow,deep,d);float rim=pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);c=mix(c,vec3(0.78,0.94,0.98),rim*0.45);ALBEDO=c;ALPHA=mix(0.58,0.88,d);ROUGHNESS=0.07;METALLIC=0.0;}
"
            }
        };
        return _mat;
    }

    public static MeshInstance3D BuildMain()
        => Build(-WorldSettings.WorldSize * 0.5f, -WorldSettings.WorldSize * 0.5f, WorldSettings.WorldSize, WorldSettings.WorldSize, WorldSettings.Segments, "Water");

    public static MeshInstance3D BuildChunk(int i, int j)
        => Gen10Terrain.AnyWater(i * 42f, j * 42f, i * 42f + 42f, j * 42f + 42f)
            ? Build(i * 42f, j * 42f, 42f, 42f, 14, $"Water_{i}_{j}")
            : null;

    private static MeshInstance3D Build(float x0, float z0, float sizeX, float sizeZ, int seg, string name)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float ex = sizeX / seg, ez = sizeZ / seg;
        var py = new float[seg + 1, seg + 1];   // water surface, or the ground where the corner is dry
        var depth = new float[seg + 1, seg + 1];
        var wet = new bool[seg + 1, seg + 1];
        for (int iz = 0; iz <= seg; iz++)
            for (int ix = 0; ix <= seg; ix++)
            {
                float x = x0 + ix * ex, z = z0 + iz * ez;
                wet[ix, iz] = Gen10Terrain.Wet(x, z, out double level, out double d);
                if (wet[ix, iz]) { py[ix, iz] = (float)level; depth[ix, iz] = (float)d; }
                else { py[ix, iz] = Gen10Terrain.Height(x, z) - 0.03f; depth[ix, iz] = 0f; }
            }
        int quads = 0;
        for (int iz = 0; iz < seg; iz++)
            for (int ix = 0; ix < seg; ix++)
            {
                if (!(wet[ix, iz] || wet[ix + 1, iz] || wet[ix, iz + 1] || wet[ix + 1, iz + 1])) continue;
                float ax = x0 + ix * ex, az = z0 + iz * ez;
                var p00 = new Vector3(ax, py[ix, iz], az);
                var p10 = new Vector3(ax + ex, py[ix + 1, iz], az);
                var p01 = new Vector3(ax, py[ix, iz + 1], az + ez);
                var p11 = new Vector3(ax + ex, py[ix + 1, iz + 1], az + ez);
                var n = new Vector3(p00.Y - p10.Y, ex, p00.Y - p01.Y).Normalized();
                void V(Vector3 p, float d)
                {
                    st.SetNormal(n);
                    st.SetUV(new Vector2(0.5f, Mathf.Clamp(d / 2.0f, 0f, 1f)));
                    st.AddVertex(p);
                }
                V(p00, depth[ix, iz]); V(p01, depth[ix, iz + 1]); V(p11, depth[ix + 1, iz + 1]);
                V(p00, depth[ix, iz]); V(p11, depth[ix + 1, iz + 1]); V(p10, depth[ix + 1, iz]);
                quads++;
            }
        if (quads == 0) return null;
        return new MeshInstance3D
        {
            Name = name,
            Mesh = st.Commit(),
            MaterialOverride = Mat(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
