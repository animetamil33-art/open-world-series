using Godot;

namespace OpenWorldSeries;

/// <summary>Generator 10 water: one mesh per terrain tile, on the same lattice as the ground, with the
/// surface height taken from Gen10Terrain.WaterLevel. Only quads whose four corners are wet are drawn,
/// so the water edge follows the terrain crossing exactly and never fights the height field.</summary>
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
render_mode blend_mix,cull_disabled,depth_draw_opaque;
uniform vec3 shallow=vec3(0.38,0.66,0.74);uniform vec3 deep=vec3(0.07,0.28,0.45);
void fragment(){float d=clamp(UV.y,0.0,1.0);ALBEDO=mix(shallow,deep,d);ALPHA=mix(0.55,0.88,d);ROUGHNESS=0.12;METALLIC=0.0;}
"
            }
        };
        return _mat;
    }

    public static MeshInstance3D BuildMain()
        => Build(-WorldSettings.WorldSize * 0.5f, -WorldSettings.WorldSize * 0.5f, WorldSettings.WorldSize, WorldSettings.WorldSize, WorldSettings.Segments, "Water");

    public static MeshInstance3D BuildChunk(int i, int j)
        => Build(i * 42f, j * 42f, 42f, 42f, 14, $"Water_{i}_{j}");

    private static MeshInstance3D Build(float x0, float z0, float sizeX, float sizeZ, int seg, string name)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float ex = sizeX / seg, ez = sizeZ / seg;
        var h = new float[seg + 1, seg + 1];
        var lv = new float[seg + 1, seg + 1];
        var wet = new bool[seg + 1, seg + 1];
        for (int iz = 0; iz <= seg; iz++)
            for (int ix = 0; ix <= seg; ix++)
            {
                float x = x0 + ix * ex, z = z0 + iz * ez;
                wet[ix, iz] = Gen10Terrain.Wet(x, z, out double level, out double depth);
                lv[ix, iz] = (float)level;
                h[ix, iz] = (float)depth;
            }
        int quads = 0;
        for (int iz = 0; iz < seg; iz++)
            for (int ix = 0; ix < seg; ix++)
            {
                if (!(wet[ix, iz] && wet[ix + 1, iz] && wet[ix, iz + 1] && wet[ix + 1, iz + 1])) continue;
                float ax = x0 + ix * ex, az = z0 + iz * ez;
                var p00 = new Vector3(ax, lv[ix, iz], az);
                var p10 = new Vector3(ax + ex, lv[ix + 1, iz], az);
                var p01 = new Vector3(ax, lv[ix, iz + 1], az + ez);
                var p11 = new Vector3(ax + ex, lv[ix + 1, iz + 1], az + ez);
                // normal from the surface slope, so the sheet shades with the land it follows
                var n = new Vector3(p00.Y - p10.Y, ex, p00.Y - p01.Y).Normalized();
                void V(Vector3 p, float depth)
                {
                    st.SetNormal(n);
                    st.SetUV(new Vector2(0.5f, Mathf.Clamp(depth / 2.6f, 0f, 1f)));
                    st.AddVertex(p);
                }
                V(p00, h[ix, iz]); V(p01, h[ix, iz + 1]); V(p11, h[ix + 1, iz + 1]);
                V(p00, h[ix, iz]); V(p11, h[ix + 1, iz + 1]); V(p10, h[ix + 1, iz]);
                quads++;
            }
        if (quads == 0) return null;
        var mesh = st.Commit();
        return new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = Mat(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
