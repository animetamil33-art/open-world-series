using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

public partial class FordProbe : Node
{
    public Main Game;
    int failures;
    void Check(bool ok, string name) { GD.Print($"OWSFORD {(ok ? "PASS" : "FAIL")} {name}"); if (!ok) failures++; }
    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task Settle()
    {
        var st = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 400; i++)
        {
            await Frame();
            if (i >= 20 && st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) return;
        }
        Check(false, "terrain settled");
    }
    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false);
        Game.CurrentWorld.clockRunning = false; Game.GameMinutes = 640;
        float best = float.MaxValue; StructureField.Ford chosen = default;
        int pairs = 0, count = 0;
        for (int j = -10; j <= 10; j++)
            for (int i = -10; i <= 10; i++)
            {
                if (!StructureField.TrackPartner(i, j, out int pi, out int pj, out float ax, out float az, out float bx, out float bz, out float len)
                    || !StructureField.LaysTrack(i, j, pi, pj) || len < 34f) continue;
                pairs++;
                ulong h = StructureField.Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
                var pts = StructureField.TrackPoints(ax, az, bx, bz, len, h, pi, pj).Points;
                var crossings = StructureField.FordsOnTrack(ax, az, pts);
                if (crossings.Count != 0)
                    Check(crossings.SequenceEqual(StructureField.FordsOnTrack(ax, az, pts)), "same seed produces identical crossings");
                foreach (var c in crossings)
                {
                    count++; var f = c.Span; var mid = (f.A + f.B) * 0.5f;
                    float d = mid.LengthSquared();
                    GD.Print($"OWSFORD candidate village {i},{j} pos={mid} len={f.Length:F1} dir={f.Along}");
                    if (d < best) { best = d; chosen = f; }
                }
            }
        GD.Print($"OWSFORD search pairs={pairs} crossings={count}");
        if (count == 0) { GetTree().Quit(1); return; }
        var ford = chosen; var c0 = (ford.A + ford.B) * 0.5f;
        Vector3 Local(Vector2 pt, float y) => new(pt.X - (float)WorldOrigin.X, y, pt.Y - (float)WorldOrigin.Z);
        float G(Vector2 pt) => Gen10Terrain.HeightD(pt.X, pt.Y);
        p.Position = Local(ford.A, G(ford.A) + WorldSettings.EyeHeight);
        var midLocal = Local(c0, 0f);
        Game.Structs.WarmFordPosition(midLocal.X, midLocal.Z);
        Check(Game.Structs.FordSurface(midLocal.X, midLocal.Z, out _), "crossing can be loaded before the surrounding village ring");
        await Settle();
        for (int i = 0; i < 36; i++) Game.Structs.Tick(p.Position, 1);
        Check(Game.Structs.FordSurface(c0.X - (float)WorldOrigin.X, c0.Y - (float)WorldOrigin.Z, out float deck)
            && Mathf.IsEqualApprox(deck, ford.Height(0.5f)), "live crossing uses the generated deck height");
        Check(Gen10Terrain.WetD(c0.X, c0.Y), "river still runs below the deck");
        var h0 = ford.A - ford.Along * 0.65f;
        p.Position = Local(h0, G(h0) + WorldSettings.EyeHeight);
        p.Yaw = Mathf.Atan2(-ford.Along.X, -ford.Along.Y);
        p.SetProcess(true);
        float progress = 0, minHeightOnDeck = 100f;
        int ticks = 0;
        for (; ticks < 1200; ticks++)
        {
            p.MoveY = -1; await Frame();
            Vector2 now = new(p.X + (float)WorldOrigin.X, p.Z + (float)WorldOrigin.Z);
            progress = (now - ford.A).Dot(ford.Along);
            if (progress > 0.3f && progress < ford.Length - 0.3f)
                minHeightOnDeck = Mathf.Min(minHeightOnDeck, p.Position.Y - WorldSettings.EyeHeight - ford.Height(progress / ford.Length));
            if (progress > ford.Length + 0.5f) break;
        }
        p.MoveY = 0; p.SetProcess(false);
        GD.Print($"OWSFORD walked {progress:F2}/{ford.Length:F2}, feet vs stones {minHeightOnDeck:F3} ticks={ticks}");
        Check(progress > ford.Length + 0.5f && minHeightOnDeck > -0.12f && minHeightOnDeck < 0.3f, "player walks dry bank to bank without jumping or swimming");
        p.Position = Local(c0, ford.Height(0.5f) + WorldSettings.EyeHeight);
        p.Grounded = true;
        var save = Game.CollectSave();
        const string path = "user://probe-ford-roundtrip.json";
        bool saved = WorldSaveManager.Save(save, path);
        var loaded = WorldSaveManager.Load(path);
        DirAccess.RemoveAbsolute(path);
        if (loaded != null)
        {
            p.Position = Local(c0, G(c0) + WorldSettings.EyeHeight);
            Game.ApplySave(loaded, true);
        }
        Check(saved && loaded?.y != null && Mathf.Abs(p.Position.Y - (ford.Height(0.5f) + WorldSettings.EyeHeight)) < 0.12f, "saving on the stones and loading returns the player to the stones");
        var off = c0 + ford.Across * 2.5f;
        Check(Gen10Terrain.WetD(off.X, off.Y) && !Game.Structs.FordSurface(Local(off, 0).X, Local(off, 0).Z, out _), "water beside the crossing keeps normal swimming");
        var stand = ford.A - ford.Along * 6f + ford.Across * 3.6f;
        p.Position = Local(stand, Mathf.Max(G(stand), ford.Y0) + 2.6f);
        p.Cam.LookAt(Local(ford.A.Lerp(ford.B, 0.39f), ford.Height(0.39f) + 0.09f));
        for (int i = 0; i < 8; i++) await Frame();
        using (var image = Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b97-river-crossing.png");
        GD.Print($"OWSFORDDONE fail={failures}");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
