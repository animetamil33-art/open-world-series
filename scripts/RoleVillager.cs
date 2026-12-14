using Godot;
using System.Linq;

namespace OpenWorldSeries;

// b121: a role villager from the imported GLB set. Decorative like the old walker:
// no collision, no interaction. Idles, walks a short loop, and now and then plays
// its own role action (hoe, knead, salute, skip and wave, ...).
public partial class RoleVillager : Node3D
{
    public static readonly string[] Roles = { "farmer", "baker", "merchant", "fisherman", "grandma", "herbalist", "girl", "guard" };
    public static string ActionFor(string role) => role switch
    {
        "farmer" => "Hoe", "baker" => "Knead", "merchant" => "CallCustomers", "fisherman" => "Fishing",
        "grandma" => "Chat", "herbalist" => "GatherHerbs", "girl" => "SkipAndWave", "guard" => "Salute", _ => "Idle"
    };

    public Vector2 Origin;
    public Vector2[] Route;
    public Player Player;
    public AnimationPlayer Anim;
    public string Role = "farmer";
    public string ActionName = "Hoe";
    public bool ActionPlaying { get; private set; }
    public int Turns { get; private set; }
    public int ActionsPlayed { get; private set; }
    int _next;
    float _pause, _actionLeft, _sinceAction;

    public static Node3D Build(string role, float targetHeight = 1.72f)
    {
        var scene = GD.Load<PackedScene>($"res://assets/villagers/{role}.glb");
        if (scene == null) return null;
        var node = scene.Instantiate<Node3D>();
        var anim = node.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") ?? FindAnim(node);
        // Node rigs import at their authored size; bring every role to the same eye height.
        var box = new Aabb();
        bool any = false;
        foreach (var mi in node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (mi.Mesh == null) continue;
            var a = mi.GetAabb();
            box = any ? box.Merge(a) : a;
            any = true;
        }
        if (any && box.Size.Y > 0.05f)
        {
            float s = targetHeight / box.Size.Y;
            node.Scale = Vector3.One * s;
        }
        // The GLBs carry vertex colours on an unlit material with no texture; Godot imports them
        // flat white, so give every part the same vertex-colour unshaded material the trees use.
        var mat = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, specular_disabled;
void fragment(){ ALBEDO = COLOR.rgb; }
" } };
        foreach (var mi in node.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            mi.MaterialOverride = mat;
        var wrapper = new Node3D { Name = $"Role_{role}" };
        wrapper.AddChild(node);
        if (anim != null)
        {
            anim.GetParent().RemoveChild(anim);
            wrapper.AddChild(anim);
            // same as the animals: his tracks are written root/part and the player now lives on the wrapper, so
            // each track is re-pointed at its target's real path from the player's root
            var rootN = anim.GetNodeOrNull(anim.RootNode);
            if (rootN != null)
                foreach (var an in anim.GetAnimationList())
                {
                    var a = anim.GetAnimation(an);
                    if (a == null) continue;
                    for (int t = 0; t < a.GetTrackCount(); t++)
                    {
                        var str = a.TrackGetPath(t).ToString();
                        if (rootN.GetNodeOrNull(str) != null) continue;
                        int slash = str.LastIndexOf('/');
                        var leaf = slash > 0 ? str.Substring(slash + 1) : str;
                        var target = node.FindChild(leaf, true, false) as Node;
                        if (target == null) continue;
                        a.TrackSetPath(t, rootN.GetPathTo(target));
                    }
                }
        }
        return wrapper;
    }

    static AnimationPlayer FindAnim(Node root) =>
        root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();

    public void Init(int first, float pause, float sinceAction)
    {
        _next = (first + 1) % Route.Length;
        _pause = pause;
        _sinceAction = sinceAction;
        Place(Route[first]);
        var facing = Route[_next] - Route[first];
        Rotation = new Vector3(0, Mathf.Atan2(-facing.X, -facing.Y), 0);
        Play("Idle");
    }

    void Place(Vector2 p) => Position = new Vector3(p.X, Gen10Terrain.HeightD(Origin.X + p.X, Origin.Y + p.Y) + 0.025f, p.Y);

    void Play(string name)
    {
        if (Anim == null || !Anim.HasAnimation(name)) return;
        if (Anim.CurrentAnimation == name && Anim.IsPlaying()) return;
        Anim.Play(name);
    }

    public float ActionLength => Anim != null && Anim.HasAnimation(ActionName) ? (float)Anim.GetAnimation(ActionName).Length : 0f;

    /// <summary>Play the role action now, for frames and for the gate.</summary>
    public void ForceAction()
    {
        if (Anim == null || !Anim.HasAnimation(ActionName)) return;
        Anim.Play(ActionName);
        Anim.Seek(0.001, true);
        ActionPlaying = true;
        _actionLeft = Mathf.Max(0.35f, ActionLength);
        ActionsPlayed++;
    }

    /// <summary>Stop a forced action so the walk can be observed straight after it.</summary>
    public void EndAction() { _actionLeft = 0f; ActionPlaying = false; _pause = 0f; Play("Idle"); }

    public override void _Process(double delta)
    {
        if (Player == null || Route == null || Route.Length < 2) return;
        var ours = GlobalPosition;
        var theirs = Player.GlobalPosition;
        var dist = new Vector2(ours.X - theirs.X, ours.Z - theirs.Z);
        if (dist.LengthSquared() > 80f * 80f) return;
        float dt = Mathf.Min((float)delta, 0.07f);
        _sinceAction += dt;
        if (_actionLeft > 0f)
        {
            _actionLeft -= dt;
            if (_actionLeft <= 0f) { ActionPlaying = false; Play("Idle"); _pause = 0.6f; _sinceAction = 0f; }
            return;
        }
        float pace = 0;
        _pause = Mathf.Max(0f, _pause - dt);
        var a = new Vector2(Position.X, Position.Z);
        var v = Route[_next] - a;
        float d = v.Length();
        if (d < 0.065f)
        {
            _next = (_next + 1) % Route.Length; Turns++;
            _pause = _next % 3 == 1 ? 1.15f : 0f;
            if (_sinceAction > 7.5f && (Turns & 1) == 0) { ForceAction(); return; }
            Play("Idle");
            v = Route[_next] - a; d = v.Length();
        }
        var forward = v.Normalized();
        float want = Mathf.Atan2(-forward.X, -forward.Y);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, want, Mathf.Min(1f, dt * 7f)), 0);
        var advance = forward * Mathf.Min(d, 1.18f * dt);
        bool waiting = Mathf.Abs(theirs.Y - WorldSettings.EyeHeight - ours.Y) < 1.8f
            && (dist.LengthSquared() < 0.95f * 0.95f || (dist + forward * 1.05f).LengthSquared() < 0.85f * 0.85f);
        if (!waiting && _pause <= 0) { Place(a + advance); pace = 1.18f; Play("Walk"); }
        else if (_pause > 0) Play("Idle");
    }
}
