using Godot;

namespace OpenWorldSeries;

// A decorative villager, not a physics body. Wait when the player stands in the way.
public partial class VillageWalker : Node3D
{
    public Vector2 Origin;
    public Vector2[] Route;
    public Player Player;
    public ExplorerModel Model;
    int _next;
    float _pause;
    public bool WaitingForPlayer { get; private set; }
    public int Turns { get; private set; }
    public void Init(int first, float pause)
    {
        _next = (first+1)%Route.Length;
        _pause = pause;
        Place(Route[first]);
        var facing = Route[_next]-Route[first];
        Rotation = new Vector3(0,Mathf.Atan2(-facing.X,-facing.Y),0);
    }
    void Place(Vector2 p) => Position=new Vector3(p.X,Gen10Terrain.HeightD(Origin.X+p.X,Origin.Y+p.Y)+0.025f,p.Y);
    public override void _Process(double delta)
    {
        if(Player==null) return;
        var ours=GlobalPosition;
        var theirs=Player.GlobalPosition;
        var dist=new Vector2(ours.X-theirs.X,ours.Z-theirs.Z);
        // Skip far animation work; the village streams separately.
        if(dist.LengthSquared()>80f*80f)return;
        float dt=Mathf.Min((float)delta,0.07f), pace=0;
        _pause=Mathf.Max(0f,_pause-dt);
        var a=new Vector2(Position.X,Position.Z);
        var v=Route[_next]-a;
        float d=v.Length();
        if(d<0.065f)
        {
            _next=(_next+1)%Route.Length; Turns++;
            _pause=_next%3==1?1.15f:0f;
            v=Route[_next]-a; d=v.Length();
        }
        var forward=v.Normalized();
        float want=Mathf.Atan2(-forward.X,-forward.Y);
        Rotation=new Vector3(0,Mathf.LerpAngle(Rotation.Y,want,Mathf.Min(1f,dt*7f)),0);
        var advance=forward*Mathf.Min(d,1.18f*dt);
        WaitingForPlayer=Mathf.Abs(theirs.Y-WorldSettings.EyeHeight-ours.Y)<1.8f
            && (dist.LengthSquared()<0.95f*0.95f || (dist+forward*1.05f).LengthSquared()<0.85f*0.85f);
        if(!WaitingForPlayer && _pause<=0) {Place(a+advance);pace=1.18f;}
        Model.Animate(dt,pace*2f,true,true);
    }
}
