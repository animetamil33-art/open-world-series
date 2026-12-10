using Godot;

namespace OpenWorldSeries;

/// <summary>Measures what it would cost to carry water out to the far shell: how big the shell mesh is,
/// how long it takes to rebuild today, and how long one water test takes, so the two options can be priced.</summary>
public partial class FarWaterCostProbe : Node
{
    public Main Game;

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        await Frames(40);

        DistantTerrainShell shell = null;
        foreach (var n in GetTree().Root.FindChildren("*", "Node3D", true, false))
            if (n is DistantTerrainShell ds) { shell = ds; break; }
        if (shell != null)
            GD.Print($"OWSFAR shell verts={shell.VertexCount} surfaces={shell.SurfaceCount} lastBuildMs={shell.LastBuildMs:F1} maxSliceMs={shell.MaxSliceMs:F2} slices={shell.SliceCount} commits={shell.CommitCount}");
        else GD.Print("OWSFAR shell not found");

        int farTiles = 0;
        foreach (var n in GetTree().Root.FindChildren("Far_*", "MeshInstance3D", true, false)) farTiles++;
        int waterTiles = 0;
        foreach (var n in GetTree().Root.FindChildren("Water_*", "MeshInstance3D", true, false)) waterTiles++;
        GD.Print($"OWSFAR nearTiles={farTiles} waterTiles={waterTiles}");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        const int N = 20000;
        double acc = 0;
        for (int i = 0; i < N; i++) acc += Gen10Terrain.SignedD(i * 0.73, i * 1.31);
        sw.Stop();
        double perUs = sw.Elapsed.TotalMilliseconds * 1000.0 / N;
        GD.Print($"OWSFAR waterTest avg={perUs:F3}us per sample (sink={acc:F0})");

        double ringArea = 1344.0 * 1386.0 - 378.0 * 378.0;
        double quads = ringArea / (12.0 * 12.0);
        GD.Print($"OWSFAR ringArea={ringArea / 1e6:F2}km2 quadsAt12m={quads:F0} waterTestCostMs={(quads * perUs) / 1000.0:F1}");
        double verts12 = (1344.0 / 12.0 + 1) * (1386.0 / 12.0 + 1);
        GD.Print($"OWSFAR vertsAt12m={verts12:F0} vertexTintCostMs={(verts12 * perUs) / 1000.0:F1}");
        GD.Print("OWSFARDONE");
        GetTree().Quit(0);
    }
}
