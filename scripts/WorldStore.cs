using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Multiple saved worlds. An index at user://ows_worlds.json lists the worlds;
/// each world's save lives at user://worlds/<id>.json in the SaveData format.
/// A pre-worlds save (user://ows_cs_save.json) migrates to World 1 with the
/// legacy seed on first launch; the old file is left on disk untouched.
/// </summary>
public static class WorldStore
{
    public const string IndexPath = "user://ows_worlds.json";
    public const string WorldsDir = "user://worlds";

    public sealed class WorldEntry
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public int seed { get; set; }
        public int generator { get; set; } = 1; // missing field means preserve old generator, any seed
        public int spawnVersion { get; set; } // missing keeps historical origin
        public float spawnX { get; set; }
        public float spawnZ { get; set; }
        public float spawnYaw { get; set; }
        public string mode { get; set; } = "survival";
        public string difficulty { get; set; } = "normal";
        public bool treeRegrowth { get; set; } = true;
        public bool clockRunning { get; set; } = true;
        public bool showCoordinates { get; set; }
        // an imported world: the authored height image and how it maps onto metres. Empty on procedural
        // worlds, which is every world that exists today.
        public string mapPath { get; set; } = "";
        public float mapScale { get; set; } = 1f;
        public float mapMin { get; set; }
        public float mapMax { get; set; } = 60f;
        public float mapWater { get; set; } = 8f;
        public long created { get; set; }
        public long played { get; set; }
    }

    public sealed class Index
    {
        public int v { get; set; } = 1;
        public List<WorldEntry> worlds { get; set; } = new();
        public string current { get; set; } = "";
        public bool pendingPlay { get; set; }   // set before a scene reload: enter the game, not the menu
    }

    public static long Now() => System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static string WorldPath(string id) => $"{WorldsDir}/{id}.json";

    public static Index LoadIndex()
    {
        if (!FileAccess.FileExists(IndexPath)) return null;
        using var f = FileAccess.Open(IndexPath, FileAccess.ModeFlags.Read);
        if (f == null) return null;
        try { var d = JsonSerializer.Deserialize<Index>(f.GetAsText()); return d == null || d.v != 1 || d.worlds.Count == 0 ? null : d; }
        catch { return null; }
    }

    public static bool SaveIndex(Index idx)
    {
        return SaveFileWriter.Write(IndexPath,JsonSerializer.Serialize(idx));
    }

    /// <summary>Load the index, or create it on first run, adopting any legacy save as World 1.</summary>
    public static Index EnsureReady()
    {
        DirAccess.MakeDirRecursiveAbsolute(WorldsDir);
        var idx = LoadIndex();
        if (idx != null) return idx;
        idx = new Index();
        var w1 = new WorldEntry { id = "w1", name = "World 1", seed = WorldSeedManager.LegacySeed, created = Now() };
        var legacy = WorldSaveManager.Load();
        if (legacy != null)
        {
            w1.created = legacy.t > 0 ? legacy.t : Now();
            WorldSaveManager.Save(legacy, WorldPath(w1.id));   // copy; the legacy file stays as a backup
        }
        idx.worlds.Add(w1);
        idx.current = w1.id;
        SaveIndex(idx);
        return idx;
    }

    public static WorldEntry Current(Index idx) => idx.worlds.Find(w => w.id == idx.current) ?? idx.worlds[0];

    public static WorldEntry CreateNew(Index idx, int? chosenSeed=null, string name=null, string mode="survival", string difficulty="normal", bool treeRegrowth=true, bool clockRunning=true, bool showCoordinates=false)
    {
        var rng = new System.Random();
        int seed;
        if(chosenSeed.HasValue)seed=chosenSeed.Value;
        else do { seed = rng.Next(1, int.MaxValue); } while (idx.worlds.Exists(w => w.seed == seed));
        var e = new WorldEntry
        {
            id = "w" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
            name = string.IsNullOrWhiteSpace(name)?"World " + (idx.worlds.Count + 1):name.Trim(),
            mode=mode=="creative"?"creative":"survival",difficulty=difficulty is "easy" or "hard"?difficulty:"normal",treeRegrowth=treeRegrowth,clockRunning=clockRunning,showCoordinates=showCoordinates,
            seed = seed,
            generator = 13,
            created = Now(),
        };
        WorldSpawnManager.ChooseFor(e);
        idx.worlds.Add(e);
        idx.current = e.id;
        return e;
    }
    /// <summary>Remove one world: its index entry, its save file and its preview. Never touches other worlds.</summary>
    public static bool DeleteWorld(Index idx, string id)
    {
        int at = idx.worlds.FindIndex(w => w.id == id);
        if (at < 0) return false;
        idx.worlds.RemoveAt(at);
        foreach (var f in new[] { WorldPath(id), WorldPreview.PathFor(id) })
            if (FileAccess.FileExists(f)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(f));
        if (idx.worlds.Count == 0)
        {
            // Never leave the game with no world: make a fresh one the same way first launch does.
            var fresh = CreateNew(idx, null, "World 1");
            idx.current = fresh.id;
        }
        else if (idx.current == id) idx.current = idx.worlds[0].id;
        idx.pendingPlay = false;
        return SaveIndex(idx);
    }

    /// <summary>Copy saved progress byte-for-byte. Never reads or mutates the live session.</summary>
    public static WorldEntry DuplicateSaved(Index idx,WorldEntry source)
    {
        if(!idx.worlds.Contains(source))throw new System.InvalidOperationException("Source world is not in this index.");
        string from=WorldPath(source.id);bool saved=FileAccess.FileExists(from);
        if(saved&&WorldSaveManager.Load(from)==null)throw new System.InvalidOperationException("This world's save cannot be read. Copy cancelled.");
        var copy=JsonSerializer.Deserialize<WorldEntry>(JsonSerializer.Serialize(source));
        copy.id="w"+System.Guid.NewGuid().ToString("N").Substring(0,8);
        string stem=source.name.Length>31?source.name.Substring(0,31):source.name;copy.name=stem+" (Copy)";
        int suffix=2;while(idx.worlds.Exists(w=>w.name==copy.name)){copy.name=stem+" (Copy "+suffix+++")";}
        copy.created=Now();copy.played=0;
        // A new GUID normally guarantees this. Refuse rather than overwrite any colliding file.
        string path=WorldPath(copy.id);if(FileAccess.FileExists(path))throw new System.InvalidOperationException("Could not create a unique copy. Try again.");
        if(saved)
        {
            byte[] bytes=FileAccess.GetFileAsBytes(from);
            using(var f=FileAccess.Open(path,FileAccess.ModeFlags.Write))
            {
                if(f==null)throw new System.InvalidOperationException("Could not write a copy on this device.");
                f.StoreBuffer(bytes);f.Flush();
            }
            if(!System.Linq.Enumerable.SequenceEqual(bytes,FileAccess.GetFileAsBytes(path)))
            {DirAccess.RemoveAbsolute(path);throw new System.InvalidOperationException("Copy verification failed. Original is unchanged.");}
        }
        idx.worlds.Add(copy);
        if(!SaveIndex(idx)){idx.worlds.Remove(copy);if(saved)DirAccess.RemoveAbsolute(path);throw new System.InvalidOperationException("Could not save the copied world index.");}
        return copy;
    }

}
