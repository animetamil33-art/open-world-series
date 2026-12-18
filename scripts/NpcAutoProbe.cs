using Godot;

namespace OpenWorldSeries;

/// <summary>--owsnpcauto &lt;tag&gt;: the NPC auto at his own 08:30. One held auto photographed from the pavement so the
/// driver at the bars can be seen, then the street he spawns on with a live auto, shot the moment one is close enough
/// to read, and the distance the whole traffic covered in the run so "it moves" is a number.</summary>
public partial class NpcAutoProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private string _tag = "a";
    private float _x, _z, _pitch, _up, _yaw;
    private CityTraffic _traffic;
    private float _travelled0;
    private bool _portrait, _street;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--owsnpcauto") _tag = args[i + 1];
    }

    public override void _Process(double delta)
    {
        _f++;
        Game.GameMinutes = 8 * 60 + 30;
        if (_f == 3)
        {
            var clouds = Game.GetNodeOrNull<AnimeClouds>("AnimeClouds");
            if (clouds != null) clouds.Frozen = true;
            var people = Game.GetNodeOrNull<Node3D>("CityPeople");
            if (people != null) people.Visible = false;   // a walker in front of the auto proves nothing
            _traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            _travelled0 = _traffic?.TravelledMetres ?? 0f;
            // the held auto has to be put at road height: a body placed at y = 0 sinks under the street
            float gy = Game.PlayerNode.GroundHeight(2.2f, 240f) + CityTraffic.RideHeight;
            bool held = _traffic?.FreezeRickshawAt(new Vector3(2.2f, gy, 240f), new Vector3(0f, 0f, -1f)) ?? false;
            GD.Print($"OWSNPCAUTO tag={_tag} portraitHeld={held} travelled0={_travelled0:F0}");
            Look(7.0f, 233.0f, 0.9f, new Vector3(2.2f, gy + 0.9f, 240f), 0f);
        }
        if (_f >= 4) Stand();
        if (_f == 12 && !_portrait)
        {
            _portrait = true;
            Save("closeup");
            Look(0f, 236f, 0f, null, 0.02f);   // the street he spawns on, looking down it
        }
        if (_portrait && !_street && _f > 13)
        {
            Vector3 near = default;
            float d = _traffic != null ? _traffic.NearestRickshawAhead(new Vector3(_x, 8.6f, _z), new Vector3(0f, 0f, -1f), 40f, out near) : 999f;
            if (d < 22f || _f > 140)
            {
                _street = true;
                GD.Print($"OWSNPCAUTO liveNearest={d:F1}m atFrame={_f}");
                Save("street");
                float travelled = (_traffic?.TravelledMetres ?? 0f) - _travelled0;
                GD.Print($"OWSNPCAUTO travelled={travelled:F0}m network={_traffic?.RouteMetres:F0}m cars={_traffic?.CarCount} " +
                         $"rickshaws={_traffic?.RickshawCount} stopped={_traffic?.StoppedCars()}");
                GetTree().Quit();
            }
        }
    }

    private void Look(float x, float z, float up, Vector3? at, float pitch)
    {
        _x = x; _z = z; _up = up; _pitch = pitch;
        _yaw = at.HasValue ? Mathf.Atan2(-(at.Value.X - x), -(at.Value.Z - z)) : 0f;
    }

    private void Stand()
    {
        var p = Game.PlayerNode;
        p.Position = new Vector3(_x, p.GroundHeight(_x, _z) + WorldSettings.EyeHeight + _up, _z);
        p.Yaw = _yaw;
        p.Pitch = _pitch;
    }

    private void Save(string view)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        string path = $"/downloads/npcauto-{_tag}-{view}.png";
        im.SavePng(path);
        GD.Print($"OWSNPCAUTO shot {path}");
    }
}
