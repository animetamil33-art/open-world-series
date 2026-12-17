using Godot;

namespace OpenWorldSeries;

/// <summary>Street lights along the new map's streets: a pole on the verge, an arm over the carriageway and a lamp head.
/// Instanced in two MultiMeshes, so the whole city costs two draw calls.</summary>
public static class StreetLights
{
    public static int Build(Node3D parent)
    {
        const float spacing = 30f;
        const float poleH = 6.2f;
        float side = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + 0.5f;
        var at = new System.Collections.Generic.List<(Vector3 pos, float yaw)>();

        for (int i = 0; i < StreetBuilder.NsX.Length; i++)
        {
            float sx = StreetBuilder.NsX[i];
            for (float z = StreetBuilder.ZFromNs + 22f; z <= StreetBuilder.ZToNs - 22f; z += spacing)
            {
                if (NearJunction(sx, z, 13f)) continue;
                float sgn = ((int)((z - StreetBuilder.ZFromNs) / spacing) & 1) == 0 ? 1f : -1f;
                float x = sx + sgn * side;
                if (CityWorld.WallAt(x, z)) continue;
                at.Add((new Vector3(x, MapImport.HeightAt(x, z), z), sgn > 0 ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f));
            }
        }
        for (int i = 0; i < StreetBuilder.EwZ.Length; i++)
        {
            float sz = StreetBuilder.EwZ[i];
            for (float x = StreetBuilder.XFromEw + 22f; x <= StreetBuilder.XToEw - 22f; x += spacing)
            {
                if (NearJunction(x, sz, 13f)) continue;
                float sgn = ((int)((x - StreetBuilder.XFromEw) / spacing) & 1) == 0 ? 1f : -1f;
                float z = sz + sgn * side;
                if (CityWorld.WallAt(x, z)) continue;
                at.Add((new Vector3(x, MapImport.HeightAt(x, z), z), sgn > 0 ? Mathf.Pi : 0f));
            }
        }
        if (at.Count == 0) return 0;

        var pole = new CylinderMesh
        {
            TopRadius = 0.07f, BottomRadius = 0.11f, Height = poleH, RadialSegments = 6, Rings = 1,
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.25f, 0.27f), Roughness = 0.55f, Metallic = 0.4f },
        };
        var head = new BoxMesh
        {
            Size = new Vector3(0.9f, 0.16f, 0.34f),
            Material = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.96f, 0.82f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.93f, 0.72f),
                EmissionEnergyMultiplier = 0.6f,
                Roughness = 0.4f,
            },
        };
        var armMesh = new BoxMesh
        {
            Size = new Vector3(0.07f, 0.07f, 1.7f),
            Material = pole.Material,
        };
        var arms = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = armMesh, InstanceCount = at.Count };
        var poles = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = pole, InstanceCount = at.Count };
        var heads = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = head, InstanceCount = at.Count };
        for (int i = 0; i < at.Count; i++)
        {
            var (pos, yaw) = at[i];
            var basis = Basis.Identity.Rotated(Vector3.Up, yaw);
            poles.SetInstanceTransform(i, new Transform3D(basis, pos + Vector3.Up * (poleH * 0.5f)));
            // the head reaches out over the carriageway, on the side the arm points at
            var reach = basis * new Vector3(0f, 0f, 1.6f);
            // the arm joins the top of the pole to the head, so the lamp does not float in the sky
            arms.SetInstanceTransform(i, new Transform3D(basis, pos + Vector3.Up * (poleH - 0.06f) + reach * 0.5f));
            heads.SetInstanceTransform(i, new Transform3D(basis, pos + Vector3.Up * (poleH - 0.1f) + reach));
        }
        var armNode = new MultiMeshInstance3D { Name = "StreetLightArms", Multimesh = arms };
        var poleNode = new MultiMeshInstance3D { Name = "StreetLightPoles", Multimesh = poles };
        var headNode = new MultiMeshInstance3D { Name = "StreetLightHeads", Multimesh = heads };
        parent.AddChild(armNode);
        parent.AddChild(poleNode);
        parent.AddChild(headNode);
        GD.Print($"OWSLIGHTS poles={at.Count}");
        return at.Count;
    }

    private static bool NearJunction(float x, float z, float reach)
    {
        foreach (var sx in StreetBuilder.NsX)
            if (Mathf.Abs(x - sx) < reach)
                foreach (var sz in StreetBuilder.EwZ)
                    if (Mathf.Abs(z - sz) < reach) return true;
        return false;
    }
}
