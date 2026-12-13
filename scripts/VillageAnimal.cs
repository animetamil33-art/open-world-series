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
        SnapToGround();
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
