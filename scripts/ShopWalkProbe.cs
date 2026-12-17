using Godot;

namespace OpenWorldSeries;

/// <summary>--owsshopwalk: stand on the pavement ten metres from an open shop counter and walk straight at it, then
/// print how close he actually gets. A frame of him near a shop proves nothing; a metre figure does.</summary>
public partial class ShopWalkProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f, _walkFrames, _still;
    private Vector3 _target, _last;
    private bool _walking;
    private float _startD;
    private CityShops _shops;

    public override void _Ready() { _shops = Game?.GetNodeOrNull<CityShops>("CityShops"); }

    public override void _Process(double delta)
    {
        _f++;
        if (_shops == null) { if (_f > 60) GetTree().Quit(); return; }
        var pl = Game.PlayerNode;
        if (_f == 14)
        {
            var p = pl.Position;
            float best = 1e9f; int bi = -1;
            for (int i = 0; i < _shops.BoardPositions.Count; i++)
            {
                var b = _shops.BoardPositions[i];
                float d = new Vector2(b.X - p.X, b.Z - p.Z).Length();
                if (d < best) { best = d; bi = i; }
            }
            if (bi < 0) { GD.Print("OWSSHOPWALK no boards"); GetTree().Quit(); return; }
            _target = _shops.BoardPositions[bi];
            var face = _shops.BoardFaces[bi];
            var stand = _target - face * 10f;
            pl.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
            var look = _target - pl.Position;
            pl.Yaw = Mathf.Atan2(-look.X, -look.Z);
            pl.Pitch = 0f;
            _startD = new Vector2(_target.X - pl.Position.X, _target.Z - pl.Position.Z).Length();
            _last = pl.Position;
            pl.MoveY = -1f;   // walk pace
            _walking = true;
            GD.Print($"OWSSHOPWALK board=({_target.X:F1},{_target.Y:F1},{_target.Z:F1}) stand=({stand.X:F1},{stand.Z:F1}) " +
                     $"startD={_startD:F2}m eyeY={pl.Position.Y:F2} pavementTop={MapImport.HeightAt(stand.X, stand.Z) + 0.15f:F2}");
        }
        if (!_walking) return;
        _walkFrames++;
        pl.MoveY = -1f;   // hold the walk input every frame; the input layer clears it
        var pos = pl.Position;
        if (new Vector2(pos.X - _last.X, pos.Z - _last.Z).Length() < 0.004f) _still++; else _still = 0;
        _last = pos;
        if ((_still < 6 || _walkFrames < 30) && _walkFrames < 220) return;
        pl.MoveY = 0f;
        float endD = new Vector2(_target.X - pos.X, _target.Z - pos.Z).Length();
        GD.Print($"OWSSHOPWALK stopped after {_walkFrames} frames at=({pos.X:F1},{pos.Z:F1}) endD={endD:F2}m " +
                 $"walked={_startD - endD:F2}m eyeY={pos.Y:F2} reached={(endD <= 2.5f ? "yes" : "no")}");
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-shopwalk.png");
        GD.Print("OWSSHOPWALK saved");
        _walking = false;
        GetTree().Quit();
    }
}
