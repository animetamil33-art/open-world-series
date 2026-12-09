using Godot;

namespace OpenWorldSeries;

/// <summary>b78 diagnostic: render the same logical spot in a generator-9 world and a generator-10
/// world through the default terrain path, so the blue-ground difference can be attributed.</summary>
public partial class BlueProbe : Node
{
    public Main Game;
    public string Tag = "gen";

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.PlayerNode.SetProcess(false);
        Game.DropSpawnCover();
        await Frames(30);

        // logical point used for every comparison, and its height in this world
        float lx = -1480f, lz = 240f;
        float h = Gen10Terrain.Height(lx, lz);
        var p = Game.PlayerNode;
        p.Position = new Vector3(lx - (float)WorldOrigin.X, h + 24f, lz - (float)WorldOrigin.Z);
        p.Cam.LookAt(new Vector3(lx - (float)WorldOrigin.X, h, lz - (float)WorldOrigin.Z));
        await Settle(600);
        await Frames(6);
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/b78-blue-" + Tag + ".png");
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        int farVisible = 0, farTotal = 0;
        foreach (var n in GetTree().Root.FindChildren("Far_*", "MeshInstance3D", true, false)) { farTotal++; if (n is MeshInstance3D fm && fm.IsVisibleInTree()) farVisible++; }
        int waterVisible = 0;
        foreach (var n in GetTree().Root.FindChildren("Water*", "MeshInstance3D", true, false)) if (n is MeshInstance3D wm && wm.IsVisibleInTree()) waterVisible++;
        GD.Print($"OWSBLUE tag={Tag} version={WorldSeedManager.GeneratorVersion} logical=({lx:F0},{lz:F0}) height={h:F2} tiles={farVisible}/{farTotal} water={waterVisible} settled={stream?.Settled} cam=({p.Position.X:F0},{p.Position.Y:F1},{p.Position.Z:F0})");
        GD.Print("OWSBLUEDONE");
        GetTree().Quit();
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle(int maxFrames)
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < maxFrames; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) { GD.Print($"OWSBLUE settled frames={i} at {Time.GetTicksMsec()}ms"); return; }
        }
        GD.Print("OWSBLUE settle timeout");
    }
}
