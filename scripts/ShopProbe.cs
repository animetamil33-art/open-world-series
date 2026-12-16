using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owsshops: counts the boards and photographs a street where several are readable, plus one board
/// close up so the Tamil lettering can be checked for shape and joining.</summary>
public partial class ShopProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private int _shots;
    private int _best = -1;
    private Vector3 _closeAt;

    public override void _Process(double delta)
    {
        _f++;
        var shops = Game.GetNodeOrNull<CityShops>("CityShops");
        if (shops == null) { if (_f > 30) GetTree().Quit(); return; }
        if (_f == 20)
        {
            GD.Print($"OWSSHOPPROBE shops={shops.ShopCount} positions={shops.BoardPositions.Count}");
            // the board with the most neighbours within 30 m: a street with several signs in one view
            int best = -1, bestCount = -1;
            for (int i = 0; i < shops.BoardPositions.Count; i++)
            {
                int n = 0;
                for (int j = 0; j < shops.BoardPositions.Count; j++)
                    if (i != j && shops.BoardPositions[i].DistanceTo(shops.BoardPositions[j]) < 30f) n++;
                if (n > bestCount) { bestCount = n; best = i; }
            }
            if (best >= 0)
            {
                var p = Game.PlayerNode;
                var at = shops.BoardPositions[best];
                var face = shops.BoardFaces[best];
                // stand on the pavement a dozen metres back along the row, looking down the street, so the
                // boards recede one behind another instead of being seen edge on
                var along = new Vector3(-face.Z, 0f, face.X);
                var stand = at + face * 3.4f - along * 13f;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = at + new Vector3(0f, 1.2f, 0f) - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                _closeAt = at;
                _best = best;
                GD.Print($"OWSSHOPPROBE street board=({at.X:F1},{at.Z:F1}) neighbours30m={bestCount} stand=({p.Position.X:F1},{p.Position.Z:F1}) d={p.Position.DistanceTo(at):F1}m");
            }
        }
        if (_f >= 24 && _f <= 32 && (_f - 24) % 4 == 0)
        {
            var shops2 = Game.GetNodeOrNull<CityShops>("CityShops");
            if (shops2 != null && shops2.BoardPositions.Count > 0 && _best >= 0)
            {
                int variant = (_f - 24) / 4;
                var at = shops2.BoardPositions[_best];
                var face = shops2.BoardFaces[_best];
                var along = new Vector3(-face.Z, 0f, face.X);
                Vector3 stand = variant switch
                {
                    0 => at + face * 20f + along * 2f,
                    1 => at + face * 23f - along * 4f,
                    _ => at + face * 26f + along * 6f,
                };
                var p = Game.PlayerNode;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = at + new Vector3(0f, 0.6f, 0f) - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                Shot("street" + (variant + 1));
            }
        }
        if (_f == 28)
        {
            // close up on one board, 5 m away and slightly below it, to read the lettering
            var p = Game.PlayerNode;
            var shops2 = Game.GetNodeOrNull<CityShops>("CityShops");
            if (shops2 != null && shops2.BoardPositions.Count > 0)
            {
                var at = _closeAt;
                var face = shops2.BoardFaces[0];
                for (int i = 0; i < shops2.BoardPositions.Count; i++)
                    if (shops2.BoardPositions[i].DistanceTo(_closeAt) < 0.1f) { face = shops2.BoardFaces[i]; break; }
                var stand = at + face * 5.2f;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = at - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                GD.Print($"OWSSHOPPROBE close board=({at.X:F1},{at.Z:F1}) stand=({p.Position.X:F1},{p.Position.Z:F1}) d={p.Position.DistanceTo(at):F1}m");
            }
        }
        if (_f == 32) Shot("close");
        if (_f > 36) GetTree().Quit();
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-shops-" + name + ".png");
        GD.Print($"OWSSHOPPROBE saved /downloads/city-shops-{name}.png");
        _shots++;
    }
}
