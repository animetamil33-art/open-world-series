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
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b78-blue-" + Tag + ".png");

        float wx = lx, wz = lz; bool got = false;
        for (float r = 0; r <= 160 && !got; r += 4)
            for (float a = 0; a < Mathf.Tau; a += Mathf.Pi / 24)
            {
                float cx = lx + Mathf.Cos(a) * r, cz = lz + Mathf.Sin(a) * r;
                if (Gen10Terrain.Wet(cx, cz, out _, out double d) && d > 0.25) { wx = cx; wz = cz; got = true; break; }
            }
        if (got)
        {
            // across the water: both shores along +x, stand back on the near bank and look across
            float xr = wx, xl = wx;
            while (xr < wx + 300 && Gen10Terrain.Wet(xr + 1, wz, out _, out _)) xr += 1;
            while (xl > wx - 300 && Gen10Terrain.Wet(xl - 1, wz, out _, out _)) xl -= 1;
            float wl = Gen10Terrain.WaterLevel(wx, wz);
            float bx = xl - 24f, bz = wz;
            float by = Gen10Terrain.Height(bx, bz);
            p.Position = new Vector3(bx - (float)WorldOrigin.X, by + 4.0f, bz - (float)WorldOrigin.Z);
            p.Cam.LookAt(new Vector3((xl + 12f) - (float)WorldOrigin.X, wl, wz - (float)WorldOrigin.Z));
            await Frames(10);
            using (var im2 = Game.GetViewport().GetTexture().GetImage())
                im2.SavePng("/downloads/b78-shore-" + Tag + ".png");

            // three-quarter view from up and back: shows the channel cut into the land
            p.Position = new Vector3((wx - 80f) - (float)WorldOrigin.X, wl + 34f, (wz + 46f) - (float)WorldOrigin.Z);
            p.Cam.LookAt(new Vector3(wx - (float)WorldOrigin.X, wl, wz - (float)WorldOrigin.Z));
            await Settle(600);
            await Frames(10);
            using (var im3 = Game.GetViewport().GetTexture().GetImage())
                im3.SavePng("/downloads/b78-channel-" + Tag + ".png");

            float g0 = Gen10Terrain.Height(xl - 1f, wz), g6 = Gen10Terrain.Height(xl - 7f, wz), g14 = Gen10Terrain.Height(xl - 15f, wz);
            GD.Print($"OWSBLUE shore water=({wx:F0},{wz:F0}) width={xr - xl:F0} bank=({bx:F0},{bz:F0}) eye={by + 4.0f:F1} waterLevel={wl:F2} shoreGround={g0:F2} ground6m={g6:F2} ground14m={g14:F2}");
            GD.Print($"OWSBLUE shore water=({wx:F0},{wz:F0}) bank=({bx:F0},{bz:F0}) eye={by + WorldSettings.EyeHeight:F1}");
        }
        if (got)
        {
            float wl = Gen10Terrain.WaterLevel(wx, wz);
            int found2 = 0;
            void Scan(Node n, int depth)
            {
                foreach (var ch in n.GetChildren())
                {
                    if (found2 < 24 && ch is Node3D n3)
                    {
                        var g = n3.GlobalPosition;
                        float dl = new Vector2(g.X - (wx - (float)WorldOrigin.X), g.Z - (wz - (float)WorldOrigin.Z)).Length();
                        if (dl < 40f && g.Y > wl - 1.2f && g.Y < wl + 2.5f && n3.IsVisibleInTree())
                        {
                            GD.Print($"OWSNEAR name={n3.Name} parent={n3.GetParent().Name} local=({g.X:F1},{g.Y:F2},{g.Z:F1}) d={dl:F1} wl={wl:F2}");
                            found2++;
                        }
                    }
                    if (depth < 6) Scan(ch, depth + 1);
                }
            }
            Scan(GetTree().Root, 0);
            GD.Print($"OWSNEAR total={found2}");
        }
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
