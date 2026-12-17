using Godot;

namespace OpenWorldSeries;

/// <summary>Traffic signals at every junction of the new street grid. Poles, heads and lenses are MultiMesh instanced
/// so the whole city's signals cost four draw calls, and the lenses take their colour per instance, so a junction can
/// show red while the next one shows green. The cycle is the same one the old city used: green, amber, red.</summary>
public partial class GridSignals : Node3D
{
    private const float CycleSeconds = 18f, GreenSeconds = 9f, AmberSeconds = 3f;
    private const float PoleH = 3.4f;
    private readonly System.Collections.Generic.List<Vector3> _at = new();
    private readonly System.Collections.Generic.List<int> _junction = new();
    private MultiMesh _red, _amber, _green;
    private static readonly Color OnRed = new(0.95f, 0.16f, 0.12f);
    private static readonly Color OnAmber = new(1f, 0.66f, 0.10f);
    private static readonly Color OnGreen = new(0.16f, 0.92f, 0.34f);
    private static readonly Color Off = new(0.07f, 0.08f, 0.09f);

    public int Count => _at.Count;

    public override void _Ready()
    {
        float inset = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth * 0.7f;
        var poleMat = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.19f, 0.21f), Roughness = 0.7f, Metallic = 0.3f };
        var headMat = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.09f, 0.10f), Roughness = 0.8f };
        var poleMesh = new BoxMesh { Size = new Vector3(0.13f, PoleH, 0.13f), Material = poleMat };
        var headMesh = new BoxMesh { Size = new Vector3(0.62f, 1.9f, 0.26f), Material = headMat };
        var lensMesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.2f, Height = 0.05f, RadialSegments = 12 };
        var lensMat = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 0.35f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };

        for (int i = 0; i < StreetBuilder.NsX.Length; i++)
        {
            for (int j = 0; j < StreetBuilder.EwZ.Length; j++)
            {
                float sx = StreetBuilder.NsX[i], sz = StreetBuilder.EwZ[j];
                foreach (float ax in new[] { -1f, 1f })
                {
                    foreach (float az in new[] { -1f, 1f })
                    {
                        float x = sx + ax * inset, z = sz + az * inset;
                        if (CityWorld.WallAt(x, z)) continue;
                        _at.Add(new Vector3(x, MapImport.HeightAt(x, z), z));
                        _junction.Add(i * StreetBuilder.EwZ.Length + j);
                    }
                }
            }
        }
        if (_at.Count == 0) return;

        var poles = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = poleMesh, InstanceCount = _at.Count };
        var heads = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = headMesh, InstanceCount = _at.Count };
        _red = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = lensMesh, InstanceCount = _at.Count };
        _amber = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = lensMesh, InstanceCount = _at.Count };
        _green = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = lensMesh, InstanceCount = _at.Count };

        for (int k = 0; k < _at.Count; k++)
        {
            var pos = _at[k];
            // each pole turns its head toward the middle of its own junction, so it faces the traffic it controls
            float yaw = Mathf.Atan2(-(pos.X - Mathf.Sign(pos.X) * 0f), -(pos.Z - 0f));
            var toCentre = new Vector3(0f, 0f, 0f);
            var basis = Basis.Identity;
            var flat = new Vector3(pos.X, 0f, pos.Z);
            // face the junction centre, which is the grid crossing nearest this pole
            float cx = StreetBuilder.NsX[0], cz = StreetBuilder.EwZ[0];
            float bestD = float.MaxValue;
            foreach (var sx in StreetBuilder.NsX)
                foreach (var sz in StreetBuilder.EwZ)
                {
                    float d = new Vector2(pos.X - sx, pos.Z - sz).LengthSquared();
                    if (d < bestD) { bestD = d; cx = sx; cz = sz; }
                }
            toCentre = new Vector3(cx - pos.X, 0f, cz - pos.Z).Normalized();
            yaw = Mathf.Atan2(-toCentre.X, -toCentre.Z);
            basis = Basis.Identity.Rotated(Vector3.Up, yaw);

            poles.SetInstanceTransform(k, new Transform3D(basis, pos + Vector3.Up * (PoleH * 0.5f)));
            heads.SetInstanceTransform(k, new Transform3D(basis, pos + Vector3.Up * (PoleH + 0.95f)));
            var face = basis * new Vector3(0f, 0f, 0.16f);
            _red.SetInstanceTransform(k, new Transform3D(basis, pos + Vector3.Up * (PoleH + 1.5f) + face));
            _amber.SetInstanceTransform(k, new Transform3D(basis, pos + Vector3.Up * (PoleH + 0.95f) + face));
            _green.SetInstanceTransform(k, new Transform3D(basis, pos + Vector3.Up * (PoleH + 0.4f) + face));
        }

        AddChild(new MultiMeshInstance3D { Name = "SignalPoles", Multimesh = poles });
        AddChild(new MultiMeshInstance3D { Name = "SignalHeads", Multimesh = heads });
        AddChild(new MultiMeshInstance3D { Name = "SignalRed", Multimesh = _red, MaterialOverride = lensMat });
        AddChild(new MultiMeshInstance3D { Name = "SignalAmber", Multimesh = _amber, MaterialOverride = lensMat });
        AddChild(new MultiMeshInstance3D { Name = "SignalGreen", Multimesh = _green, MaterialOverride = lensMat });
        GD.Print($"OWSGRIDSIGNALS signals={_at.Count} junctions={StreetBuilder.NsX.Length * StreetBuilder.EwZ.Length} cycle={CycleSeconds:F0}s");
        Paint(0f);
    }

    public override void _Process(double delta)
    {
        if (_at.Count == 0) return;
        Paint((float)Time.GetTicksMsec() / 1000f);
    }

    private void Paint(float t)
    {
        for (int k = 0; k < _at.Count; k++)
        {
            // each junction runs the same cycle a few seconds apart, so a street does not show all green at once
            float phase = Mathf.PosMod(t + _junction[k] * 1.7f, CycleSeconds);
            Color r = Off, a = Off, g = Off;
            if (phase < GreenSeconds) g = OnGreen;
            else if (phase < GreenSeconds + AmberSeconds) a = OnAmber;
            else r = OnRed;
            _red.SetInstanceColor(k, r);
            _amber.SetInstanceColor(k, a);
            _green.SetInstanceColor(k, g);
        }
    }
}
