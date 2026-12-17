using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Everything in the city he can walk into. His map is one imported mesh with no colliders on it, so the
/// buildings are made solid from the per-building boxes his generator wrote, and the street furniture is made solid
/// from the positions the systems that placed it already hold. One static body carries every shape, so the physics
/// pass has a single object to test rather than hundreds.</summary>
public partial class CityCollision : Node3D
{
    public OpenWorldSeries.Main Game;

    public int BuildingShapes { get; private set; }
    public int VehicleShapes { get; private set; }
    public int StallShapes { get; private set; }
    public int PoleShapes { get; private set; }
    public int PropShapes { get; private set; }
    public int StepShapes { get; private set; }
    public int TreeShapes { get; private set; }

    /// <summary>The building footprints the collider was built from, kept so a probe measures against the same
    /// boxes rather than against a second guess at where the walls are.</summary>
    public readonly List<(Vector3 min, Vector3 max)> Buildings = new();
    /// <summary>Trunk positions the collision pass made solid, so a probe can walk into one.</summary>
    public readonly List<(Vector3 at, float radius)> Trees = new();

    private StaticBody3D _solids;

    public override void _Ready()
    {
        _solids = new StaticBody3D { Name = "CitySolids", CollisionLayer = 1, CollisionMask = 0 };
        AddChild(_solids);
        BuildBuildings();
        BuildVehicles();
        BuildStreet();
        BuildTrees();
        GD.Print($"OWSCOLLISION buildings={BuildingShapes} vehicles={VehicleShapes} stalls={StallShapes} " +
                 $"poles={PoleShapes} props={PropShapes} stepsWalkOver={StepShapes} trees={TreeShapes} " +
                 $"shapes={_solids.GetChildCount()}");
    }

    private void Box(Vector3 centre, Vector3 size, float yaw = 0f, string name = "Solid")
    {
        var shape = new CollisionShape3D { Name = name, Shape = new BoxShape3D { Size = size }, Position = centre };
        if (yaw != 0f) shape.Rotation = new Vector3(0f, yaw, 0f);
        _solids.AddChild(shape);
    }

    private void Cylinder(Vector3 centre, float radius, float height, string name = "Solid")
    {
        _solids.AddChild(new CollisionShape3D
        {
            Name = name,
            Shape = new CylinderShape3D { Radius = radius, Height = height },
            Position = centre,
        });
    }

    private void BuildBuildings()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/buildings.json");
        if (string.IsNullOrEmpty(text)) { GD.Print("OWSCOLLISION no building boxes"); return; }
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var b in json["boxes"].AsGodotArray())
        {
            var d = b.AsGodotDictionary();
            var mn = d["min"].AsGodotArray();
            var mx = d["max"].AsGodotArray();
            var min = new Vector3((float)mn[0].AsDouble(), (float)mn[1].AsDouble(), (float)mn[2].AsDouble());
            var max = new Vector3((float)mx[0].AsDouble(), (float)mx[1].AsDouble(), (float)mx[2].AsDouble());
            Buildings.Add((min, max));
            // the box runs from the ground under the building to its roof, so nothing can be walked under or over
            var size = new Vector3(max.X - min.X, max.Y - min.Y + 4f, max.Z - min.Z);
            Box(new Vector3((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f - 2f, (min.Z + max.Z) * 0.5f), size, 0f, $"Building{BuildingShapes}");
            BuildingShapes++;
        }
    }

    /// <summary>True when a point is inside a building footprint, used before any push moves him: a push that
    /// lands inside geometry is refused and the vehicle stops instead.</summary>
    public bool InsideBuilding(Vector3 p, float margin = 0.30f)
    {
        foreach (var b in Buildings)
            if (p.X > b.min.X - margin && p.X < b.max.X + margin &&
                p.Z > b.min.Z - margin && p.Z < b.max.Z + margin && p.Y < b.max.Y + 1f)
                return true;
        return false;
    }

    private void BuildVehicles()
    {
        var street = Game?.GetNodeOrNull<CityStreet>("CityStreet");
        if (street != null)
            foreach (var (pos, yaw) in street.AutoSpots)
            {
                // the parked autos are 1.44 wide and 2.89 long on the ground; the box is that plus a hand's width
                Box(pos + new Vector3(0f, 0.85f, 0f), new Vector3(1.55f, 1.75f, 3.00f), yaw, $"ParkedAuto{VehicleShapes}");
                VehicleShapes++;
            }
        // the drivable car carries its own body, so it stays solid where he leaves it
        var car = Game?.GetNodeOrNull<CityCar>("CityCar");
        if (car != null)
        {
            var body = new StaticBody3D { Name = "CarSolid", CollisionLayer = 1, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = new Vector3(1.9f, 1.45f, 4.5f) },
                Position = new Vector3(0f, 0.78f, 0f),
            });
            car.AddChild(body);
            VehicleShapes++;
        }
    }

    private void BuildStreet()
    {
        var street = Game?.GetNodeOrNull<CityStreet>("CityStreet");
        if (street != null)
        {
            foreach (var (pos, face, along) in street.Stalls)
            {
                // 2.4 m along the pavement, 1.3 m deep from the wall, tall enough to stop him
                float yaw = Mathf.Atan2(along.X, along.Z);
                Box(pos + new Vector3(0f, 1.05f, 0f), new Vector3(1.30f, 2.10f, 2.40f), yaw, $"Stall{StallShapes}");
                StallShapes++;
            }
            int seen = street.PropParts.Count, skipped = 0, shown = 0;
            foreach (var (xf, shape) in street.PropParts)
            {
                var scale = xf.Basis.Scale.Abs();
                if (shown++ < 3) GD.Print($"OWSCOLLISION samplePart shape={shape} scale=({scale.X:F2},{scale.Y:F2},{scale.Z:F2}) y={xf.Origin.Y:F2}");
                // anything with a footprint and some height is something he can bump into; small goods on a step
                // (bottles, trays) are left alone so he can walk along the step instead of being fenced out
                if (scale.X < 0.18f || scale.Z < 0.18f || scale.Y < 0.18f) { skipped++; continue; }
                float bottom = xf.Origin.Y - scale.Y * 0.5f;
                if (bottom > 1.9f) { skipped++; continue; }         // overhead: an awning, not an obstacle
                float yaw = xf.Basis.GetEuler().Y;
                Box(xf.Origin, new Vector3(scale.X, scale.Y, scale.Z), yaw, $"Prop{PropShapes}");
                PropShapes++;
            }
            int thin = 0;
            foreach (var (xf2, shape2) in street.PropParts)
            {
                var sc = xf2.Basis.Scale.Abs();
                if (Mathf.Min(sc.X, Mathf.Min(sc.Y, sc.Z)) < 0.18f) thin++;
            }
            GD.Print($"OWSCOLLISION partsSeen={seen} partsSkipped={skipped} thinParts={thin}");
        }
        var signals = Game?.GetNodeOrNull<CitySignals>("CitySignals");
        if (signals != null)
            foreach (var p in signals.PolePositions)
            {
                Cylinder(p + new Vector3(0f, 1.55f, 0f), 0.14f, 3.1f, $"Pole{PoleShapes}");
                PoleShapes++;
            }
        var shops = Game?.GetNodeOrNull<CityShops>("CityShops");
        if (shops != null)
            foreach (var (pos, face, along, width) in shops.OpenFronts)
            {
                // the step itself stays walk-over on purpose: it is 0.35 m of slab at his feet and the walking
                // body's capsule sits 0.13 m off the ground, so a solid step stops him at every shopfront and he
                // can never reach a counter or a tea stall. The goods standing on the step are solid instead.
                StepShapes++;
            }
    }

    private void BuildTrees()
    {
        var city = Game?.GetNodeOrNull<CityTiles>("World/City");
        if (city == null) return;
        foreach (var (at, radius) in city.TreeTrunks())
        {
            Cylinder(at + new Vector3(0f, 1.3f, 0f), radius, 2.6f, $"Tree{TreeShapes}");
            Trees.Add((at, radius));
            TreeShapes++;
        }
    }
}
