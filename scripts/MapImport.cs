using Godot;

/// <summary>
/// Authored-map import, off by default and touching nothing that already exists. When the player passes
/// --owsmap=&lt;png&gt; the terrain height comes from that image instead of the procedural generators: the image is a
/// height field, one pixel per metres-per-pixel square, mapped from --owsmapmin to --owsmapmax metres. The water
/// plane comes from --owsmapwater (defaults to a level part-way up the range).
///
/// Nothing here runs unless the flag is present, so generator 10 and every saved world behave exactly as before.
/// </summary>
public static class MapImport
{
    public static bool Active { get; private set; }
    public static int Width { get; private set; }
    public static int HeightPx { get; private set; }
    public static float MetresPerPixel { get; private set; } = 1f;
    public static float MinMetres { get; private set; }
    public static float MaxMetres { get; private set; } = 60f;
    public static float WaterY { get; private set; } = 8f;
    public static float OriginX { get; private set; }
    public static float OriginZ { get; private set; }
    public static string Source { get; private set; } = "";

    private static float[] _h = System.Array.Empty<float>();   // 0..1 per pixel, row-major

    /// <summary>Switch the import off again, so a registration pass leaves the process as it found it.</summary>
    public static void Deactivate() { Active = false; }

    /// <summary>Activate the import from a world entry, with no command line involved.</summary>
    public static bool Set(string path, float metresPerPixel, float minMetres, float maxMetres, float waterY,
                           float originX = 0f, float originZ = 0f)
    {
        MetresPerPixel = metresPerPixel > 0 ? metresPerPixel : 1f;
        MinMetres = minMetres; MaxMetres = maxMetres; WaterY = waterY;
        OriginX = originX; OriginZ = originZ;
        return Load(path);
    }

    /// <summary>Reads the flags once. Safe to call more than once; the first call wins.</summary>
    public static void InitFromCmdline()
    {
        if (Active || _tried) return;
        _tried = true;
        string path = null;
        _scaleGiven = false; _waterGiven = false;
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--owsmap=")) path = a.Substring("--owsmap=".Length);
            else if (a.StartsWith("--owsmapscale=") && float.TryParse(a.Substring(14), out var s)) { MetresPerPixel = s; _scaleGiven = true; }
            else if (a.StartsWith("--owsmapmin=") && float.TryParse(a.Substring(12), out var mn)) MinMetres = mn;
            else if (a.StartsWith("--owsmapmax=") && float.TryParse(a.Substring(12), out var mx)) MaxMetres = mx;
            else if (a.StartsWith("--owsmapwater=") && float.TryParse(a.Substring(14), out var wy)) { WaterY = wy; _waterGiven = true; }
            else if (a.StartsWith("--owsmaporigin="))
            {
                var parts = a.Substring(14).Split(',');
                if (parts.Length == 2 && float.TryParse(parts[0], out var ox) && float.TryParse(parts[1], out var oz))
                { OriginX = ox; OriginZ = oz; }
            }
        }
        if (string.IsNullOrEmpty(path)) return;
        Load(path);
    }

    private static bool _tried;
    private static bool _scaleGiven, _waterGiven;
    /// <summary>Default edge-to-edge span when nobody says otherwise: the world that is visible today, the
    /// 378 m block plus the far ring, rounded up to 768 m.</summary>
    public const float DefaultSpanMetres = 768f;

    public static bool Load(string path)
    {
        var img = Image.LoadFromFile(path);
        if (img == null) { GD.Print($"OWSMAP load failed path={path}"); return false; }
        if (img.IsCompressed()) img.Decompress();
        img.Convert(Image.Format.Rgba8);
        Width = img.GetWidth();
        HeightPx = img.GetHeight();
        _h = new float[Width * HeightPx];
        float lo = 1f, hi = 0f;
        for (int y = 0; y < HeightPx; y++)
            for (int x = 0; x < Width; x++)
            {
                float v = img.GetPixel(x, y).V;      // luminance: a grey height image needs nothing else
                _h[y * Width + x] = v;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
        if (hi - lo < 1e-5f) { GD.Print($"OWSMAP flat image, refusing path={path}"); Active = false; return false; }
        Source = path;
        Active = true;
        if (!_scaleGiven && Width > 1)
        {
            MetresPerPixel = DefaultSpanMetres / (Width - 1);
            GD.Print($"OWSMAP span not given: chose {DefaultSpanMetres:F0}x{(HeightPx - 1) * MetresPerPixel:F0}m edge to edge " +
                     $"(the world that is visible today) at {MetresPerPixel:F2} m per pixel");
        }
        if (!_waterGiven)
        {
            WaterY = PercentileHeight(0.25f, out float share);
            GD.Print($"OWSMAP water not given: chose {WaterY:F2} m from the 25th percentile of the map's heights, " +
                     $"which puts water in the hollows and floods {share * 100f:F1}% of the map");
            if (share < 0.02f)
                GD.Print("OWSMAP WARNING the map has almost no ground below that level: it is flat or has no hollows, so there is no water to stand");
        }
        float spanX = (Width - 1) * MetresPerPixel, spanZ = (HeightPx - 1) * MetresPerPixel;
        if (spanX < 42f || spanZ < 42f)
            GD.Print($"OWSMAP WARNING smaller than one 42 m tile ({spanX:F0}x{spanZ:F0}m): the world will be a postage stamp");
        if (WaterY < MinMetres)
            GD.Print($"OWSMAP WARNING water {WaterY:F1} m is below the whole map ({MinMetres:F1}..{MaxMetres:F1}): no water will stand anywhere");
        if (WaterY > MaxMetres)
            GD.Print($"OWSMAP WARNING water {WaterY:F1} m is above the whole map ({MinMetres:F1}..{MaxMetres:F1}): the whole map is underwater");
        GD.Print($"OWSMAP loaded={path} size={Width}x{HeightPx} scale={MetresPerPixel:F2}m/px " +
                 $"range={MinMetres:F1}..{MaxMetres:F1}m water={WaterY:F2} span={(Width - 1) * MetresPerPixel:F0}x{(HeightPx - 1) * MetresPerPixel:F0}m");
        return true;
    }

    /// <summary>Height in metres at a world position, bilinear, edges clamped.</summary>
    public static float HeightAt(float worldX, float worldZ)
    {
        float fx = (worldX - OriginX) / MetresPerPixel, fz = (worldZ - OriginZ) / MetresPerPixel;
        if (fx < 0f) fx = 0f; if (fz < 0f) fz = 0f;
        if (fx > Width - 1) fx = Width - 1; if (fz > HeightPx - 1) fz = HeightPx - 1;
        int x0 = (int)fx, z0 = (int)fz;
        int x1 = x0 + 1 < Width ? x0 + 1 : x0;
        int z1 = z0 + 1 < HeightPx ? z0 + 1 : z0;
        float tx = fx - x0, tz = fz - z0;
        float a = _h[z0 * Width + x0], b = _h[z0 * Width + x1];
        float c = _h[z1 * Width + x0], d = _h[z1 * Width + x1];
        float v = (a * (1 - tx) + b * tx) * (1 - tz) + (c * (1 - tx) + d * tx) * tz;
        return MinMetres + v * (MaxMetres - MinMetres);
    }

    /// <summary>The height at a given percentile of the map's own distribution, plus the share of the map below it.</summary>
    private static float PercentileHeight(float p, out float shareBelow)
    {
        var hist = new int[256];
        foreach (var v in _h) hist[Mathf.Clamp((int)(v * 255f), 0, 255)]++;
        int total = _h.Length, target = (int)(total * p), acc = 0;
        for (int b = 0; b < 256; b++)
        {
            acc += hist[b];
            if (acc >= target)
            {
                shareBelow = total > 0 ? acc / (float)total : 0f;
                return MinMetres + (b / 255f) * (MaxMetres - MinMetres);
            }
        }
        shareBelow = 1f;
        return MaxMetres;
    }

    /// <summary>Depth of water over the imported bed at a world position (negative on land).</summary>
    public static float DepthAt(float worldX, float worldZ) => WaterY - HeightAt(worldX, worldZ);
}

/// <summary>--owsmapcheck: print the imported height field at a grid so the pipeline is provable before a real
/// map arrives. Prints and quits; it changes nothing.</summary>
public static class MapImportCheck
{
    public static void Run()
    {
        GD.Print($"OWSMAPCHECK active={MapImport.Active} source={MapImport.Source} size={MapImport.Width}x{MapImport.HeightPx} " +
                 $"scale={MapImport.MetresPerPixel:F2}m/px min={MapImport.MinMetres:F1} max={MapImport.MaxMetres:F1} water={MapImport.WaterY:F2}");
        if (!MapImport.Active) { GD.Print("OWSMAPCHECK no map loaded"); return; }
        for (int i = 0; i <= 4; i++)
        {
            var row = new System.Text.StringBuilder($"OWSMAPCHECK row={i} ");
            for (int j = 0; j <= 4; j++)
            {
                float x = j * MapImport.Width * 0.25f * MapImport.MetresPerPixel;
                float z = i * MapImport.HeightPx * 0.25f * MapImport.MetresPerPixel;
                float h = MapImport.HeightAt(x, z);
                float d = MapImport.DepthAt(x, z);
                row.Append($"({x:F0},{z:F0}) h={h:F2} d={d:F2} | ");
            }
            GD.Print(row.ToString());
        }
        GD.Print("OWSMAPCHECKDONE");
    }
}

/// <summary>--owsmapshot: one frame of the imported world, then quit. Proof that an authored map reaches the
/// screen, not just the height function.</summary>
public partial class MapImportShot : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 2 && Game != null)
        {
            // the same door the water probe uses: leave the menu, drop the spawn cover, hold the player still
            Game.SetState(OpenWorldSeries.GameState.Game);
            Game.PlayerNode.SetProcess(false);
            Game.DropSpawnCover();
        }
        if (_frames < 240) return;
        var p = Game.PlayerNode;
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsroundtrip") >= 0)
        {
            // one run, one origin: bake the terrain under the player, import that image, then compare the two
            // across the whole window. Same WorldOrigin on both sides, so the only difference is the bake.
            const int res = 257; const float size = 256f;
            float minX = p.X - size * 0.5f, minZ = p.Z - size * 0.5f;
            var grid = MeshHeightBake.Bake(GetTree().Root, minX, minZ, size, res);
            var norm = MeshHeightBake.Finish(grid, res, out float lo, out float hi);
            MeshHeightBake.Save(norm, res, "/tmp/ows-baked.png");
            // the truth, before the import is switched on
            var truth = new float[res, res];
            for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
                truth[i, j] = OpenWorldSeries.Gen10Terrain.Height(minX + i * size / (res - 1), minZ + j * size / (res - 1));
            bool ok = MapImport.Set("/tmp/ows-baked.png", size / (res - 1), lo, hi, lo + (hi - lo) * 0.4f, minX, minZ);
            float worst = 0f, wxWorst = 0, wzWorst = 0; double sum = 0; int n = 0;
            for (int i = 0; i < res; i++) for (int j = 0; j < res; j++)
            {
                float wx = minX + i * size / (res - 1), wz = minZ + j * size / (res - 1);
                float fromMap = MapImport.HeightAt(wx, wz);
                float d = Mathf.Abs(fromMap - truth[i, j]);
                sum += d; n++;
                if (d > worst) { worst = d; wxWorst = wx; wzWorst = wz; }
            }
            GD.Print($"OWSMAPROUND ok={ok} worst={worst:F2}m at ({wxWorst:F0},{wzWorst:F0}) mean={sum / Mathf.Max(1, n):F2}m " +
                     $"samples={n} bake=1m res={res} range={lo:F2}..{hi:F2}m");
            GetTree().Quit();
            return;
        }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmapcmp") >= 0)
        {
            // round trip, second half: the imported image against the procedural height, across the whole window
            const float size = 256f; const int n = 129;
            // pin the window to the bake's own origin, not the player: in an imported world the player spawns
            // somewhere the baked image says nothing about, which reads as a constant offset rather than an error
            float cxo = p.X, czo = p.Z;
            foreach (var a in OS.GetCmdlineUserArgs())
                if (a.StartsWith("--owsmapcmporigin="))
                {
                    var parts = a.Substring(18).Split(',');
                    if (parts.Length == 2 && float.TryParse(parts[0], out var ox2) && float.TryParse(parts[1], out var oz2))
                    { cxo = ox2; czo = oz2; }
                }
            float minX = cxo - size * 0.5f, minZ = czo - size * 0.5f;
            float worst = 0f; double sum = 0; int cnt2 = 0; float wxWorst = 0, wzWorst = 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                float wx = minX + i * size / (n - 1), wz = minZ + j * size / (n - 1);
                float fromMap = MapImport.HeightAt(wx, wz);
                float truth = (float)OpenWorldSeries.Gen10Terrain.HeightD(wx + OpenWorldSeries.WorldOrigin.X, wz + OpenWorldSeries.WorldOrigin.Z);
                float d = Mathf.Abs(fromMap - truth);
                sum += d; cnt2++;
                if (d > worst) { worst = d; wxWorst = wx; wzWorst = wz; }
            }
            GD.Print($"OWSMAPCMP worst={worst:F2}m at ({wxWorst:F0},{wzWorst:F0}) mean={sum / Mathf.Max(1, cnt2):F2}m samples={cnt2} map={MapImport.Source}");
            GetTree().Quit();
            return;
        }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsbake") >= 0)
        {
            // bake the terrain under the player into a height image, then read it back and compare with the
            // height function, which is the round trip a 3D model would take
            const int res = 257; const float size = 256f;
            // --owsbakemesh=<file>: bake an authored mesh from a file instead of the terrain in the scene
            string meshArg = null;
            foreach (var a in OS.GetCmdlineUserArgs()) if (a.StartsWith("--owsbakemesh=")) meshArg = a.Substring(14);
            if (!string.IsNullOrEmpty(meshArg))
            {
                var loaded = MapMeshLoad.Load(meshArg);
                if (loaded != null) { AddChild(loaded); loaded.GlobalPosition = new Vector3(p.X, 0f, p.Z); }
            }
            float minX = p.X - size * 0.5f, minZ = p.Z - size * 0.5f;
            var grid = MeshHeightBake.Bake(GetTree().Root, minX, minZ, size, res);
            var norm = MeshHeightBake.Finish(grid, res, out float lo, out float hi);
            MeshHeightBake.Save(norm, res, "/tmp/ows-baked.png");
            GD.Print($"OWSMAPBAKE range={lo:F2}..{hi:F2}m origin=({minX:F0},{minZ:F0}) size={size:F0}m res={res} m/px={size / (res - 1):F2}");
            // worst error across the whole map, not just five points, because the steep ground is where it lives
            float worst = 0f; int wi = 0, wj = 0; double sum = 0; int n = 0;
            for (int i = 0; i < res; i += 2) for (int j = 0; j < res; j += 2)
            {
                float wx = minX + i * size / (res - 1), wz = minZ + j * size / (res - 1);
                float fromImage = lo + norm[i, j] * (hi - lo);
                float fromHeight = OpenWorldSeries.Gen10Terrain.Height(wx, wz);
                float d = Mathf.Abs(fromImage - fromHeight);
                sum += d; n++;
                if (d > worst) { worst = d; wi = i; wj = j; }
            }
            float wwx = minX + wi * size / (res - 1), wwz = minZ + wj * size / (res - 1);
            GD.Print($"OWSMAPBAKE worst={worst:F2}m at ({wwx:F0},{wwz:F0}) cell=({wi},{wj}) mean={sum / Mathf.Max(1, n):F2}m samples={n}");
            for (int k = 0; k < 5; k++)
            {
                int ci = 16 + k * 24, cj = 16 + k * 24;
                float wx = minX + ci * size / (res - 1), wz = minZ + cj * size / (res - 1);
                float fromImage = lo + norm[ci, cj] * (hi - lo);
                float fromHeight = OpenWorldSeries.Gen10Terrain.Height(wx, wz);
                GD.Print($"OWSMAPBAKE cmp ({wx:F0},{wz:F0}) image={fromImage:F2} height={fromHeight:F2} diff={fromImage - fromHeight:F2}");
            }
            GetTree().Quit();
            return;
        }
        float h = OpenWorldSeries.Gen10Terrain.Height(p.X, p.Z);
        float lvl = OpenWorldSeries.Gen10Terrain.WaterLevel(p.X, p.Z);
        bool wet = OpenWorldSeries.Gen10Terrain.Signed(p.X, p.Z) > 0.03;
        var cam = GetViewport().GetCamera3D();
        GD.Print($"OWSMAPSHOT player=({p.X:F1},{p.GlobalPosition.Y:F1},{p.Z:F1}) ground={h:F2} water={lvl:F2} wet={wet} " +
                 $"cam={(cam != null ? cam.GlobalPosition.ToString() : "none")} map={MapImport.Source} frames={_frames}");
        using var im = GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/b151-map-import.png");
        GD.Print("OWSMAPSHOT saved /downloads/b151-map-import.png");
        GetTree().Quit();
    }
}

/// <summary>
/// A map that ships inside the build, so a phone player gets it with no flags and no file picking. If the asset is
/// there it is registered as a world entry next to World 1; if it is missing or will not load, the game starts
/// exactly as it does today with one world and the reason goes to the log and nowhere else.
/// </summary>
public static class MapAsset
{
    public const string AssetPath = "res://assets/maps/test-map.png";
    public const string WorldId = "assetmap";

    /// <summary>Register (or refresh) the shipped map as a world entry. Call once at startup, before any world is built.</summary>
    public static void Register()
    {
        Image img = null;
        var tex = ResourceLoader.Exists(AssetPath) ? ResourceLoader.Load<Texture2D>(AssetPath) : null;
        if (tex != null) img = tex.GetImage();
        if (img == null && FileAccess.FileExists(AssetPath))
        {
            img = Image.LoadFromFile(AssetPath);        // an editor run, where the png is still a png
        }
        if (img == null)
        {
            GD.Print($"OWSMAPASSET no shipped map at {AssetPath}: starting with the worlds that already exist");
            return;
        }
        if (img.IsCompressed()) img.Decompress();
        var tmp = "/tmp/ows-asset-map.png";
        if (img.SavePng(tmp) != Error.Ok)
        {
            GD.Print($"OWSMAPASSET shipped map could not be written out, skipping: {AssetPath}");
            return;
        }
        if (!MapImport.Set(tmp, 0f, 0f, 40f, 0f, 0f, 0f))
        {
            GD.Print($"OWSMAPASSET shipped map failed to load, starting without it: {AssetPath}");
            return;
        }
        var idx = OpenWorldSeries.WorldStore.EnsureReady();
        var entry = idx.worlds.Find(w => w.id == WorldId);
        bool added = false;
        if (entry == null)
        {
            entry = new OpenWorldSeries.WorldStore.WorldEntry
            {
                id = WorldId, name = "Test Map", generator = 14, mode = "creative",
                created = OpenWorldSeries.WorldStore.Now(),
            };
            idx.worlds.Add(entry);
            added = true;
        }
        entry.mapPath = tmp;
        entry.mapScale = MapImport.MetresPerPixel;
        entry.mapMin = MapImport.MinMetres;
        entry.mapMax = MapImport.MaxMetres;
        entry.mapWater = MapImport.WaterY;
        if (added) OpenWorldSeries.WorldStore.SaveIndex(idx);
        GD.Print($"OWSMAPASSET registered id={entry.id} name={entry.name} generator={entry.generator} " +
                 $"asset={AssetPath} scale={entry.mapScale:F2}m/px water={entry.mapWater:F2} added={added} worlds={idx.worlds.Count}");
        // leave the process as it was: this world is entered only when the player picks it
        MapImport.Deactivate();
    }
}

/// <summary>--owsmaplife=save|load without a renderer: create a world from a map and write its save, then in a
/// second run read both back and check the ground under the saved position is the same height.</summary>
public static class MapLifecycle
{
    public static void Run(string mode)
    {
        var idx = OpenWorldSeries.WorldStore.EnsureReady();
        OpenWorldSeries.WorldStore.WorldEntry mapWorld = null, plain = null;
        foreach (var w in idx.worlds) { if (!string.IsNullOrEmpty(w.mapPath)) mapWorld = w; else plain = w; }
        if (mode == "save")
        {
            MapImport.InitFromCmdline();
            if (!MapImport.Active) { GD.Print("OWSMAPLIFE save: no map loaded, pass --owsmap"); return; }
            if (mapWorld == null)
            {
                mapWorld = new OpenWorldSeries.WorldStore.WorldEntry
                {
                    id = "map1", name = "Map Import", generator = 14, mode = "creative",
                    mapPath = MapImport.Source, mapScale = MapImport.MetresPerPixel,
                    mapMin = MapImport.MinMetres, mapMax = MapImport.MaxMetres, mapWater = MapImport.WaterY,
                    created = OpenWorldSeries.WorldStore.Now(),
                };
                idx.worlds.Add(mapWorld);
                OpenWorldSeries.WorldStore.SaveIndex(idx);
            }
            float px = 30f, pz = 20f;
            float ground = OpenWorldSeries.Gen10Terrain.Height(px, pz);
            var data = new OpenWorldSeries.WorldSaveManager.SaveData { t = OpenWorldSeries.WorldStore.Now(), x = px, z = pz, y = ground };
            bool ok = OpenWorldSeries.WorldSaveManager.Save(data, OpenWorldSeries.WorldStore.WorldPath(mapWorld.id));
            GD.Print($"OWSMAPLIFE save ok={ok} world={mapWorld.id} generator={mapWorld.generator} map={mapWorld.mapPath} " +
                     $"scale={mapWorld.mapScale:F2}m/px water={mapWorld.mapWater:F2} pos=({px:F2},{ground:F2},{pz:F2})");
            return;
        }
        // load: everything comes from the index and the save file, no flags
        if (mapWorld == null) { GD.Print("OWSMAPLIFE load: no map world in the index"); return; }
        bool activated = MapImport.Set(mapWorld.mapPath, mapWorld.mapScale, mapWorld.mapMin, mapWorld.mapMax, mapWorld.mapWater);
        var saved = OpenWorldSeries.WorldSaveManager.Load(OpenWorldSeries.WorldStore.WorldPath(mapWorld.id));
        if (saved == null) { GD.Print($"OWSMAPLIFE load: no save for {mapWorld.id}"); return; }
        float h = OpenWorldSeries.Gen10Terrain.Height(saved.x, saved.z);
        float dy = saved.y.HasValue ? Mathf.Abs(h - saved.y.Value) : -1f;
        GD.Print($"OWSMAPLIFE reload world={mapWorld.id} generator={mapWorld.generator} map={mapWorld.mapPath} " +
                 $"scale={mapWorld.mapScale:F2}m/px water={mapWorld.mapWater:F2} mapActive={MapImport.Active} activatedFromEntry={activated}");
        GD.Print($"OWSMAPLIFE reload savedPos=({saved.x:F2},{saved.y:F2},{saved.z:F2}) ground={h:F2} deltaCm={dy * 100f:F1}");
        GD.Print($"OWSMAPLIFE oldworld id={(plain != null ? plain.id : "(none)")} generator={(plain != null ? plain.generator : -1)} " +
                 $"map={(plain != null && !string.IsNullOrEmpty(plain.mapPath) ? plain.mapPath : "(none)")}");
    }
}

/// <summary>--owsworldcheck: prove an imported map is its own world entry, alongside the existing world, with
/// neither touching the other. Run it in a throwaway data directory: it writes the index on purpose.</summary>
public static class WorldCheck
{
    public static void Run()
    {
        var idx = OpenWorldSeries.WorldStore.EnsureReady();
        void Dump(string when)
        {
            GD.Print($"OWSWORLD {when} count={idx.worlds.Count} current={idx.current}");
            foreach (var w in idx.worlds)
                GD.Print($"OWSWORLD {when} id={w.id} name={w.name} seed={w.seed} generator={w.generator} " +
                         $"map={(string.IsNullOrEmpty(w.mapPath) ? "(none)" : w.mapPath)} scale={w.mapScale:F1} water={w.mapWater:F1}");
        }
        Dump("before");
        var first = idx.worlds[0];
        string f0 = $"{first.id}|{first.name}|{first.seed}|{first.generator}|{first.mapPath}|{first.created}";
        if (idx.worlds.Count == 1)
        {
            idx.worlds.Add(new OpenWorldSeries.WorldStore.WorldEntry
            {
                id = "map1", name = "Map Import", seed = 0, generator = 14, mode = "creative",
                mapPath = MapImport.Source.Length > 0 ? MapImport.Source : "/tmp/ows-synthetic-map.png",
                mapScale = MapImport.MetresPerPixel, mapMin = MapImport.MinMetres, mapMax = MapImport.MaxMetres,
                mapWater = MapImport.WaterY, created = OpenWorldSeries.WorldStore.Now(),
            });
            OpenWorldSeries.WorldStore.SaveIndex(idx);
            idx = OpenWorldSeries.WorldStore.LoadIndex();
            GD.Print("OWSWORLD wrote and reloaded the index");
        }
        Dump("after");
        var again = idx.worlds[0];
        string f1 = $"{again.id}|{again.name}|{again.seed}|{again.generator}|{again.mapPath}|{again.created}";
        GD.Print($"OWSWORLD world1_unchanged={(f0 == f1)} worlds={idx.worlds.Count} " +
                 $"generators={string.Join(",", idx.worlds.ConvertAll(w => w.generator.ToString()))}");
        GD.Print("OWSWORLDCHECK DONE");
    }
}
