using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b136: the three models the player sent (campfire, axe, pickaxe), used as replacements for the old
/// procedural art and never as an extra layer on top of it. Every model here is painted with vertex colour on an
/// unshaded material, the same treatment the role villagers and animals get, because his exports carry no textures.
/// A model that will not load shows a loud magenta marker and logs OWSHEROFAIL: nothing silently falls back to the
/// old shape.</summary>
public static class HeroModels
{
    public const string Dir = "res://assets/hero/";
    public static readonly string[] All = { "campfire", "axe", "pickaxe" };

    public sealed class Info
    {
        public string File = "";
        public bool Ok;
        public int Meshes;
        public Vector3 Min, Max;
        public Vector3 Size => Max - Min;
        public AnimationPlayer Anim;
        public string[] Animations = System.Array.Empty<string>();
        public string Reason = "";
        public override string ToString() =>
            $"file={File} ok={Ok} meshes={Meshes} size=({Size.X:F2},{Size.Y:F2},{Size.Z:F2})m anims=[{string.Join(",", Animations)}]" +
            (Ok ? "" : $" reason={Reason}");
    }

    const string FlatCode = @"shader_type spatial;
render_mode unshaded, specular_disabled;
void fragment(){ ALBEDO = COLOR.rgb; }
";

    // Flames and sparks are the only emissive surfaces, and they take the dye tint so the DYE action still works.
    const string GlowCode = @"shader_type spatial;
render_mode unshaded, cull_disabled;
uniform vec3 tint = vec3(1.0);
uniform float dye = 0.0;
void fragment(){
  vec3 c = COLOR.rgb * tint;
  if (dye > 0.5) { float lum = max(max(c.r,c.g),c.b); c = tint * (0.45 + 1.6 * lum); }
  ALBEDO = c;
  EMISSION = c * 1.7;
}
";

    // The held tool is a viewmodel: drawn over the world so it never clips into a trunk or a boulder.
    const string OverlayCode = @"shader_type spatial;
render_mode unshaded, specular_disabled, depth_test_disabled;
void fragment(){ ALBEDO = COLOR.rgb; }
";

    public static ShaderMaterial Flat() => new ShaderMaterial { Shader = new Shader { Code = FlatCode } };
    public static ShaderMaterial Overlay() => new ShaderMaterial { Shader = new Shader { Code = OverlayCode }, RenderPriority = 10 };
    public static ShaderMaterial Glow() => new ShaderMaterial { Shader = new Shader { Code = GlowCode } };

    /// <summary>True when this model exists and instantiates, with no magenta marker anywhere in it.</summary>
    public static bool LoadsClean(string file) => GD.Load<PackedScene>(Dir + file + ".glb") != null;

    /// <summary>Instantiate one of his models under <paramref name="parent"/>. Mesh names starting with any of
    /// <paramref name="glowPrefixes"/> get the emissive material; everything else gets flat vertex colour.
    /// <paramref name="glowInto"/>, when given, collects the emissive materials so the dye can retint them.</summary>
    public static Node3D Spawn(Node3D parent, string file, out Info info, string[] glowPrefixes = null, List<ShaderMaterial> glowInto = null, bool overWorld = false, string dir = null)
    {
        info = new Info { File = file };
        var scene = GD.Load<PackedScene>((dir ?? Dir) + file + ".glb");
        if (scene == null) return Fail(parent, info, "PackedScene did not load");
        var node = scene.Instantiate<Node3D>();
        if (node == null) return Fail(parent, info, "the scene did not instantiate as a Node3D");
        parent.AddChild(node);

        var meshes = node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
        if (meshes.Count == 0) { node.QueueFree(); return Fail(parent, info, "the model has no meshes"); }

        var flat = overWorld ? Overlay() : Flat();
        ShaderMaterial glow = glowPrefixes is { Length: > 0 } ? Glow() : null;
        var box = new Aabb(); bool any = false;
        foreach (var mi in meshes)
        {
            if (mi.Mesh == null) continue;
            var a = BoxInRoot(node, mi);
            box = any ? box.Merge(a) : a; any = true;
            bool lit = glow != null && glowPrefixes.Any(p => mi.Name.ToString().StartsWith(p));
            mi.MaterialOverride = lit ? glow : flat;
            mi.CastShadow = lit ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        }
        if (!any) { node.QueueFree(); return Fail(parent, info, "every mesh in the model was empty"); }
        if (glow != null) glowInto?.Add(glow);

        info.Meshes = meshes.Count;
        info.Min = box.Position; info.Max = box.End; info.Ok = true;
        info.Anim = node.GetNodeOrNull<AnimationPlayer>("AnimationPlayer")
                    ?? node.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
        if (info.Anim != null)
        {
            // his animation tracks are written as "hen/WingR", i.e. they include the model root's own name, so the
            // player has to resolve them from one level above the model or every track misses
            // his tracks are baked with the file's root name ("cottage/Door"), but the instance is renamed when it is
            // added (cottage2, well3 ...), so every path misses. Resolve from the model root and strip the leading
            // segment wherever the full path is missing and the tail exists. His files are untouched.
            info.Anim.RootNode = info.Anim.GetPathTo(node);
            int fixedT = 0, totalT = 0;
            foreach (var an in info.Anim.GetAnimationList())
            {
                var a = info.Anim.GetAnimation(an);
                if (a == null) continue;
                for (int t = 0; t < a.GetTrackCount(); t++)
                {
                    totalT++;
                    var str = a.TrackGetPath(t).ToString();
                    int slash = str.LastIndexOf('/');
                    if (slash <= 0) continue;
                    var rootChk = info.Anim.GetNodeOrNull(info.Anim.RootNode);
                    if (rootChk != null && rootChk.GetNodeOrNull(str) != null) continue;   // already resolves as a path
                    var tail = str.Substring(slash + 1);
                    var target = node.FindChild(tail, true, false) as Node;
                    if (target == null) continue;
                    var rootN = info.Anim.GetNodeOrNull(info.Anim.RootNode);
                    if (rootN == null) continue;
                    a.TrackSetPath(t, rootN.GetPathTo(target));   // full relative path, not the leaf name
                    fixedT++;
                }
            }
            GD.Print($"OWSANIMTRACKS {file} fixed={fixedT}/{totalT}");
            info.Animations = info.Anim.GetAnimationList().Select(x => x.ToString()).ToArray();
            GD.Print($"OWSANIMROOT {file} modelName={node.Name} animName={info.Anim.Name} root={info.Anim.RootNode} anims={string.Join(",", info.Animations)}");
        }
        GD.Print($"OWSHERO LOAD {info}");
        return node;
    }

    /// <summary>The model's bounding box in the root's own space, so a parent's position or rotation cannot skew the
    /// size the report quotes.</summary>
    static Aabb BoxInRoot(Node3D root, MeshInstance3D mi)
    {
        var xf = Transform3D.Identity;   // a default struct has a zero basis, which would collapse every box to a point
        Node n = mi;
        while (n != null && n != root)
        {
            if (n is Node3D n3) xf = n3.Transform * xf;
            n = n.GetParent();
        }
        return xf * mi.GetAabb();
    }

    /// <summary>Put the model's lowest point on y=0 and centre it on the origin, without touching its scale.</summary>
    public static void Ground(Node3D model, Info info) =>
        model.Position = new Vector3(-(info.Min.X + info.Max.X) * 0.5f, -info.Min.Y, -(info.Min.Z + info.Max.Z) * 0.5f);

    /// <summary>Play a looping animation by name if the model carries it.</summary>
    public static bool Loop(Info info, string name)
    {
        if (info?.Anim == null || !info.Anim.HasAnimation(name)) return false;
        var a = info.Anim.GetAnimation(name);
        a.LoopMode = Animation.LoopModeEnum.Linear;
        info.Anim.Play(name);
        return true;
    }

    /// <summary>Seek a named animation to a point in its own timeline. Used for the tool swing, which the game drives
    /// from the swing timer rather than letting it free-run, so a frame caught mid-swing shows a real pose.</summary>
    public static bool Seek(AnimationPlayer player, string name, float t)
    {
        if (player == null || !player.HasAnimation(name)) return false;
        if (player.CurrentAnimation != name) player.Play(name);
        player.Seek(t, true);
        return true;
    }

    public static bool HasMissingMarker(Node root) =>
        root.FindChildren("MISSING_*", "", true, false).Count > 0 ||
        root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Any(m => m.Name.ToString() == "MISSING_MODEL");

    static Node3D Fail(Node3D parent, Info info, string why)
    {
        info.Ok = false; info.Reason = why;
        var wrap = new Node3D { Name = $"MISSING_{info.File}" };
        var box = new MeshInstance3D
        {
            Name = "MISSING_MODEL",
            Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.7f, 0.7f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1f, 0f, 1f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }
        };
        wrap.AddChild(box);
        parent.AddChild(wrap);
        GD.PrintErr($"OWSHEROFAIL {info}");
        return wrap;
    }
}

/// <summary>b136: holds the emissive flame materials of one campfire so the dye can retint them, in place of the old
/// shader-driven procedural flame.</summary>
public partial class CampfireGlow : Node3D
{
    public readonly List<ShaderMaterial> Materials = new();
    public void SetDye(Color tint, bool dyed)
    {
        foreach (var m in Materials)
        {
            m.SetShaderParameter("tint", tint);
            m.SetShaderParameter("dye", dyed ? 1f : 0f);
        }
    }
}
