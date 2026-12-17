using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Parked cycles along his pavements: rows of the five roadster colours, one MultiMesh per colour, so a
/// row costs one draw call however many cycles stand in it.</summary>
public partial class CityBikes : Node3D
{
    public OpenWorldSeries.Main Game;
    public int ParkedCount { get; private set; }
    public int RowCount { get; private set; }
    public int ParkedTriangles { get; private set; }
    public static readonly string[] Colours = { "bicycle_black", "bicycle_maroon", "bicycle_green", "bicycle_blue", "bicycle_red" };

    private sealed class Walk { public Vector2[] P; public float[] Cum; public float Len; }
    private readonly List<Walk> _walks = new();
    private readonly List<(int colour, Vector3 pos, float yaw)> _bikes = new();
    private readonly List<(Vector3 pos, Vector3 dir, int count)> _rows = new();

    public override void _Ready()
    {
        LoadWalks();
        PlaceRows();
        BuildMeshes();
        GD.Print($"OWSBIKES walks={_walks.Count} rows={RowCount} parked={ParkedCount} colours={Colours.Length} parkedTris={ParkedTriangles}");
    }

    private void LoadWalks()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/people.json");
        if (string.IsNullOrEmpty(text)) return;
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var w in json["paths"].AsGodotArray())
        {
            var arr = w.AsGodotArray();
            if (arr.Count < 8) continue;
            var pts = new Vector2[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var v = arr[i].AsGodotArray();
                pts[i] = new Vector2((float)v[0].AsDouble(), (float)v[1].AsDouble());
            }
            var cum = new float[pts.Length];
            float total = 0f;
            for (int i = 1; i < pts.Length; i++) { total += pts[i].DistanceTo(pts[i - 1]); cum[i] = total; }
            if (total < 30f) continue;
            _walks.Add(new Walk { P = pts, Cum = cum, Len = total });
        }
    }

    private Vector2 Sample(Walk w, float s, out Vector2 dir)
    {
        s = Mathf.Clamp(s, 0f, w.Len - 0.01f);
        int i = 1;
        while (i < w.Cum.Length - 1 && w.Cum[i] < s) i++;
        float segLen = Mathf.Max(0.01f, w.Cum[i] - w.Cum[i - 1]);
        float t = Mathf.Clamp((s - w.Cum[i - 1]) / segLen, 0f, 1f);
        dir = (w.P[i] - w.P[i - 1]).Normalized();
        return w.P[i - 1].Lerp(w.P[i], t);
    }

    /// <summary>Rows spread along the pavements inside the town, at least 30 m apart, four to eight cycles each.</summary>
    private void PlaceRows()
    {
        int seed = 20251216;
        var used = new List<Vector2>();
        int colour = 0;
        foreach (var w in _walks)
        {
            for (float s = 12f; s < w.Len - 12f; s += 34f)
            {
                var p = Sample(w, s, out var dir);
                if (new Vector2(p.X, p.Y).Length() > 520f) continue;
                bool near = false;
                foreach (var u in used) if (u.DistanceTo(p) < 30f) { near = true; break; }
                if (near) continue;
                if (RowCount >= 4) break;
                seed = seed * 1103515245 + 12345;
                int count = 4;                 // his full model costs 40,658 triangles each: four to a row, four rows
                // parked perpendicular to the pavement, front wheel toward the road, shoulder to shoulder
                var across = new Vector2(dir.Y, -dir.X);
                // side by side ALONG the pavement, each cycle's front wheel toward the road
                var rowStart = p - dir * (0.375f * (count - 1));
                int placedHere = 0;
                for (int k = 0; k < count; k++)
                {
                    var at = rowStart + dir * (0.75f * k);
                    float y = MapImport.HeightAt(at.X, at.Y);
                    float yaw = Mathf.Atan2(across.X, across.Y);          // model front (+Z) faces the road
                    _bikes.Add((colour % Colours.Length, new Vector3(at.X, y, at.Y), yaw));
                    colour++;
                    placedHere++;
                }
                used.Add(p);
                _rows.Add((new Vector3(p.X, MapImport.HeightAt(p.X, p.Y), p.Y), new Vector3(dir.X, 0f, dir.Y), placedHere));
                RowCount++;
            }
        }
    }

    private void BuildMeshes()
    {
        var byColour = new List<(Vector3, float)>[Colours.Length];
        for (int i = 0; i < Colours.Length; i++) byColour[i] = new List<(Vector3, float)>();
        foreach (var b in _bikes) byColour[b.colour].Add((b.pos, b.yaw));
        for (int c = 0; c < Colours.Length; c++)
        {
            var art = VehicleArt.Get(Colours[c]);
            if (art == null) { GD.Print($"OWSBIKES missing {Colours[c]}"); continue; }
            var list = byColour[c];
            if (list.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = art.Mesh,
                InstanceCount = list.Count,
            };
            for (int i = 0; i < list.Count; i++)
            {
                var (pos, yaw) = list[i];
                float lean = (i % 2 == 0 ? 1f : -1f) * 0.14f;
                var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Back, lean);
                mm.SetInstanceTransform(i, new Transform3D(basis, pos - new Vector3(0f, art.Box.Position.Y, 0f)));
            }
            AddChild(new MultiMeshInstance3D { Name = "Parked_" + Colours[c], Multimesh = mm });
            ParkedTriangles += art.Triangles * list.Count;
            GD.Print($"OWSBIKES model={Colours[c]} tris={art.Triangles} box=({art.Box.Size.X:F2},{art.Box.Size.Y:F2},{art.Box.Size.Z:F2})m " +
                     $"instances={list.Count}");
        }
        ParkedCount = _bikes.Count;
    }

    /// <summary>Probe: the row with the most cycles, for a photograph.</summary>
    public bool BestRow(out Vector3 pos, out Vector3 dir, out int count)
    {
        pos = Vector3.Zero; dir = Vector3.Forward; count = 0;
        float bestClear = -1f;
        var people = Game?.GetNodeOrNull<CityPeople>("CityPeople");
        foreach (var r in _rows)
        {
            if (r.count < 5) continue;
            float clear = people != null ? people.NearestPersonDistance(r.pos) : 99f;
            if (clear > bestClear) { bestClear = clear; count = r.count; pos = r.pos; dir = r.dir; }
        }
        return count > 0;
    }
}
