using Godot;
using System.Collections.Generic;
namespace OpenWorldSeries;

/// <summary>Prototype distant shell, exact 3m seam vertices, coarse interiors.</summary>
public partial class DistantTerrainShell : Node3D
{
    private Vector2I _center = new(int.MaxValue, int.MaxValue);
    public int VertexCount { get; private set; }
    public int SurfaceCount { get; private set; }
    public double LastBuildMs { get; private set; }
    public double MaxSliceMs { get; private set; }
    public int SliceCount { get; private set; }
    public int CommitCount { get; private set; }
    public bool Building => _build != null;
    public bool ExternalCommit;
    public bool ReplacementReady { get; private set; }
    public Vector2I ReadyCenter => _buildingCenter;
    public Vector2I Center => _center;
    private Vector2I _requested = new(int.MaxValue, int.MaxValue), _buildingCenter;
    private IEnumerator<int> _build;
    private Node3D _visible, _staging;
    private int _vertices, _surfaces;
    private double _buildMs;
    private static List<Rect2> Subtract(List<Rect2> input, Rect2 cut)
    {
        var result = new List<Rect2>();
        foreach (var r in input)
        {
            var hit = r.Intersection(cut);
            if (!hit.HasArea()) { result.Add(r); continue; }
            void Add(float x, float z, float w, float h) { if (w > 0 && h > 0) result.Add(new Rect2(x, z, w, h)); }
            Add(r.Position.X, r.Position.Y, r.Size.X, hit.Position.Y - r.Position.Y);
            Add(r.Position.X, hit.End.Y, r.Size.X, r.End.Y - hit.End.Y);
            Add(r.Position.X, hit.Position.Y, hit.Position.X - r.Position.X, hit.Size.Y);
            Add(hit.End.X, hit.Position.Y, r.End.X - hit.End.X, hit.Size.Y);
        }
        return result;
    }
    public void Ensure(Vector2I c)
    {
        _requested = c;
        if (_build != null || ReplacementReady || c == _center) return;
        _buildingCenter = c;
        _staging = new Node3D { Visible = false };
        AddChild(_staging);
        _vertices = _surfaces = 0; _buildMs = 0;
        _build = BuildReplacement(c).GetEnumerator();
    }
    public override void _Process(double delta)
    {
        if (_build == null) return;
        ulong start = Time.GetTicksUsec();
        bool active = true;
        do { active = _build.MoveNext(); }
        while (active && (Time.GetTicksUsec() - start) < 1500);
        double ms = (Time.GetTicksUsec() - start) / 1000.0;
        _buildMs += ms; SliceCount++; MaxSliceMs = System.Math.Max(MaxSliceMs, ms);
        if (active) return;
        _build.Dispose(); _build = null;
        ReplacementReady = true;
        if (!ExternalCommit) CommitReady();
    }
    public bool CommitReady()
    {
        if (!ReplacementReady) return false;
        if (_visible != null) { _visible.Visible = false; _visible.QueueFree(); }
        _visible = _staging; _staging = null; _visible.Visible = true;
        VertexCount = _vertices; SurfaceCount = _surfaces;
        LastBuildMs = _buildMs; _center = _buildingCenter; CommitCount++;
        ReplacementReady = false;
        if (!ExternalCommit && _requested != _center) Ensure(_requested);
        return true;
    }
    private IEnumerable<int> BuildReplacement(Vector2I c)
    {
        float x = c.X * 42f, z = c.Y * 42f;
        float lim = WorldSeedManager.GeneratorVersion>=7 ? 1e9f : WorldSeedManager.GeneratorVersion>=6 ? 119700f : 32760f;
        float x0 = Mathf.Max(-lim, x - 672), z0 = Mathf.Max(-lim, z - 672);
        float x1 = Mathf.Min(lim, x + 714), z1 = Mathf.Min(lim, z + 714);
        var rects = new List<Rect2> { new(x0, z0, x1 - x0, z1 - z0) };
        rects = Subtract(rects, new Rect2(x - 168, z - 168, 378, 378));
        rects = Subtract(rects, new Rect2(-210, -210, 420, 420));
        foreach (var r in rects)
        {
            var result = new DistantTerrain.BuildResult();
            foreach (int step in DistantTerrain.BuildSteps(r.Position.X, r.Position.Y, r.End.X, r.End.Y, result))
                yield return step;
            _vertices += result.Mesh.SurfaceGetArrayLen(0); _surfaces++;
            _staging.AddChild(new MeshInstance3D { Mesh = result.Mesh });
            yield return _surfaces;
        }
    }
    public override void _ExitTree() { _build?.Dispose(); _build = null; }
}
