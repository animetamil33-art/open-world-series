using Godot;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>Frames the land at a given spawn point for a given generator version.</summary>
public partial class LookProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    static void KillPreview(Node n)
    {
        if (n is WorldPreviewRenderer) n.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var c in n.GetChildren()) KillPreview(c);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        int gen = int.Parse(Arg("owsgen")); int seed = int.Parse(Arg("owsseed"));
        var parts = (Arg("owsspawn") != "" ? Arg("owsspawn") : Arg("owsat")).Split(',');
        float sx = float.Parse(parts[0]), sz = float.Parse(parts[1]);
        WorldSeedManager.SetWorld(seed, gen);
        WorldOrigin.Reset();
        string atArg = Arg("owsat"), absY = Arg("owsabsY"), lookArg = Arg("owslookat"), lookY = Arg("owslookY"), tag = Arg("owsname");
        if (atArg != "") { var q = atArg.Split(','); sx = float.Parse(q[0]); sz = float.Parse(q[1]); }
        var p = Game.PlayerNode;
        KillPreview(GetTree().Root);
        Game.SetState(GameState.Game);
        var st = Game.Streamer;
        float h = Gen10Terrain.Height(sx, sz);
        float eyeY = absY != "" ? float.Parse(absY) : h + WorldSettings.EyeHeight;
        p.Position = new Vector3(sx, eyeY, sz);
        p.SetProcess(false);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<220;i++){ await F(); if(i>40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X,p.Position.Z))) break; }
        sw.Stop(); GD.Print($"OWSSETTLE gen={gen} seed={seed} ms={sw.ElapsedMilliseconds} frames={Engine.GetFramesDrawn()}");
        Game.DropSpawnCover();
        p.Cam.Fov = 70;
        if (lookArg != "")
        {
            var t = lookArg.Split(',');
            float ty = lookY != "" ? float.Parse(lookY) : Gen10Terrain.Height(float.Parse(t[0]), float.Parse(t[1])) + 6f;
            p.Cam.LookAt(new Vector3(float.Parse(t[0]), ty, float.Parse(t[1])));
        }
        else p.Cam.LookAt(new Vector3(sx + 40f, h + 6f, sz));
        for(int i=0;i<6;i++)await F();
        GD.Print($"OWSLOOK gen={gen} seed={seed} at=({sx:F0},{sz:F0}) height={h:F1} water={h < WorldSettings.WaterY}");
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng(tag != "" ? $"/downloads/b129-{tag}.png" : $"/downloads/b129-{gen}-{seed}.png");
        GetTree().Quit(0);
    }
}
