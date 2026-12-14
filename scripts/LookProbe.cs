using Godot;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>Frames the land at a given spawn point for a given generator version.</summary>
public partial class LookProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        int gen = int.Parse(Arg("owsgen")); int seed = int.Parse(Arg("owsseed"));
        var parts = Arg("owsspawn").Split(',');
        float sx = float.Parse(parts[0]), sz = float.Parse(parts[1]);
        WorldSeedManager.SetWorld(seed, gen);
        WorldOrigin.Reset();
        var p = Game.PlayerNode;
        Game.SetState(GameState.Game);
        var st = Game.Streamer;
        float h = Gen10Terrain.Height(sx, sz);
        p.Position = new Vector3(sx, h + WorldSettings.EyeHeight, sz);
        p.SetProcess(false);
        for(int i=0;i<220;i++){ await F(); if(i>40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X,p.Position.Z))) break; }
        Game.DropSpawnCover();
        p.Cam.Fov = 70;
        p.Cam.LookAt(new Vector3(sx + 40f, h + 6f, sz));
        for(int i=0;i<15;i++)await F();
        GD.Print($"OWSLOOK gen={gen} seed={seed} at=({sx:F0},{sz:F0}) height={h:F1} water={h < WorldSettings.WaterY}");
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b129-{gen}-{seed}.png");
        GetTree().Quit(0);
    }
}
