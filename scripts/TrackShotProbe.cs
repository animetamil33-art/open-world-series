using Godot;

namespace OpenWorldSeries;

/// <summary>b93 evidence: the joined-village track shot again in daylight, so the picture reads at a glance.
/// Nothing here changes the world or the build - it walks the player to the nearest joined pair and shoots.</summary>
public partial class TrackShotProbe : Node
{
    public Main Game;

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 200; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        await Frames(6);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        p.SetProcess(false);
        await Settle();

        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        float plx = p.Position.X + ox, plz = p.Position.Z + oz;
        int ci = Mathf.FloorToInt(plx / StructureField.ClusterTile), cj = Mathf.FloorToInt(plz / StructureField.ClusterTile);
        bool found = StructureField.TrackPairNear(ci, cj, 3, plx, plz,
            out int ai, out int aj, out int bi, out int bj,
            out float ax, out float az, out float bx, out float bz, out float len);
        GD.Print($"OWSTRACKSHOT pair found={found} a=({ai},{aj}) b=({bi},{bj}) len={len:F0}");
        if (!found) { GetTree().Quit(1); return; }

        float tdx = (bx - ax) / Mathf.Max(len, 1f), tdz = (bz - az) / Mathf.Max(len, 1f);
        float standX = ax - tdx * 34f, standZ = az - tdz * 34f;
        p.Position = new Vector3(standX - ox, Gen10Terrain.HeightD(standX, standZ) + 2.0f, standZ - oz);
        await Frames(4);
        float ox2 = (float)WorldOrigin.X, oz2 = (float)WorldOrigin.Z;

        Node3D village = null;
        for (int k = 0; k < 60 && village == null; k++)
        {
            foreach (var c in Game.Structs.GetChildren())
                if (c is Node3D n && Mathf.Abs(n.Position.X - (ax - ox2)) < 0.5f && Mathf.Abs(n.Position.Z - (az - oz2)) < 0.5f) { village = n; break; }
            if (village == null) { Game.Structs.Tick(p.Position, 1.0); await Frames(2); }
        }
        var track = village?.GetNodeOrNull("Track") as Node3D;
        GD.Print($"OWSTRACKSHOT village={(village != null)} track={(track != null)}");

        // half past one in the afternoon, clock held so the shot keeps its light
        Game.CurrentWorld.clockRunning = false;
        Game.GameMinutes = 13 * 60 + 30;
        await Frames(6);

        float sx = ax + tdx * 16f - tdz * 1.6f, sz = az + tdz * 16f + tdx * 1.6f;
        p.Position = new Vector3(sx - ox2, Gen10Terrain.HeightD(sx, sz) + 3.0f, sz - oz2);
        float lx3 = ax + tdx * 85f, lz3 = az + tdz * 85f;
        p.Cam.LookAt(new Vector3(lx3 - ox2, Gen10Terrain.HeightD(lx3, lz3) + 0.4f, lz3 - oz2));
        await Settle();
        await Frames(12);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b93-track-day.png");
        GD.Print($"OWSTRACKSHOT saved minute={Game.GameMinutes:F0}");
        GetTree().Quit(track != null ? 0 : 1);
    }
}
