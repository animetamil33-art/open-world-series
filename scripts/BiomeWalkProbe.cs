using Godot;
namespace OpenWorldSeries;
/// <summary>b69 evidence: in-game shots of a generator 8 world, one per biome region, so the
/// blended ground reads as places instead of patches.</summary>
public partial class BiomeWalkProbe : Node
{
    public Main Game;
    async System.Threading.Tasks.Task Settle()
    {
        var st = Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
        for (int i = 0; i < 900; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    void Shot(string n) => Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/b69-" + n + ".png");

    /// <summary>Nearest point to the spawn whose biome is one of the wanted kinds.</summary>
    Vector2 Find(System.Collections.Generic.HashSet<Biome> want, Vector2 from, float maxR)
    {
        Vector2 best = from; float bestD = 1e9f;
        for (int r = 40; r <= maxR; r += 40)
            for (int k = 0; k < 24; k++)
            {
                float a = k * Mathf.Tau / 24f;
                float x = from.X + Mathf.Cos(a) * r, z = from.Y + Mathf.Sin(a) * r;
                float h = TerrainNoise.HeightAtFar(x, z);
                if (h < 2.5f) continue;
                if (!want.Contains(BiomeGenerator.BiomeAt(x, z, h, 0.2f))) continue;
                float d = r;
                if (d < bestD) { bestD = d; best = new Vector2(x, z); }
            }
        return best;
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        await Settle();
        Shot("gen8-spawn");
        GD.Print($"OWSBIOMEWALK spawn local=({p.Position.X:F0},{p.Position.Z:F0}) biome={BiomeGenerator.BiomeAt(p.Position.X, p.Position.Z, TerrainNoise.HeightAtFar(p.Position.X, p.Position.Z), 0.2f)}");

        var spots = new (string name, Biome[] want)[]
        {
            ("forest", new[]{ Biome.Forest, Biome.Woodland }),
            ("dry", new[]{ Biome.DryPlains, Biome.Desert }),
            ("cold", new[]{ Biome.SnowRegion, Biome.SnowPeaks }),
        };
        var from = new Vector2(p.Position.X, p.Position.Z);
        foreach (var (name, want) in spots)
        {
            var at = Find(new System.Collections.Generic.HashSet<Biome>(want), from, 6000f);
            float h = TerrainNoise.HeightAtFar(at.X, at.Y);
            p.Position = new Vector3(at.X, h + WorldSettings.EyeHeight, at.Y);
            p.Pitch = -0.04f; p.Cam.Rotation = new Vector3(p.Pitch, p.Yaw, 0);
            await Settle();
            var b = BiomeGenerator.BiomeAt(at.X, at.Y, h, 0.2f);
            Shot("gen8-" + name);
            GD.Print($"OWSBIOMEWALK {name} at=({at.X:F0},{at.Y:F0}) dist={at.DistanceTo(from):F0} h={h:F1} biome={b} colour={BiomeGenerator.GroundColorAt(at.X, at.Y, h, 0.2f).ToHtml(false)}");
        }
        GD.Print("OWSBIOMEWALKDONE");
        GetTree().Quit();
    }
}
