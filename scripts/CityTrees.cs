using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Replaces the map's tree geometry, which reads as one dark blob per tree, with a real trunk and a layered
/// canopy. Two multimeshes, so 296 trees cost two draw calls and the colliders already built from the same trunk list
/// keep working.</summary>
public static class CityTrees
{
    public static int Build(Node3D parent, List<(Vector3 at, float radius)> trunks, int seed = 4177)
    {
        if (trunks.Count == 0) return 0;
        var rng = new System.Random(seed);

        var trunkMesh = new CylinderMesh
        {
            TopRadius = 0.62f, BottomRadius = 1f, Height = 1f, RadialSegments = 7, Rings = 1,
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.31f, 0.27f, 0.22f), Roughness = 0.96f },
        };
        var canopyMesh = new SphereMesh
        {
            Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 7,
            Material = new StandardMaterial3D
            {
                AlbedoColor = Colors.White,
                VertexColorUseAsAlbedo = true,
                Roughness = 0.92f,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            },
        };

        var trunks3D = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = trunkMesh, InstanceCount = trunks.Count,
        };
        var canopy = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true, Mesh = canopyMesh, InstanceCount = trunks.Count * 3,
        };

        int c = 0;
        for (int i = 0; i < trunks.Count; i++)
        {
            var (at, radius) = trunks[i];
            float yaw = (float)(rng.NextDouble() * Mathf.Tau);
            float size = 0.85f + (float)rng.NextDouble() * 0.45f;
            float trunkH = (2.9f + (float)rng.NextDouble() * 1.4f) * size;
            float r = Mathf.Max(radius, 0.18f) * size;
            trunks3D.SetInstanceTransform(i, new Transform3D(
                new Basis(Vector3.Up, yaw).Scaled(new Vector3(r * 2f, trunkH, r * 2f)),
                at + new Vector3(0f, trunkH * 0.5f, 0f)));

            // three overlapping layers, each smaller and set slightly off the one below, so the silhouette is a
            // stack of shapes rather than a single sphere
            float crown = 1.9f * size;
            var basis = new Basis(Vector3.Up, yaw);
            for (int layer = 0; layer < 3; layer++)
            {
                float t = layer / 2f;
                float rad = crown * (1.0f - 0.30f * t);
                var off = new Vector3((float)(rng.NextDouble() - 0.5) * 0.5f, trunkH * (0.62f + 0.26f * t), (float)(rng.NextDouble() - 0.5) * 0.5f);
                var b = basis.Scaled(new Vector3(rad, rad * (0.72f + 0.12f * t), rad));
                canopy.SetInstanceTransform(c, new Transform3D(b, at + off));
                float v = (float)rng.NextDouble();
                var col = new Color(0.13f + 0.07f * t + v * 0.03f, 0.30f + 0.14f * t + v * 0.05f, 0.11f + 0.06f * t + v * 0.03f);
                canopy.SetInstanceColor(c, col);
                c++;
            }
        }

        parent.AddChild(new MultiMeshInstance3D { Name = "CityTreeTrunks", Multimesh = trunks3D });
        parent.AddChild(new MultiMeshInstance3D { Name = "CityTreeCanopies", Multimesh = canopy });
        GD.Print($"OWSTREES built={trunks.Count} canopyInstances={c}");
        return trunks.Count;
    }
}
