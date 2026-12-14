using Godot;
using System.Linq;

namespace OpenWorldSeries;

// b123: farm animals from the imported GLB set. Same treatment as the role villagers:
// vertex colour straight into albedo on an unshaded shader with backface culling left on,
// so the near-black inverted-hull surface never wraps the body.
public partial class RoleAnimal : Node3D
{
    public static string FileFor(string species, bool alt = false) => species switch
    {
        "Cow" => alt ? "cow_brown" : "cow_white", "Goat" => "goat", "Hen" => "hen",
        "Rooster" => "rooster", "Sheep" => "sheep", _ => null
    };
    public static readonly string[] AllFiles = { "cow_white", "cow_brown", "goat", "hen", "rooster", "sheep" };
    /// <summary>A loud magenta box, so a missing model can never look like a working animal.</summary>
    public static Node3D Placeholder(string species, string file)
    {
        var box = new MeshInstance3D { Name = "MISSING_MODEL", Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.9f, 0.9f) } };
        box.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1f, 0f, 1f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var wrap = new Node3D { Name = $"MISSING_{species}" };
        wrap.AddChild(box);
        GD.PrintErr($"OWSANIMALFAIL species={species} file={file} reason=model did not load - magenta marker shown");
        return wrap;
    }
    public static float HeightFor(string species) => species switch
    {
        "Cow" => 1.45f, "Goat" => 0.95f, "Hen" => 0.50f, "Rooster" => 0.58f, "Sheep" => 1.05f, _ => 1f
    };
    public static string[] ActionsFor(string species) =>
        species is "Hen" or "Rooster" ? new[] { "Peck", "Flap" } : new[] { "Graze" };

    public static Node3D Build(string species, out AnimationPlayer anim) => Build(species, false, out anim);

    public static Node3D Build(string species, bool alt, out AnimationPlayer anim)
    {
        anim = null;
        var file = FileFor(species, alt);
        if (file == null) return Placeholder(species, "none");
        var scene = GD.Load<PackedScene>($"res://assets/animals/{file}.glb");
        if (scene == null) return Placeholder(species, file);
        var node = scene.Instantiate<Node3D>();
        var player = node.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") ?? FindAnim(node);
        if (player != null)
        {
            // his tracks are written "hen/WingL" from the model root, but the player sits inside the model, so its
            // default root ("..") resolves to the inner node and every track path misses. Point it at the model root.
            player.RootNode = player.GetPathTo(node);
            // his tracks are written "hen/WingL": the file's own root name is baked into the path, but on import the
            // parts sit directly under the model root, so every path misses. Strip the leading root segment where
            // the full path does not exist and the tail does. His files are untouched; only the runtime is repointed.
            int fixedTracks = 0, totalTracks = 0;
            foreach (var an in player.GetAnimationList())
            {
                var a = player.GetAnimation(an);
                if (a == null) continue;
                for (int t = 0; t < a.GetTrackCount(); t++)
                {
                    totalTracks++;
                    var str = a.TrackGetPath(t).ToString();
                    int slash = str.LastIndexOf('/');
                    if (slash <= 0) continue;
                    var rootChk = player.GetNodeOrNull(player.RootNode);
                    if (rootChk != null && rootChk.GetNodeOrNull(str) != null) continue;   // already resolves as a path
                    var tail = str.Substring(slash + 1);
                    if (node.FindChild(tail, true, false) == null) continue;
                    a.TrackSetPath(t, new NodePath(tail));
                    fixedTracks++;
                }
            }
            GD.Print($"OWSANIMROOT {file} node={node.Name} rootNode={player.RootNode} tracksFixed={fixedTracks}/{totalTracks}");
        }
        var box = new Aabb(); bool any = false;
        foreach (var mi in node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (mi.Mesh == null) continue;
            var a = mi.GetAabb(); box = any ? box.Merge(a) : a; any = true;
        }
        float scale = 1f;
        if (any && box.Size.Y > 0.05f) { scale = HeightFor(species) / box.Size.Y; node.Scale = Vector3.One * scale; }
        if (any) node.Position = new Vector3(0, -box.Position.Y * scale, 0);
        var mat = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, specular_disabled;
void fragment(){ ALBEDO = COLOR.rgb; }
" } };
        foreach (var mi in node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            mi.MaterialOverride = mat;
        int meshes = 0, overridden = 0, withColour = 0;
        foreach (var mi in node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            meshes++;
            if (mi.MaterialOverride != null) overridden++;
            if (mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0)
            {
                var arrays = mi.Mesh.SurfaceGetArrays(0);
                if (arrays[(int)Godot.Mesh.ArrayType.Color].VariantType != Variant.Type.Nil) withColour++;
            }
        }
        GD.Print($"OWSANIMALLOAD species={species} file={file} ok=true meshes={meshes} overridden={overridden} withColour={withColour} player={(player!=null)}");
        var wrapper = new Node3D { Name = $"Role_{species}" };
        wrapper.AddChild(node);
        if (player != null) { player.GetParent().RemoveChild(player); wrapper.AddChild(player); }
        anim = player;
        return wrapper;
    }

    static AnimationPlayer FindAnim(Node root) =>
        root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
}
