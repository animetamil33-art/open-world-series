using Godot;

namespace OpenWorldSeries;

// Local entrance light only. Clock and placement reuse existing world state.
public partial class VillageLantern : Node3D
{
    static readonly StandardMaterial3D GlassDay = new() { AlbedoColor = new Color("9a7041"), Roughness = 1f };
    static readonly StandardMaterial3D GlassNight = new() { AlbedoColor = new Color("ffd293"), Roughness = 1f,
        EmissionEnabled = true, Emission = new Color("ff9e52"), EmissionEnergyMultiplier = 0.65f };
    static readonly BoxMesh GlassMesh = new() { Size = new Vector3(.29f,.33f,.29f) };
    MeshInstance3D _glass;
    OmniLight3D _lamp;
    Main _game;
    float _timer;
    public bool Lit => _lamp?.Visible == true;
    public override void _Ready()
    {
        _game=GetTree().Root.FindChild("Main",true,false) as Main;
        _glass=new MeshInstance3D { Mesh=GlassMesh,Position=Vector3.Up*.16f,MaterialOverride=GlassDay,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
        _lamp=new OmniLight3D { Position=new Vector3(0,.18f,.33f), LightColor=new Color("ffb771"),
            OmniRange=5.6f, OmniAttenuation=1.55f, LightEnergy=0f, ShadowEnabled=false, Visible=false,
            DistanceFadeEnabled=true, DistanceFadeBegin=40f, DistanceFadeLength=9f };
        AddChild(_glass);AddChild(_lamp);UpdateLamp();
    }
    public override void _Process(double delta)
    {
        _timer-=(float)delta;
        if(_timer>0f)return;
        _timer=.18f;UpdateLamp();
    }
    void UpdateLamp()
    {
        if(_game?.PlayerNode==null)return;
        float minute=(float)(_game.GameMinutes%1440d);
        float glow=minute>=720f?Mathf.SmoothStep(1070f,1115f,minute):1f-Mathf.SmoothStep(345f,390f,minute);
        bool night=glow>.015f;
        _glass.MaterialOverride=night?GlassNight:GlassDay;
        _lamp.Visible=night&&_game.State==GameState.Game&&GlobalPosition.DistanceSquaredTo(_game.PlayerNode.GlobalPosition)<50f*50f;
        _lamp.LightEnergy=glow*1.52f;
    }
}
