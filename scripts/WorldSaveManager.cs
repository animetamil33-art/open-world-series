using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Save/load for the C# version, format v1 with the same field set as the
/// JS save (position, look, wood, won, campfire, chopped and damaged trees).
/// Stored at user://ows_cs_save.json - separate from the JS version's save.
/// </summary>
public static class WorldSaveManager
{
    public const int SaveVersion = 1;
    public const string SavePath = "user://ows_cs_save.json";

    public sealed class SaveData
    {
        public int v { get; set; } = SaveVersion;
        public long t { get; set; }
        public float x { get; set; }
        public float z { get; set; }
        public float? y { get; set; }
        public float? carX { get; set; }
        public float? carZ { get; set; }
        public float? carYaw { get; set; }
        public bool flying { get; set; }
        public float yaw { get; set; }
        public float pitch { get; set; }
        public int wood { get; set; }
        public bool won { get; set; }
        public int packedCampfires { get; set; }
        public string[] hotbarItems { get; set; }
        public string[] inventoryItems { get; set; }
        public int selectedSlot { get; set; }
        public int? stone { get; set; }
        public int? stick { get; set; }
        public int? health { get; set; }
        public float? hunger { get; set; }
        public int? cookedMeats { get; set; }
        public List<string> picked { get; set; }
        public List<string> structures { get; set; } // optional: placed house pieces as "type,ix,iz,r"; older saves omit it
        public bool? axe { get; set; }
        public bool? pickaxe { get; set; } // optional: wooden axe crafted; older saves omit it
        public int? gameMinutes { get; set; } // optional: older saves omit it and start at 06:30
        public FirePos fire { get; set; }
        public List<FirePos> fires { get; set; } // optional (b136): every campfire in the world; older saves carry one in fire
        public List<int> chopped { get; set; } = new();
        public Dictionary<string, long> choppedAt { get; set; } = new();
        public Dictionary<string, int> hurt { get; set; } = new();
        public Dictionary<string, int> applesPicked { get; set; } // optional (generator 9): apples taken per tree id; older saves omit it
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, int> orchardApplesPicked { get; set; } // optional, keyed per generated orchard tree, no regrowth
        public Dictionary<string, long> appleRegrowAt { get; set; } // optional: when the next fruit returns, UTC ms
        public int? apples { get; set; } // optional: apples carried; older saves omit it
        public List<string> pickedPlants { get; set; } // optional (b75): ids of flowers and mushrooms already collected; older saves omit it
        public int? flowers { get; set; } // optional: flowers carried
        public int? mushrooms { get; set; } // optional: mushrooms carried
        public int? stews { get; set; } // optional (b77): mushroom stews cooked
        public int? fireDye { get; set; } // optional (b77): campfire flame dye colour index
        public List<string> openedCrates { get; set; } // optional (b89): ruin crates already opened, as "i:j:n"; older saves omit it
        public double? originX { get; set; } // optional (generator 7): origin offset; x/z below are local to it. Older saves omit it (origin 0).
        public double? originZ { get; set; }
    }

    public sealed class FirePos
    {
        public float x { get; set; }
        public float z { get; set; }
    }

    public static bool Save(SaveData data, string path = null)
    {
        long previous=data.t;
        data.t = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool saved=SaveFileWriter.Write(path??SavePath,JsonSerializer.Serialize(data));
        if(!saved)data.t=previous;
        return saved;
    }

    public static SaveData Load(string path = null)
    {
        path ??= SavePath;
        if (!FileAccess.FileExists(path)) return null;
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) return null;
        try
        {
            var d = JsonSerializer.Deserialize<SaveData>(f.GetAsText());
            if (d == null || d.v != SaveVersion) return null;
            if (!float.IsFinite(d.x) || !float.IsFinite(d.z)) return null;
            d.pitch = Mathf.Clamp(d.pitch, -1.35f, 1.35f);
            d.chopped ??= new List<int>();
            d.choppedAt ??= new Dictionary<string, long>();
            d.hurt ??= new Dictionary<string, int>();
            return d;
        }
        catch
        {
            return null;
        }
    }

    public static string SaveInfoText(string path = null)
    {
        var d = Load(path);
        if (d == null) return "No saved game yet";
        var dt = System.DateTimeOffset.FromUnixTimeMilliseconds(d.t).ToLocalTime();
        return $"Last save {dt:MMM d, HH:mm}";
    }
}
