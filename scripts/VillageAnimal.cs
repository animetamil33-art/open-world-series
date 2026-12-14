using Godot;

namespace OpenWorldSeries;

/// <summary>b91: one small creature wandering the yard of a village. Seeded, so the same village always has
/// the same animals doing the same rounds. It is decoration: no hunger, no combat, no drops, nothing saved,
/// and it never leaves the yard, so it can never wander into a wall or off the streamed ground.</summary>
public partial class VillageAnimal : Node3D
{
    public Vector2 VillageLogical;   // logical centre of the village this animal belongs to
    public float Radius = 4.4f;      // it stays this close to Home, well inside the ring of huts
    public Vector2 Home = Vector2.Zero;   // where it wanders around, as an offset from the village centre
    public float BaseY;              // the Y of the node it hangs under, so it stands on the real ground
    public float Speed = 0.8f;
    public float? SafePatchRadius;

    /// <summary>b133: every live animal, so the action button can find one in front of the player.</summary>
    public static readonly System.Collections.Generic.List<VillageAnimal> All = new();
    public float Hp = 8f, MaxHp = 8f;
    public bool Dead;
    public bool Fleeing => _fleeLeft > 0f;
    public const float FleeSpeed = 4.6f, FleeRadius = 26f;
    float _fleeLeft; Vector2 _fleeFrom;
    Node3D _body;
    public AnimationPlayer Anim;
    public string Species = "Cow";
    public int ActionsPlayed { get; private set; }
    float _sinceAction, _actionLeft;
    public string ActionName = "Graze";
    Vector2 _target;
    float _pause = 1.5f, _t;
    System.Random _rng;

    public void Init(Node3D body, Vector2 villageLogical, int seed)
    {
        _body = body;
        VillageLogical = villageLogical;
        _rng = new System.Random(seed);
        _target = NextTarget();
        MaxHp = Hp = Species switch { "Cow" => 12f, "Sheep" => 10f, "Goat" => 8f, _ => 5f };
        if (!All.Contains(this)) All.Add(this);
        SnapToGround();
    }

    public override void _ExitTree() => All.Remove(this);

    /// <summary>b133: take a hit. Returns true when the animal goes down.</summary>
    public bool Hurt(float damage, Vector3 from)
    {
        if (Dead) return false;
        Hp -= damage;
        _fleeFrom = new Vector2(from.X, from.Z);
        _fleeLeft = 6.5f;
        if (Hp <= 0f) { Die(); return true; }
        return false;
    }

    void Die()
    {
        Dead = true;
        All.Remove(this);
        _fleeLeft = 0f;
        if (Anim != null) Anim.SpeedScale = 1f;
        Play("Idle");
        var body = _body ?? (Node3D)this;
        var tw = CreateTween();
        tw.TweenProperty(body, "rotation", new Vector3(-Mathf.Pi * 0.42f, 0f, 0f), 0.35f).SetTrans(Tween.TransitionType.Quad);
        tw.Parallel().TweenProperty(this, "scale", new Vector3(1f, 0.35f, 1f), 0.45f).SetDelay(0.15f);
        tw.TweenInterval(0.55f);
        tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(this)) QueueFree(); }));
    }

    void Play(string name)
    {
        if (Anim == null || !Anim.HasAnimation(name)) return;
        if (Anim.CurrentAnimation == name && Anim.IsPlaying()) return;
        Anim.Play(name);
    }

    public void ForceAction()
    {
        if (Anim == null || !Anim.HasAnimation(ActionName)) return;
        Anim.Play(ActionName);
        Anim.Seek(0.001, true);
        ActionsPlayed++;
        _actionLeft = Mathf.Max(0.4f, (float)Anim.GetAnimation(ActionName).Length);
    }

    Vector2 NextTarget()
    {
        var pick=new Vector2((float)(_rng.NextDouble()*2-1),(float)(_rng.NextDouble()*2-1));
        return Home + (SafePatchRadius is float r ? pick.LimitLength()*r : pick*Radius);
    }

    void SnapToGround()
        => Position = new Vector3(Position.X, Gen10Terrain.HeightD(VillageLogical.X + Position.X, VillageLogical.Y + Position.Z) - BaseY, Position.Z);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += dt;
        if (_fleeLeft > 0f)
        {
            _fleeLeft -= dt;
            if (Anim != null) Anim.SpeedScale = 1.9f;
            var away = new Vector2(Position.X, Position.Z) - _fleeFrom;
            if (away.LengthSquared() < 0.0004f) away = new Vector2(1f, 0f);
            away = away.Normalized();
            var here = new Vector2(Position.X, Position.Z);
            var next = here + away * FleeSpeed * dt;
            if ((next - Home).Length() > FleeRadius) away = (Home - here).Normalized();
            next = here + away * FleeSpeed * dt;
            Position = new Vector3(next.X, Position.Y, next.Y);
            Rotation = new Vector3(0, Mathf.Atan2(away.X, away.Y), 0);
            Play("Walk");
            SnapToGround();
            return;
        }
        if (Anim != null) Anim.SpeedScale = 1f;
        if (_pause > 0f) _pause -= dt;
        else
        {
            var to = _target - new Vector2(Position.X, Position.Z);
            float d = to.Length();
            if (d < 0.18f) { _target = NextTarget(); _pause = 1.2f + (float)_rng.NextDouble() * 2.6f; Play("Idle"); if (_rng.NextDouble() < .45) ForceAction(); }
            else
            {
                Play("Walk");
                var step = to / d * Mathf.Min(Speed * dt, d);
                Position = new Vector3(Position.X + step.X, Position.Y, Position.Z + step.Y);
                float want = Mathf.Atan2(to.X, to.Y);
                Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, want, Mathf.Min(1f, dt * 6f)), 0);
            }
        }
        SnapToGround();
        if (Anim != null)
        {
            _sinceAction += dt;
            if (_actionLeft > 0f) { _actionLeft -= dt; if (_actionLeft <= 0f) Play("Idle"); }
            return;
        }
        if (_body != null && GodotObject.IsInstanceValid(_body))
        {
            // a small bob and a peck, so it reads as alive without any skeleton
            float bob = Mathf.Sin(_t * 7.5f) * 0.035f;
            float peck = _pause > 0f ? Mathf.Max(0f, Mathf.Sin(_t * 5.2f)) * 0.22f : 0f;
            _body.Position = new Vector3(0, bob, 0);
            _body.Rotation = new Vector3(peck, 0, 0);
        }
    }
}
