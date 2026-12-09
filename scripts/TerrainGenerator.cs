using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Builds the single terrain mesh from TerrainNoise.HeightAt with biome
/// vertex colors. Heights come only from HeightAt: collision, spawn,
/// trees and saves all agree with the JS version's world.
///
/// Phase 1 (v0.2.0): the flat vertex-color StandardMaterial3D is replaced
/// by a custom ShaderMaterial that adds real surface response on top of the
/// unchanged biome vertex colors: procedurally generated grain detail
/// sampled in world-space XZ (planar mapping, not true triplanar), per-biome
/// roughness and bump, slope-based rock exposure, and snow sparkle for the
/// SnowPeaks biome. The detail texture is generated at load from seeded
/// noise; no external assets are used.
///
/// Geometry, heights, normals, vertex colors (RGB), biome selection and the
/// index buffer are bit-identical to the previous version. The only new
/// vertex data is a UV2 attribute carrying the biome index so the shader
/// can apply per-biome surface parameters; it does not affect collision,
/// HeightAt, placement or saves.
/// </summary>
public static class TerrainGenerator
{
    private static ImageTexture _detailTex;
    private static ShaderMaterial _mat;

    public static ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        float h = WorldSettings.WorldSize / 2f;
        AddGrid(mesh, -h, -h, h, h, WorldSettings.Segments, WorldSettings.Segments, TerrainNoise.HeightAt);
        return mesh;
    }

    /// <summary>
    /// One streamed far-terrain chunk (stage 2): a 42x42-unit tile on the same
    /// 3-unit lattice as the center grid, sampled from HeightAtFar. HeightAtFar
    /// equals HeightAt on the shared boundary and every chunk edge lies on the
    /// lattice, so chunk borders share vertices with the center grid and with
    /// neighbouring chunks exactly: no seam by construction. Normals come from
    /// analytic finite differences of HeightAtFar, so they match across chunk
    /// borders too.
    /// </summary>
    public static ArrayMesh BuildChunk(int i, int j)
    {
        var mesh = new ArrayMesh();
        float x0 = i * 42f, z0 = j * 42f;
        AddGrid(mesh, x0, z0, x0 + 42f, z0 + 42f, 14, 14, TerrainNoise.HeightAtFar);
        return mesh;
    }

    private static void AddGrid(ArrayMesh mesh, float x0, float z0, float x1, float z1, int segX, int segZ, System.Func<float, float, float> hf)
    {
        int vertsPerRow = segX + 1;
        int vertsPerCol = segZ + 1;
        var verts = new Vector3[vertsPerRow * vertsPerCol];
        var colors = new Color[vertsPerRow * vertsPerCol];
        var normals = new Vector3[vertsPerRow * vertsPerCol];
        var uv2 = new Vector2[vertsPerRow * vertsPerCol];

        float ex = (x1 - x0) / segX, ez = (z1 - z0) / segZ;
        for (int iz = 0; iz <= segZ; iz++)
        {
            for (int ix = 0; ix <= segX; ix++)
            {
                float x = x0 + ix * ex;
                float z = z0 + iz * ez;
                float h = hf(x, z);
                int idx = iz * vertsPerRow + ix;
                verts[idx] = new Vector3(x, h, z);

                // slope from finite differences
                // Keep the original-square boundary normals byte-exact too.
                // Center geometry samples HeightAt across the boundary; the
                // adjacent far tile must use that same normal at shared vertices.
                bool original = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) <= TerrainNoise.FarInner;
                float hx = original ? TerrainNoise.HeightAt(x + 1f, z) - TerrainNoise.HeightAt(x - 1f, z)
                    : hf(x + 1f, z) - hf(x - 1f, z);
                float hz = original ? TerrainNoise.HeightAt(x, z + 1f) - TerrainNoise.HeightAt(x, z - 1f)
                    : hf(x, z + 1f) - hf(x, z - 1f);
                var n = new Vector3(-hx / 2f, 1f, -hz / 2f).Normalized();
                normals[idx] = n;
                float slope = 1f - n.Y;

                var biome = BiomeGenerator.BiomeAt(x, z, h, slope);
                // biome index rides in UV2.x (encoded) for shader surface
                // parameters; UV2.y unused. Vertex colors below are unchanged.
                uv2[idx] = new Vector2((BiomeGenerator.ShaderIndex(biome) + 0.5f) / 8f, 0f);
                Color c = BiomeGenerator.GroundColorAt(x, z, h, slope);
                if(WorldSeedManager.GeneratorVersion>=3&&WorldSeedManager.GeneratorVersion<8&&biome==Biome.Rocky)c=new Color("7c859c");
                // natural variation: dry patches inside grass, brightness noise
                // Phase 4: forest floor varies toward dark litter, not straw,
                // so the Forest palette keeps its identity on the mesh.
                if (biome is Biome.Grassland or Biome.Forest)
                {
                    double dry = TerrainNoise.VNoise(x * 0.09 + 71, z * 0.09 + 13);
                    var varyTo = biome == Biome.Forest
                        ? new Color("356a50")  // leaf-litter brown
                        : BiomeGenerator.GroundColor(Biome.DryPlains);
                    c = c.Lerp(varyTo, (float)dry * (biome == Biome.Forest ? 0.2f : 0.06f));
                }
                float detail = (float)(TerrainNoise.VNoise(x * 0.5, z * 0.5) - 0.5) * 0.08f;
                c = new Color(
                    Mathf.Clamp(c.R + detail, 0f, 1f),
                    Mathf.Clamp(c.G + detail, 0f, 1f),
                    Mathf.Clamp(c.B + detail, 0f, 1f));
                colors[idx] = c;
            }
        }

        var indices = new int[segX * segZ * 6];
        int ii = 0;
        for (int iz = 0; iz < segZ; iz++)
        {
            for (int ix = 0; ix < segX; ix++)
            {
                int a = iz * vertsPerRow + ix;
                int b = a + 1;
                int c = a + vertsPerRow;
                int d = c + 1;
                indices[ii++] = a; indices[ii++] = b; indices[ii++] = c;
                indices[ii++] = b; indices[ii++] = d; indices[ii++] = c;
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, GetMaterial());
    }

    // ---------------- Phase 1 terrain material ----------------

    public static Material SharedMaterial() => GetMaterial();

    private static ShaderMaterial GetMaterial()
    {
        if (_mat != null) return _mat;
        var sh = new Shader { Code = ShaderSrc };
        _mat = new ShaderMaterial { Shader = sh };
        _mat.SetShaderParameter("detail_tex", GetDetailTexture());
        return _mat;
    }

    /// <summary>
    /// 512x512 RGB detail texture generated from seeded noise, tileable by
    /// crossfade. R: medium grain (8 tiles), G: fine grain (32 tiles),
    /// B: large patches (3 tiles). Deterministic; generated once at load.
    /// </summary>
    /// <summary>Release the static detail texture so it does not leak at exit.</summary>
    public static void ReleaseDetailTexture() { _detailTex = null; _mat = null; }

    private static ImageTexture GetDetailTexture()
    {
        if (_detailTex != null) return _detailTex;
        const int n = 512;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgb8);
        var med = new FastNoiseLite { Seed = 917331, NoiseType = FastNoiseLite.NoiseTypeEnum.Value, Frequency = 1f };
        var fine = new FastNoiseLite { Seed = 417893, NoiseType = FastNoiseLite.NoiseTypeEnum.Value, Frequency = 1f };
        var big = new FastNoiseLite { Seed = 553219, NoiseType = FastNoiseLite.NoiseTypeEnum.Value, Frequency = 1f };
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float r = Tile(med, x * 8f / n, y * 8f / n, 8f) * 0.5f + 0.5f;
                float g = Tile(fine, x * 32f / n, y * 32f / n, 32f) * 0.5f + 0.5f;
                float b = Tile(big, x * 3f / n, y * 3f / n, 3f) * 0.5f + 0.5f;
                img.SetPixel(x, y, new Color(
                    Mathf.Clamp(r, 0f, 1f),
                    Mathf.Clamp(g, 0f, 1f),
                    Mathf.Clamp(b, 0f, 1f)));
            }
        }
        img.GenerateMipmaps();
        _detailTex = ImageTexture.CreateFromImage(img);
        return _detailTex;
    }

    /// <summary>Sample noise so the texture wraps seamlessly over [0,period).</summary>
    private static float Tile(FastNoiseLite nz, float x, float y, float period)
    {
        float fx = x / period, fy = y / period;
        float a = nz.GetNoise2D(x, y);
        float b = nz.GetNoise2D(x - period, y);
        float c = nz.GetNoise2D(x, y - period);
        float d = nz.GetNoise2D(x - period, y - period);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // Surface shader: biome vertex color stays the albedo base; detail grain,
    // per-biome roughness/bump, slope rock exposure and snow sparkle sit on
    // top. Mapping is planar world-space XZ (stretch on steep faces is
    // softened by two-scale sampling, not true triplanar).
    private const string ShaderSrc = @"
shader_type spatial;
render_mode specular_schlick_ggx, diffuse_burley;

uniform sampler2D detail_tex : repeat_enable, filter_linear_mipmap;

varying vec3 vworld;
varying vec3 vwnorm;
varying float vbiome;

void vertex() {
    vworld = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vwnorm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    vbiome = UV2.x * 8.0 - 0.5;
}

float sphash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123);
}

void fragment() {
    vec3 base = COLOR.rgb;
    vec3 wn = normalize(vwnorm);
    float slope = 1.0 - clamp(wn.y, 0.0, 1.0);
    int b = int(clamp(floor(vbiome + 0.5), 0.0, 7.0));

    vec3 d1 = texture(detail_tex, vworld.xz / 18.0).rgb;
    vec3 d2 = texture(detail_tex, vworld.xz / 2.3).rgb;
    float grain = (d1.r - 0.5) * 0.9 + (d2.g - 0.5) * 0.6;
    float patches = d1.b - 0.5;

    float contrast = 1.0; float patchAmt = 0.35; float bumpAmt = 0.35;
    float rough = 0.95; float snowAmt = 0.0; float bright = 0.0;
    vec3 patchCol = vec3(0.5); // Phase 4: per-biome patch tint
    if (b == 0)      { contrast = 1.10; patchAmt = 0.20; bumpAmt = 0.25; rough = 0.92; patchCol = vec3(0.89, 0.83, 0.62); } // beach: pale dry sand
    else if (b == 1) { contrast = 0.80; patchAmt = 0.10; bumpAmt = 0.30; rough = 1.0; patchCol = vec3(0.42, 0.62, 0.28); } // grassland: light grass
    else if (b == 2) { contrast = 1.05; patchAmt = 0.45; bumpAmt = 0.35; rough = 0.95; patchCol = vec3(0.18, 0.40, 0.28); } // forest: brown leaf litter
    else if (b == 3) { contrast = 1.05; patchAmt = 0.40; bumpAmt = 0.45; rough = 0.93; patchCol = vec3(0.13, 0.42, 0.35); } // pine forest: dark needle floor
    else if (b == 4) { contrast = 1.20; patchAmt = 0.50; bumpAmt = 0.35; rough = 0.97; patchCol = vec3(0.82, 0.74, 0.42); } // dry plains: straw
    else if (b == 5) { contrast = 1.25; patchAmt = 0.30; bumpAmt = 0.90; rough = 0.88; patchCol = vec3(0.48, 0.47, 0.44); } // rocky
    else if (b == 7) { contrast = 1.05; patchAmt = 0.22; bumpAmt = 0.25; rough = 0.96; patchCol = vec3(0.86, 0.68, 0.38); } // desert
    else if (b == 6) { contrast = 0.42; patchAmt = 0.06; bumpAmt = 0.18; rough = 0.94; snowAmt = 1.0; bright = 0.01; patchCol = vec3(0.95, 0.98, 1.0); } // tundra snow (generator 9)
    else             { contrast = 0.50; patchAmt = 0.10; bumpAmt = 0.15; rough = 0.55; snowAmt = 1.0; bright = 0.06; patchCol = vec3(0.98, 0.99, 1.0); } // snow peaks

    vec3 albedo = base * (1.0 + grain * 0.22 * contrast + patches * 0.12 * patchAmt) + bright;
    albedo = mix(albedo, patchCol * (1.0 + grain * 0.25), clamp(patches * patchAmt, 0.0, 0.55));

    // slope-based rock exposure; snow keeps its surface except on the very
    // steepest cliffs so the SnowPeaks biome is never replaced
    float rockw = smoothstep(0.45, 0.75, slope);
    rockw *= mix(1.0, smoothstep(0.85, 0.97, slope), snowAmt);
    vec3 rockCol = vec3(0.43, 0.48, 0.61) * (0.85 + grain * 0.5);
    albedo = mix(albedo, rockCol, rockw * 0.85);
    bumpAmt = mix(bumpAmt, 1.0, rockw * 0.7);

    // sparse snow glints
    if (snowAmt > 0.5) {
        float sp = step(0.992, sphash(floor(vworld.xz * 24.0)));
        albedo += sp * 0.30 * clamp(wn.y, 0.0, 1.0);
    }

    // procedural bump: fine-grain gradient from two offset taps
    float gx = texture(detail_tex, (vworld.xz + vec2(0.35, 0.0)) / 2.3).g - d2.g;
    float gz = texture(detail_tex, (vworld.xz + vec2(0.0, 0.35)) / 2.3).g - d2.g;
    vec3 pwn = normalize(wn - vec3(gx, 0.0, gz) * (bumpAmt * 0.65));
    NORMAL = normalize((VIEW_MATRIX * vec4(pwn, 0.0)).xyz);

    ROUGHNESS = clamp(rough + (d2.g - 0.5) * 0.12, 0.0, 1.0);
    METALLIC = 0.0;
    SPECULAR = (b == 1 || b == 2 || b == 3) ? 0.1 : 0.4;
    ALBEDO = clamp(albedo, 0.0, 1.0);
}
";
}
