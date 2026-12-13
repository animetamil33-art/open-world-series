using Godot;
using System.Linq;

namespace OpenWorldSeries;

// b123: farm animals from the imported GLB set. Same treatment as the role villagers:
// vertex colour straight into albedo on an unshaded shader with backface culling left on,
// so the near-black inverted-hull surface never wraps the body.
public partial class RoleAnimal : Node3D
{
    public static string FileFor(string species) => species switch
    {
        "Cow" => "cow_white", "Goat" => "goat", "Hen" => "hen",
        "Rooster" => "rooster", "Sheep" => "sheep", _ => null
    };
    public static float HeightFor(string species) => species switch
    {
        "Cow" => 1.45f, "Goat" => 0.95f, "Hen" => 0.50f, "Rooster" => 0.58f, "Sheep" => 1.05f, _ => 1f
    };
    public static string[] ActionsFor(string species) =>
        species is "Hen" or "Rooster" ? new[] { "Peck", "Flap" } : new[] { "Graze" };

    public static Node3D Build(string species, out AnimationPlayer anim)
    {
        anim = null;
        var file = FileFor(species);
        if (file == null) return null;
        var scene = GD.Load<PackedScene>($"res://assets/animals/{file}.glb");
        if (scene == null) return null;
        var node = scene.Instantiate<Node3D>();
        var player = node.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") ?? FindAnim(node);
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
        var wrapper = new Node3D { Name = $"Role_{species}" };
        wrapper.AddChild(node);
        if (player != null) { player.GetParent().RemoveChild(player); wrapper.AddChild(player); }
        anim = player;
        return wrapper;
    }

    static AnimationPlayer FindAnim(Node root) =>
        root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
}
