using System.Collections.Generic;
using Godot;

namespace OpenWorldSeries;

public enum GameState { Menu, Game }

/// <summary>Root: world, player, UI, game rules, settings, save/load, state machine.</summary>
public partial class Main : Node3D
{
    public WorldGenerator World;
    public Player PlayerNode;
    public GameUI Ui;
    public DirectionalLight3D Sun;
    private ProceduralSkyMaterial _skyMat;
    private AnimeClouds _clouds;
    private NightStars _stars;
    private int _skyMinute = -1;
    public WaterGenerator WaterNode => _water;
    public GameState State = GameState.Menu;

    public const float StickZoneRight = 0.33f, StickZoneTop = 0.51f;   // fractions of the viewport (from the user's marked screenshot)
    public int Wood,Stone,Stick,Apples,Flowers,Mushrooms,Stews,FireDye;
    public float Health=WorldRules.MaxHealth;
    // b134: hunger. Full is 100. Rates are per second; the probe reports what these come to in real play.
    public float Hunger = MaxHunger;
    public const float MaxHunger = 100f;
    public const float HungerIdle = 0.006f, HungerWalk = 0.05f, HungerChop = 0.20f, HungerHunt = 0.40f;
    public const float StarveHealthPerSec = 0.25f;
    public const float AppleFood = 15f, MeatFood = 30f, StewFood = 55f;
    public bool HasHunger => !Creative;
    double _actionUntil, _huntUntil;   // a chop or a hit keeps the fast drain going for a moment
    public bool Hurting;
    public System.Random Rng=new();
    public PickupField Pickups;public BuildSystem Build;public StructureField Structs;
    public static readonly string[] ItemIds={"wood","campfire","axe","stone","stick","pickaxe","apple","flower","mushroom","stew","meat","cookedmeat"};
    public static bool IsItemId(string s)=>System.Array.IndexOf(ItemIds,s)>=0;
    public int ItemCount(string item)=>item switch{"meat"=>Meats,"cookedmeat"=>CookedMeats,"wood"=>Wood,"campfire"=>PackedCampfires,"axe"=>HasAxe?1:0,"pickaxe"=>HasPickaxe?1:0,"stone"=>Stone,"stick"=>Stick,"apple"=>Apples,"flower"=>Flowers,"mushroom"=>Mushrooms,"stew"=>Stews,_=>0};
    public FarTerrainStreamer Streamer{get{try{return World?.Chunks?.MainChunk?.GetNode<FarTerrainStreamer>("TerrainFar");}catch{return null;}}}
    public bool HasHealth=>!Creative;
    public bool HandsTooHurt=>HasHealth&&Health<=WorldRules.HurtFloor;
    public bool HasAxe,HasPickaxe;
    public bool PickaxeEquipped=>HasPickaxe&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="pickaxe";
    public int PickWoodCost=>_world.mode=="creative"?0:3;
    public int PickStoneCost=>_world.mode=="creative"?0:3;
    public bool CraftPickaxe(){if(HasPickaxe||Wood<PickWoodCost||Stone<PickStoneCost)return false;Wood-=PickWoodCost;Stone-=PickStoneCost;HasPickaxe=true;for(int i=0;i<9;i++)if(string.IsNullOrEmpty(HotbarItems[i])){HotbarItems[i]="pickaxe";SelectedSlot=i;break;}RefreshHud();return true;}
    public bool AxeEquipped=>HasAxe&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="axe";
    /// <summary>Generator 9 / b72: the apple is the selected item and there is one to eat.</summary>
    /// <summary>b77: dye colours for the campfire flame. Index 0 is no dye.</summary>
    public static readonly Color[] DyeColors = { new Color(1f,1f,1f), new Color("7cf07a"), new Color("7ab6ff"), new Color("c58cff"), new Color("ff9ad5") };
    public static readonly string[] DyeNames = { "plain", "green", "blue", "violet", "pink" };
    /// <summary>b77: cooking needs the campfire the player built, and two mushrooms.</summary>
    public bool NearCampfire { get { var f = NearestCampfire; return f != null && PlayerNode.Position.DistanceTo(f.Position) < 4.5f; } }
    public bool StewSelected=>Stews>0&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="stew";
    public bool CookedSelected=>CookedMeats>0&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="cookedmeat";
    public bool MeatSelected=>Meats>0&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="meat";
    public bool AppleSelected=>Apples>0&&SelectedSlot>=0&&SelectedSlot<9&&HotbarItems[SelectedSlot]=="apple";
    public int Meats, CookedMeats;
    public const float CookedMeatHeal = 40f, CookedMeatFood = 45f;
    public const float CookSeconds = 1.4f;
    public double CookReadyAt = -1;
    public bool Cooking => CookReadyAt > 0;
    public const float MeatHeal = 30f;
    public const float AppleHeal = 18f;
    /// <summary>b77: a cooked stew heals far more than a raw apple.</summary>
    public const float StewHeal = 45f;
    public int AxeCost=>WorldRules.AxeCost(_world);
    public int AxeStoneCost=>WorldRules.AxeStoneCost(_world);
    public bool CraftAxe(){if(HasAxe||Wood<AxeCost||Stone<AxeStoneCost)return false;Wood-=AxeCost;Stone-=AxeStoneCost;HasAxe=true;for(int i=0;i<9;i++)if(string.IsNullOrEmpty(HotbarItems[i])){HotbarItems[i]="axe";SelectedSlot=i;break;}RefreshHud();return true;}
    public int PackedCampfires,SelectedSlot;
    public string[] InventoryItems=new string[33];
    public string[] HotbarItems={"","","","","","","","",""};
    public double GameMinutes = 6 * 60 + 30;
    /// <summary>Real time after which a felled tree regrows. Tunable game-feel value.</summary>
    public const long RegrowMs = 150_000;   // 2.5 minutes
    private double _regrowScan;
    public bool Won;
    /// <summary>b136: any number of campfires can stand in a world. The nearest one is the one he cooks on.</summary>
    public readonly System.Collections.Generic.List<Node3D> Campfires = new();
    public Node3D NearestCampfire { get { Node3D best = null; float bd = float.MaxValue; foreach (var f in Campfires) { if (f == null || !GodotObject.IsInstanceValid(f)) continue; float d = PlayerNode.Position.DistanceTo(f.Position); if (d < bd) { bd = d; best = f; } } return best; } }
    public int CampfireCount { get { int n = 0; foreach (var f in Campfires) if (f != null && GodotObject.IsInstanceValid(f)) n++; return n; } }
    /// <summary>Shorthand for the fire he would use right now; read only, the list is the real state.</summary>
    public Node3D Campfire => NearestCampfire;
    public const int MaxPackedCampfires = 9;
    private CampfireGlow _flame;

    private Settings _settings = new();
    private const string SettingsPath = "user://ows_cs_settings.json";

    // touch input
    private int _moveId = -1, _lookId = -1;
    private Vector2 _moveOrigin, _lookLast;
    // menu camera
    private Camera3D _menuCam;
    private Godot.Environment _env;
    public Godot.Environment _envProbe => _env;
    private WaterGenerator _water;
    private double _elapsed;
    private readonly List<(ResourceGenerator tree, double start, double until, Vector2 dir)> _shaking = new();
    private bool _wasInWater;
    public bool Underwater { get; private set; }
    public bool WaitingForSpawnTerrain {get;private set;}
    private ColorRect _spawnCover;
    private int _lastWood;

    public sealed class Settings
    {
        public int v { get; set; } = 1;
        public double sens { get; set; } = 1.0;
        public bool invert { get; set; }
        public string quality { get; set; } = "high";
    }

    private WorldStore.Index _worldIdx;
    private WorldStore.WorldEntry _world;
    public WorldStore.WorldEntry CurrentWorld=>_world;
    public bool Creative=>_world.mode=="creative";
    public int CraftCost=>WorldRules.CraftCost(_world);
    public string CurrentSavePath => WorldStore.WorldPath(_world.id);

    public override void _Ready()
    {
        // authored-map import: read the flag before any terrain is queried. Off unless --owsmap is passed, in
        // which case nothing procedural changes and the height field comes from the image instead.
        MapImport.InitFromCmdline();
        // this build is his city: the map is his big_map height field and the world is the city itself
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmenustart") < 0)
        {
            CityWorld.Active = true;
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, -1200f, -1200f);
        }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmapcheck") >= 0) { MapImportCheck.Run(); GetTree().Quit(); return; }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owslabels") >= 0) { MapLabels.Run(); GetTree().Quit(); return; }
        foreach (var a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--owsmaplife=")) { MapLifecycle.Run(a.Substring("--owsmaplife=".Length)); GetTree().Quit(); return; }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsworldcheck") >= 0) { WorldCheck.Run(); GetTree().Quit(); return; }
        // a map shipped inside the build becomes a world entry before anything is generated. Not in the
        // city build: the only world that exists is his city.
        if (!CityWorld.Active) MapAsset.Register();
        // worlds: pick the current world and its seed BEFORE generating terrain or trees
        _worldIdx = WorldStore.EnsureReady();
        _world = WorldStore.Current(_worldIdx);
        if (CityWorld.Active)
        {
            // one world only. There is no other world to pick, and nothing for a fallback to land in.
            _worldIdx.worlds.Clear();
            _worldIdx.worlds.Add(_world);
            _worldIdx.current = _world.id;
        }
        // this build is the city: whatever world the index remembers, the map under it is his city
        if (CityWorld.Active)
        {
            _world.mapPath = CityWorld.HeightMap;
            _world.mapScale = CityWorld.MetresPerPixel;
            _world.mapMin = CityWorld.HeightMin;
            _world.mapMax = CityWorld.HeightMax;
            _world.mapWater = CityWorld.WaterY;
            _world.generator = 14;
            _world.spawnVersion = 1;
            _world.spawnX = CityWorld.Spawn.X;
            _world.spawnZ = CityWorld.Spawn.Z;
            _world.spawnYaw = Mathf.DegToRad(CityWorld.SpawnYawDeg);
        }
        // a world entry that carries a map renders from that map; procedural worlds carry none and are untouched
        if (!string.IsNullOrEmpty(_world.mapPath))
        {
            MapImport.Set(_world.mapPath, _world.mapScale, _world.mapMin, _world.mapMax, _world.mapWater);
        }
        // the city map is centred on the map origin and the world entry does not carry that: without it every
        // height lookup was shifted half a map sideways, which put him on a hillside here and in the water on
        // his phone instead of on the street.
        if (CityWorld.Active)
        {
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, -CityWorld.MapSpan * 0.5f, -CityWorld.MapSpan * 0.5f);
        }
        // --owsassetshot: enter the world that ships with the build, so the proof comes from the packaged asset
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsassetshot") >= 0)
        {
            var shipped = _worldIdx.worlds.Find(w => w.id == MapAsset.WorldId);
            if (shipped != null)
            {
                _world = shipped;
                // the map has to be switched on for the world we just chose, not for the one loaded a line earlier
                if (!string.IsNullOrEmpty(shipped.mapPath))
                    MapImport.Set(shipped.mapPath, shipped.mapScale, shipped.mapMin, shipped.mapMax, shipped.mapWater);
                WorldSpawnManager.ChooseFor(_world);
                AddChild(new MapImportShot{Game=this});
            }
            else GD.Print("OWSMAPASSET no shipped world to photograph");
        }
        // --owscityshot: his city map, walked on from inside the game
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscityshot") >= 0)
        {
            CityWorld.Active = true;
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, -1200f, -1200f);
            _world = new WorldStore.WorldEntry
            {
                id = "probe-city", name = "city", seed = 7, generator = 14, mode = "creative",
                spawnVersion = 1, spawnX = CityWorld.Spawn.X, spawnZ = CityWorld.Spawn.Z,
                spawnYaw = Mathf.DegToRad(CityWorld.SpawnYawDeg),
            };
            WorldSeedManager.SetWorld(_world.seed, _world.generator);
            WorldSpawnManager.ChooseFor(_world);
            GD.Print($"OWSCITY boot world={_world.id} generator={_world.generator} genVersion={WorldSeedManager.GeneratorVersion} spawn={WorldSpawnManager.SpawnPoint}");
            AddChild(System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscarshot") >= 0
                ? new CityCarShot { Game = this }
                : new CityShot { Game = this });
        }
        // --owsmapshot enters the world directly, the way the probes do, so an imported map can be photographed
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmapshot") >= 0)
        {
            _world = new WorldStore.WorldEntry{id="probe-map", name="probe", seed=7, generator=13, mode="creative"};
            WorldSpawnManager.ChooseFor(_world);
            AddChild(new MapImportShot{Game=this});
        }
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsgen8walk")>=0){_world=new WorldStore.WorldEntry{id="probe-gen8",name="probe",seed=7,generator=8,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsapples")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9",name="probe",seed=7,generator=9,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspick")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9",name="probe",seed=7,generator=9,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owseat")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9s",name="probe",seed=7,generator=9,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsforestchop")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9s",name="probe",seed=7,generator=9,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsplants")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9p",name="probe",seed=7,generator=9,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsblue9")>=0){_world=new WorldStore.WorldEntry{id="probe-blue9",name="probe",seed=7,generator=9,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsblue10")>=0){_world=new WorldStore.WorldEntry{id="probe-blue10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owswater")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsphase2")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsphase2all")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsswim")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscoast")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsbuildground")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstruct")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owstrack")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsriverbug")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsfarcost")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsfarshot")>=0){_world=new WorldStore.WorldEntry{id="probe-gen10",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstew")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9s",name="probe",seed=7,generator=9,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspickplant")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9p",name="probe",seed=7,generator=9,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsreload")>=0){_world=new WorldStore.WorldEntry{id="probe-gen9s",name="probe",seed=7,generator=9,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsgen6walk")>=0){_world=new WorldStore.WorldEntry{id="probe-gen6",name="probe",seed=7,generator=6,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrebase")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrbsave")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrbload")>=0){_world=new WorldStore.WorldEntry{id="probe-gen7",name="probe",seed=7,generator=7,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspath")>=0){int ps=7;foreach(var a0 in OS.GetCmdlineUserArgs())if(a0.StartsWith("--owsseed="))int.TryParse(a0.Substring(10),out ps);_world=new WorldStore.WorldEntry{id=$"probe-path{ps}",name="probe",seed=ps,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owswaymark")>=0){_world=new WorldStore.WorldEntry{id="probe-waymark",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscenter")>=0){_world=new WorldStore.WorldEntry{id="probe-center41",name="probe",seed=41,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if((System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsthatch")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstraw")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmasonry")>=0)){_world=new WorldStore.WorldEntry{id="probe-thatch41",name="probe",seed=41,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsroof")>=0){_world=new WorldStore.WorldEntry{id="probe-roof41",name="probe",seed=41,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsyard")>=0){_world=new WorldStore.WorldEntry{id="probe-yard41",name="probe",seed=41,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrest")>=0){_world=new WorldStore.WorldEntry{id="probe-rest",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owslantern")>=0){_world=new WorldStore.WorldEntry{id="probe-lantern",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage")>=0){_world=new WorldStore.WorldEntry{id="probe-village",name="probe",seed=7,generator=10,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage11")>=0){_world=new WorldStore.WorldEntry{id="probe-village11",name="probe",seed=7,generator=11,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage12")>=0){_world=new WorldStore.WorldEntry{id="probe-village12",name="probe",seed=7,generator=12,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage13")>=0){_world=new WorldStore.WorldEntry{id="probe-village13",name="probe",seed=7,generator=13,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshunt")>=0){_world=new WorldStore.WorldEntry{id="probe-hunt",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshunger")>=0){_world=new WorldStore.WorldEntry{id="probe-hunger",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscook")>=0){_world=new WorldStore.WorldEntry{id="probe-cook",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmodels")>=0){_world=new WorldStore.WorldEntry{id="probe-models",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstone")>=0){_world=new WorldStore.WorldEntry{id="probe-stone",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvb")>=0){_world=new WorldStore.WorldEntry{id="probe-vb",name="probe",seed=7,generator=13,mode="creative"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvcol")>=0){_world=new WorldStore.WorldEntry{id="probe-vcol",name="probe",seed=7,generator=13,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsford")>=0){_world=new WorldStore.WorldEntry{id="probe-ford",name="probe",seed=7,generator=10,mode="survival"};WorldSpawnManager.ChooseFor(_world);}
        WorldRules.TreeDensityFactor = WorldRules.TreeFactorFor(_world);
        WorldSeedManager.SetWorld(_world.seed,_world.generator);
        // Generator 7: the origin has to be known BEFORE any terrain, tree or decor is generated.
        _loadedSave = WorldSaveManager.Load(CurrentSavePath);
        if (_loadedSave != null && WorldOrigin.Active) WorldOrigin.Set(_loadedSave.originX ?? 0, _loadedSave.originZ ?? 0);
        else WorldOrigin.Reset();
        WorldSpawnManager.Configure(_world);
        WaitingForSpawnTerrain=!CityWorld.Active&&_world.generator>=3;
        BuildEnvironment();
        World = new WorldGenerator { Name = "World" };
        AddChild(World);
        PlayerNode = new Player { Name = "Player" };
        AddChild(PlayerNode);
        World.Vegetation.GrassInteractor = PlayerNode;
        CityTraffic traffic = null;
        if (CityWorld.Active) { AddChild(new CityCar { Game = this, Name = "CityCar" }); traffic = new CityTraffic { Game = this, Name = "CityTraffic" }; AddChild(traffic); GetNodeOrNull<CityCar>("CityCar").Traffic = traffic; AddChild(new CityPeople { Game = this, Name = "CityPeople" }); }
        PlayerNode.Landed += OnPlayerLanded;
        Ui = new GameUI { Name = "UI" };
        AddChild(Ui);
        if(WaitingForSpawnTerrain)
        {
            _spawnCover=new ColorRect{Color=new Color("041e30"),MouseFilter=Control.MouseFilterEnum.Stop};_spawnCover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);Ui.AddChild(_spawnCover);
            var activity=new ProgressBar{Indeterminate=true,ShowPercentage=false,CustomMinimumSize=new Vector2(420,18)};var track=new StyleBoxFlat{BgColor=new Color("123c52")};track.SetCornerRadiusAll(8);activity.AddThemeStyleboxOverride("background",track);var fill=new StyleBoxFlat{BgColor=new Color("51e5dc")};fill.SetCornerRadiusAll(8);activity.AddThemeStyleboxOverride("fill",fill);var cc=new CenterContainer();cc.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);cc.OffsetTop=120;_spawnCover.AddChild(cc);cc.AddChild(activity);
            var text=new Label{Text="Preparing your starting area...\nTerrain and trees are loading",HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};text.AddThemeFontSizeOverride("font_size",32);text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);_spawnCover.AddChild(text);
        }

        _menuCam = new Camera3D { Name = "MenuCam", Fov = 58f, Near = 0.1f, Far = 1500f, Current = true };
        AddChild(_menuCam);

        _water = FindDeep<WaterGenerator>(World);
        Pickups = new PickupField { Name = "Pickups", Game = this };
        AddChild(Pickups);
        Structs = new StructureField { Name = "Structures", Game = this };
        AddChild(Structs);
        Build=new BuildSystem{Name="Build",Game=this};AddChild(Build);
        Ui.Map.Who = PlayerNode; Ui.Map.Trees = World.Vegetation.Trees;
        Ui.WoodLabel.Visible = false;
        LoadSettings();
        ApplySettings();
        WireUi();
        if (CityWorld.Active && State == GameState.Menu) SetState(GameState.Game);
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscarshot") >= 0) AddChild(new CityCarShot { Game = this });
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscarlife") >= 0) AddChild(new CityCarLife { Game = this });
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owstrafficshot") >= 0) AddChild(new CityTrafficShot { Game = this });
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owspeopleshot") >= 0) AddChild(new CityPeopleShot { Game = this });
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscleanboot") >= 0) AddChild(new CleanBootProbe { Game = this });
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owswalk") >= 0) AddChild(new WalkProbe { Game = this });
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsbushcheck")>=0){GetTree().Quit(VegetationGenerator.CheckMeshGeometry()?0:1);return;}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsanimetrees")>=0)AddChild(new AnimeTreesProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owschunkpersist")>=0)AddChild(new ChunkPersistProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsswim")>=0)AddChild(new SwimProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspath")>=0)AddChild(new VillagePathProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owswaymark")>=0)AddChild(new VillageWaymarkProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscenter")>=0)AddChild(new VillageCenterProbe{Game=this});
        if((System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsthatch")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstraw")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmasonry")>=0))AddChild(new VillageThatchProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsroof")>=0)AddChild(new VillageRoofProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsyard")>=0)AddChild(new VillageRestProbe{Game=this,Yard=true});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrest")>=0)AddChild(new VillageRestProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owslantern")>=0)AddChild(new VillageLanternProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage")>=0)AddChild(new VillageLifeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage11")>=0)AddChild(new VillageLifeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage12")>=0)AddChild(new VillageLifeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvillage13")>=0)AddChild(new VillageLifeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshunt")>=0)AddChild(new HuntProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshunger")>=0)AddChild(new HungerProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscook")>=0)AddChild(new CookProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmodels")>=0)AddChild(new ModelProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstone")>=0)AddChild(new StoneProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvb")>=0)AddChild(new VillageModelProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsvcol")>=0)AddChild(new VillageCollisionProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsford")>=0)AddChild(new FordProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owscoast")>=0)AddChild(new CoastProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsbuildground")>=0)AddChild(new BuildGroundProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstruct")>=0)AddChild(new StructureProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owstrack")>=0)AddChild(new TrackShotProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsriverbug")>=0)AddChild(new RiverBugProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsfarcost")>=0)AddChild(new FarWaterCostProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsfarshot")>=0)AddChild(new FarWaterShotProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owssetup")>=0)AddChild(new WorldSetupProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsdensity")>=0)AddChild(new DensityProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspersist")>=0)AddChild(new WorldPersistProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsboot")>=0)AddChild(new BootProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owslist")>=0)AddChild(new WorldListProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmix")>=0)AddChild(new BiomeMixProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owslook")>=0)AddChild(new LookProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsarea")>=0)AddChild(new AreaProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspond")>=0)AddChild(new PondProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owschan")>=0)AddChild(new ChanProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmouth")>=0)AddChild(new MouthProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owssteep")>=0)AddChild(new SteepProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrebase")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrbsave")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsrbload")>=0)AddChild(new RebaseProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsbiomes")>=0)AddChild(new BiomeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owstreetarget")>=0)AddChild(new TreeTargetProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsshots")>=0)AddChild(new GameplayShotsProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsdaynight")>=0)AddChild(new DayNightProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsriver")>=0)AddChild(new RiverProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owssavetime")>=0)AddChild(new SaveTimeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsaxe")>=0)AddChild(new AxeProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspickup")>=0)AddChild(new PickupProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstoneshow")>=0)AddChild(new StoneShowProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshit")>=0)AddChild(new HitProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsbuild")>=0)AddChild(new BuildProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsterrainstats")>=0){TerrainStats();return;}
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsgen8walk")>=0)AddChild(new BiomeWalkProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsapples")>=0)AddChild(new AppleProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspick")>=0)AddChild(new AppleHarvestProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owseat")>=0)AddChild(new AppleEatProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsforestchop")>=0)AddChild(new ForestChopProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsplants")>=0)AddChild(new PlantProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsreload")>=0)AddChild(new ReloadProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspickplant")>=0)AddChild(new PlantPickProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsid")>=0)AddChild(new IdCheckProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstew")>=0)AddChild(new StewProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owswater")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsphase2")>=0||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsphase2all")>=0)AddChild(new WaterProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsblue9")>=0)AddChild(new BlueProbe{Game=this,Tag="gen9"});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsblue10")>=0)AddChild(new BlueProbe{Game=this,Tag="gen10"});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsgen6walk")>=0)AddChild(new Gen6WalkProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owstreeshow")>=0)AddChild(new TreeShowProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmove")>=0)AddChild(new MoveProbe{Game=this});
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owshead")>=0)AddChild(new HeadProbe{Game=this});
        ApplySave(_loadedSave, silent: true);
        if (CityWorld.Active)
        {
            // a clean install opens in his city street: no title menu, no world list, nothing to choose
            _worldIdx.pendingPlay = false;
            if (Ui.MenuRoot != null) Ui.MenuRoot.Visible = false;
            if (Ui.WorldsRoot != null) Ui.WorldsRoot.Visible = false;
            SetState(GameState.Game);
            Ui.CityShell();   // after SetState, which turns the survival HUD on again
            // the spawn point was worked out before the map was on, so work it out again now and stand him there
            WorldSpawnManager.ChooseFor(_world);
            PlayerNode.Position = WorldSpawnManager.SpawnPoint;
            PlayerNode.Yaw = WorldSpawnManager.SpawnYaw;
            // startup assertion: the ground the map reports under the spawn must be the ground his geometry draws
            var cityNode = GetNodeOrNull<CityTiles>("World/City");
            if (cityNode != null)
            {
                var sp = WorldSpawnManager.SpawnPoint;
                bool found = cityNode.HeightCheck(new Vector3(sp.X, 0f, sp.Z), out float gy, out float my);
                float delta = found ? Mathf.Abs(gy - my) : 999f;
                GD.Print($"OWSCITYASSERT spawn=({sp.X:F1},{sp.Z:F1}) mapHeight={my:F2} " +
                         $"geometryHeight={(found ? gy.ToString("F2") : "none")} delta={delta:F2}m ok={found && delta <= 1f}");
                if (!found || delta > 1f)
                    GD.PushError($"OWSCITYASSERT FAIL the map and his geometry disagree by {delta:F1} m at the spawn: " +
                                 $"the player would stand on ground that is not drawn under him");
            }
            GD.Print($"OWSCITYSHELL name={ProjectSettings.GetSetting("application/config/name")} world='{_world.name}' " +
                     $"map='{_world.mapPath}' gen={_world.generator} state={State}");
        }
        else
        {
            SetState(GameState.Menu);
            if (_worldIdx.pendingPlay) { _worldIdx.pendingPlay = false; WorldStore.SaveIndex(_worldIdx); SetState(GameState.Game); }
            else BootToWorlds();
        }

    }

    private void BuildEnvironment()
    {
        // Phase 5: lighter fog, richer sky gradient, warmer tuned sun.
        // All plain Environment/ProceduralSkyMaterial/DirectionalLight3D
        // features supported by the GL Compatibility renderer; no volumetrics.
        var sky = new Sky();
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("268edc"),
            SkyHorizonColor = new Color("b9e9f4"),
            SkyCurve = 0.22f,
            GroundBottomColor = new Color("2a7b60"),
            GroundHorizonColor = new Color("a8d6e6"),
            GroundCurve = 0.16f,
            SunAngleMax = 12f,
            SunCurve = 0.05f,
        };
        sky.SkyMaterial = skyMat;
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.6f,
            FogEnabled = !CityWorld.Active,
            FogLightColor = new Color("9cd5e9"),
            FogSunScatter = 0.3f,
            FogSkyAffect=0.2f,
            FogDensity = 0.0022f,
            FogHeightDensity = 0.0f,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            TonemapExposure=0.48f,
            AdjustmentSaturation = 1.08f,
        };
        if (CityWorld.Active)
        {
            env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            env.AmbientLightColor = new Color(0.74f, 0.76f, 0.78f);
            env.AmbientLightEnergy = 0.85f;
            env.TonemapExposure = 0.62f;
            // even with a colour ambient, the sky keeps contributing unless it is told not to, and a
            // blue sky over a flat green street is exactly the teal we were chasing
            env.AmbientLightSkyContribution = 0f;
            env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
        }
        if (CityWorld.Active)
        {
            // a little light bounced back off the ground, so undersides are not lit by sky alone
            AddChild(new DirectionalLight3D
            {
                LightColor = new Color(0.95f, 0.92f, 0.88f),
                LightEnergy = 0.35f,
                ShadowEnabled = false,
                RotationDegrees = new Vector3(155f, -33f, 0f),
            });
        }
        _env = env;
        _skyMat = skyMat;
        AddChild(new WorldEnvironment { Environment = env });
        _clouds = new AnimeClouds{Name="AnimeClouds"};
        AddChild(_clouds);
        _stars = new NightStars{Name="NightStars"};
        AddChild(_stars);

        Sun = new DirectionalLight3D
        {
            LightColor = new Color("fff2d3"),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-52, -33, 0),
            DirectionalShadowMaxDistance = 220f,
            DirectionalShadowBlendSplits = true,
            ShadowBlur = 1.2f,
        };
        Sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        AddChild(Sun);
    }

    // ---------------- day/night sky ----------------
    // Sky, fog, sun and cloud tint follow the game clock. 06:30-17:00 matches the
    // original fixed daytime look exactly; dawn/dusk/night lerp between keyframes.
    private readonly int[] _skyKeys = { 0, 270, 330, 390, 1020, 1110, 1200, 1440 };
    private static readonly string[] _skyTop = { "0a1830", "0a1830", "3a5f9e", "268edc", "268edc", "2c3f7a", "0a1830", "0a1830" };
    private static readonly string[] _skyHor = { "1d3a52", "1d3a52", "f2b880", "b9e9f4", "b9e9f4", "f29a6a", "1d3a52", "1d3a52" };
    private static readonly string[] _skyGnd = { "0e2620", "0e2620", "2a7b60", "2a7b60", "2a7b60", "2a7b60", "0e2620", "0e2620" };
    private static readonly string[] _skyGndHor = { "1d3a52", "1d3a52", "d9b48e", "a8d6e6", "a8d6e6", "c98e6a", "1d3a52", "1d3a52" };
    private static readonly string[] _skyFog = { "22415c", "22415c", "d9b9a0", "9cd5e9", "9cd5e9", "c9a189", "22415c", "22415c" };
    private static readonly string[] _skySun = { "bcd4ff", "bcd4ff", "ffc98a", "fff2d3", "fff2d3", "ff9e66", "bcd4ff", "bcd4ff" };
    private static readonly float[] _skySunPitch = { -35f, -35f, -14f, -52f, -52f, -14f, -35f, -35f };
    private static readonly float[] _skySunE = { 0.22f, 0.22f, 0.9f, 1.15f, 1.15f, 0.7f, 0.22f, 0.22f };
    private static readonly float[] _skyAmb = { 0.28f, 0.28f, 0.5f, 0.6f, 0.6f, 0.42f, 0.28f, 0.28f };
    private static readonly float[] _skyExp = { 0.40f, 0.40f, 0.46f, 0.48f, 0.48f, 0.44f, 0.40f, 0.40f };
    private static readonly string[] _skyCloud = { "595f73", "595f73", "ffd9b8", "ffffff", "ffffff", "ffb894", "595f73", "595f73" };

    private void UpdateSky(int minuteOfDay)
    {
        if (minuteOfDay == _skyMinute) return;
        _skyMinute = minuteOfDay;
        int hi = 1;
        while (hi < _skyKeys.Length - 1 && _skyKeys[hi] < minuteOfDay) hi++;
        int lo = hi - 1;
        float span = _skyKeys[hi] - _skyKeys[lo];
        float t = span > 0 ? (minuteOfDay - _skyKeys[lo]) / span : 0f;
        Color Lerp(string[] a) => new Color(a[lo]).Lerp(new Color(a[hi]), t);
        float LerpF(float[] a) => Mathf.Lerp(a[lo], a[hi], t);
        if (_skyMat != null)
        {
            _skyMat.SkyTopColor = Lerp(_skyTop);
            _skyMat.SkyHorizonColor = Lerp(_skyHor);
            _skyMat.GroundBottomColor = Lerp(_skyGnd);
            _skyMat.GroundHorizonColor = Lerp(_skyGndHor);
        }
        if (_env != null)
        {
            _env.FogLightColor = Lerp(_skyFog);
            _env.AmbientLightEnergy = LerpF(_skyAmb);
            _env.TonemapExposure = LerpF(_skyExp);
        }
        if (Sun != null)
        {
            Sun.LightColor = Lerp(_skySun);
            Sun.LightEnergy = LerpF(_skySunE);
            Sun.RotationDegrees = new Vector3(LerpF(_skySunPitch), -33, 0);
        }
        if (CityWorld.Active && _env != null && Sun != null)
        {
            // the dawn palette tints a green street blue and reads as water: in the city the sun stays
            // neutral and the ambient stays daylight, so his own vertex colours are what he sees
            Sun.LightColor = new Color("fff4e2");
            Sun.LightEnergy = 1.25f;
            // shadowed streets keep a real sky fill, or a canopy in shade reads as black
            _env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            // the sky's own blue is what made shadows teal: keep a little for depth, not half
            _env.AmbientLightSkyContribution = 0.05f;
            // neutral, not sky blue: undiluted sky fill turned every shadowed surface teal
            _env.AmbientLightColor = new Color(1.0f, 0.97f, 0.88f);
            _env.AmbientLightEnergy = 1.3f;
            _env.FogDensity = 0.0006f;
            // the sky reflection put a blue sheen on flat ground; ambient is the fill now
            _env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
            _env.TonemapExposure = 0.80f;
        }
        _clouds?.SetSkyTint(Lerp(_skyCloud));
        float night = 1f - Mathf.Clamp((LerpF(_skyAmb) - 0.28f) / (0.5f - 0.28f), 0f, 1f);
        _stars?.SetNight(night);
        // b143: his models carry unlit vertex-colour materials, so the sun never dims them. Scale them with
        // the same sun energy the lit world uses, so night reads as night instead of a daytime village.
        HeroModels.SetNightDim(Mathf.Lerp(0.52f, 1f, Mathf.Clamp(LerpF(_skySunE) / 1.15f, 0f, 1f)), out _);
    }

    // ---------------- settings ----------------
    private void LoadSettings()
    {
        if (!FileAccess.FileExists(SettingsPath)) return;
        using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
        try
        {
            var s = System.Text.Json.JsonSerializer.Deserialize<Settings>(f.GetAsText());
            if (s == null) return;
            _settings.sens = Mathf.Clamp((float)s.sens, 0.5f, 2f);
            _settings.invert = s.invert;
            _settings.quality = s.quality switch
            {
                "low" or "medium" or "high" or "ultra" => s.quality,
                _ => "high",
            };
        }
        catch { }
    }

    private void SaveSettings()
    {
        using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write);
        if (f != null) f.StoreString(System.Text.Json.JsonSerializer.Serialize(_settings));
    }

    public void ApplySettings()
    {
        PlayerNode.Sens = (float)_settings.sens;
        PlayerNode.Invert = _settings.invert;
        // Phase 6: one complete measurable profile per quality level.
        var profile = GraphicsQualityProfile.For(_settings.quality);
        var vp = GetViewport();
        vp.Scaling3DScale = profile.RenderScale;
        Sun.ShadowEnabled = profile.ShadowEnabled;
        Sun.DirectionalShadowMaxDistance = profile.ShadowDistance;
        // Shadow map size is a renderer setting, not a per-light property.
        ProjectSettings.SetSetting("rendering/lights_and_shadows/directional_shadow/size", profile.ShadowSize);
        ProjectSettings.SetSetting("rendering/lights_and_shadows/directional_shadow/size.mobile", profile.ShadowSize);
        // ProjectSettings alone does not re-allocate the live atlas; the
        // rendering server call applies the size in the running session.
        RenderingServer.DirectionalShadowAtlasSetSize(profile.ShadowSize, true);
        World.Vegetation.SwayEnabled = profile.TreeSway;
        World.Vegetation.SwayDistance = profile.SwayDistance;
        World.Vegetation.SetGrassDensity(profile.GrassDensity);
        World.Vegetation.SetFoliageDensity(profile.FoliageDensity);
        World.Vegetation.SetLodDistance(profile.LodDistance);
        UpdateWaterView();
        _water?.SetQuality(profile.WaterQuality);
        PaintSettingsUi();
    }

    private void UpdateWaterView()
    {
        if (_env == null || PlayerNode?.Cam == null) return;
        var camera = PlayerNode.Cam;
        bool was = Underwater;
        // Hysteresis avoids fog flicker from head bob and small surface waves.
        float camX = camera.GlobalPosition.X, camZ = camera.GlobalPosition.Z, camY = camera.GlobalPosition.Y;
        float surface;
        bool under;
        if (WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.Wet(camX, camZ, out double localLevel, out _))
        {
            // b95: rivers and lakes carry their own surface above sea level, so the test uses the
            // water level right where the camera is, not the fixed height of the sea plane.
            surface = (float)localLevel;
            under = camY < surface + (was ? 0.15f : -0.15f);
        }
        else
        {
            surface = WorldSettings.WaterY;
            under = _water != null && _water.Covers(camera.GlobalPosition) && camY < surface + (was ? 0.15f : -0.15f);
        }
        Underwater = State == GameState.Game && under;
        var profile = GraphicsQualityProfile.For(_settings.quality);
        _env.FogDensity = Underwater ? 0.075f : GraphicsQualityProfile.BaseFogDensity * profile.FogDensityScale;
        _env.FogLightColor = Underwater ? new Color("155766") : new Color("9cd5e9");
        _env.FogSunScatter = Underwater ? 0f : 0.3f;
    }

    private void PaintSettingsUi()
    {
        Ui.SensSlider.Value = _settings.sens;
        Ui.SensVal.Text = $"{_settings.sens:0.0}x";
        PaintToggle(Ui.InvertOff, !_settings.invert);
        PaintToggle(Ui.InvertOn, _settings.invert);
        string[] qv = { "low", "medium", "high", "ultra" };
        for (int i = 0; i < 4; i++) PaintToggle(Ui.QualityBtns[i], _settings.quality == qv[i]);
    }

    private static T FindDeep<T>(Node root) where T : Node
    {
        if (root is T hit) return hit;
        foreach (var c in root.GetChildren())
        {
            var found = FindDeep<T>(c);
            if (found != null) return found;
        }
        return null;
    }

    private static void PaintToggle(Button b, bool on)
    {
        foreach(string state in new[]{"normal","hover","pressed","focus"}){var fill=new Color(on?"398b13":"234b60");if(state=="hover")fill=fill.Lightened(.12f);if(state=="pressed")fill=fill.Darkened(.1f);var style=GameUI.BtnStyle(fill,18,2,new Color(on?"b9f743":"6797ad"));style.ContentMarginTop=style.ContentMarginBottom=6;b.AddThemeStyleboxOverride(state,style);}

    }

    // ---------------- UI wiring ----------------
    private void WireUi()
    {
        Ui.PlayBtn.Pressed += () => { PopulateWorlds(); Ui.MenuRoot.Visible=false; Ui.WorldsRoot.Visible = true; };
        Ui.WorldsBack.Pressed += () => {Ui.WorldsRoot.Visible = false;Ui.MenuRoot.Visible=true;};
        Ui.WorldRename.Confirmed += () =>
        {
            var entry=_worldIdx.worlds.Find(w=>w.id==_renameWorldId);
            string name=Ui.WorldName.Text.Trim();
            if(entry==null||name.Length==0)return;
            entry.name=name;WorldStore.SaveIndex(_worldIdx);PopulateWorlds();
        };
        Ui.WorldsNew.Pressed += () => OpenWorldSetup(null);
        Ui.WorldSetup.Back.Pressed+=()=>Ui.WorldSetup.Hide();
        Ui.WorldSetup.Save.Pressed+=SaveWorldSetup;
        Ui.WorldSetup.DuplicateButton.Pressed+=DuplicateWorld;
        Ui.DownBtn.ButtonDown+=()=>PlayerNode.FlyDown=true;Ui.DownBtn.ButtonUp+=()=>PlayerNode.FlyDown=false;
        Ui.FlyBtn.Pressed+=()=>{if(Creative){PlayerNode.Flying=!PlayerNode.Flying;PlayerNode.VelY=0;RefreshHud();}};
        Ui.SettingsBtn.Pressed += () => Ui.SettingsRoot.Visible = true;
        Ui.ExitBtn.Pressed += () => Ui.ExitDlg.Visible = true;
        Ui.ExitNo.Pressed += () => Ui.ExitDlg.Visible = false;
        Ui.ExitYes.Pressed += ExitApp;
        Ui.SettingsBack.Pressed += CloseSettings;
        Ui.SensSlider.ValueChanged += v =>
        {
            _settings.sens = v;
            Ui.SensVal.Text = $"{v:0.0}x";
            PlayerNode.Sens = (float)v;
            SaveSettings();
        };
        Ui.InvertOff.Pressed += () => { _settings.invert = false; ApplySettings(); SaveSettings(); };
        Ui.InvertOn.Pressed += () => { _settings.invert = true; ApplySettings(); SaveSettings(); };
        string[] qv = { "low", "medium", "high", "ultra" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            Ui.QualityBtns[i].Pressed += () => { _settings.quality = qv[idx]; ApplySettings(); SaveSettings(); };
        }
        Ui.ChopBtn.Pressed += Chop;
        Ui.JumpBtn.ButtonDown += () => {PlayerNode.WantsJump = true;PlayerNode.FlyUp=true;};
        Ui.JumpBtn.ButtonUp+=()=>PlayerNode.FlyUp=false;
        Ui.CraftBtn.Pressed += Craft;
        Build.BuildUi();
        Ui.BackpackRoot.Game=this;
        Ui.BackpackRoot.Craft.Pressed+=CraftPacked;
        Ui.BackpackRoot.Place.Pressed+=PlacePacked;
        Ui.Quickbar.Chosen+=slot=>{if(State!=GameState.Game||Ui.PauseRoot.Visible||Ui.SettingsRoot.Visible||Ui.GameExitDlg.Visible||Ui.BackpackRoot.Visible)return;bool already=SelectedSlot==slot;SelectedSlot=slot;RefreshHud();if(already&&HotbarItems[slot]=="campfire")PlacePacked();};
        Ui.GearBtn.Pressed += () =>
        {
            // the gear icon opens the pause menu (PLAY / SAVE / SETTINGS / EXIT); its SETTINGS button then shows Settings alone
            if (State != GameState.Game || Ui.PauseRoot.Visible || Ui.SettingsRoot.Visible || Ui.GameExitDlg.Visible) return;
            OpenPause();
        };
        Ui.BackpackBtn.Pressed += () => { if (State == GameState.Game && !Ui.PauseRoot.Visible && !Ui.SettingsRoot.Visible && !Ui.GameExitDlg.Visible) {ResetTouches();Ui.BackpackRoot.Open();} };
        Ui.BackpackClose.Pressed += () => Ui.BackpackRoot.Visible = false;
        Ui.PPlay.Pressed += () => Ui.PauseRoot.Visible = false;
        Ui.PSettings.Pressed += () => { _settingsFromPause = true; Ui.PauseRoot.Visible = false; Ui.SettingsRoot.Visible = true; };   // Settings alone on screen; BACK returns to the pause menu
        Ui.PSave.Pressed += () =>
        {
            bool ok = SaveGame();
            Ui.PauseStatus.Text = ok ? "Game saved" : "Could not save on this device";
            Ui.Say(ok ? "Game saved" : "Save failed");
        };
        Ui.PExit.Pressed += OpenGameExit;
        Ui.GxCancel.Pressed += () => Ui.GameExitDlg.Visible = false;
        Ui.GxMenu.Pressed += () =>
        {
            Ui.GameExitDlg.Visible = false;
            Ui.PauseRoot.Visible = false;
            SetState(GameState.Menu);
        };
        Ui.GxQuit.Pressed += () => { Ui.GameExitDlg.Visible = false; ExitApp(); };
    }

    private void ExitApp() => GetTree().Quit();

    /// <summary>b127: the game opens on the worlds list, with the title menu one tap back.</summary>
    public void BootToWorlds()
    {
        PopulateWorlds();
        Ui.MenuRoot.Visible = false;
        Ui.WorldsRoot.Visible = true;
    }

    public void SetState(GameState s)
    {
        State = s;
        bool inGame = s == GameState.Game;
        Ui.MenuRoot.Visible = !inGame;
        Ui.WorldsRoot.Visible = false;
        Ui.WorldSetup.Hide();
        Ui.SetHudVisible(inGame);
        Ui.PauseRoot.Visible = false;
        Ui.BackpackRoot.Visible = false;
        Ui.SettingsRoot.Visible = false;
        Ui.ExitDlg.Visible = false;
        Ui.GameExitDlg.Visible = false;
        _menuCam.Current = !inGame;
        PlayerNode.Cam.Current = inGame;
        ResetTouches();
        ApplySettings();
        RefreshHud();
    }

    private void ResetTouches()
    {
        _moveId = _lookId = -1;
        PlayerNode.MoveX = PlayerNode.MoveY = 0;PlayerNode.FlyDown=false;PlayerNode.FlyUp=false;
        Ui.ResetStick();
    }

    private bool _settingsFromPause;
    private void CloseSettings()
    {
        Ui.SettingsRoot.Visible = false; SaveSettings();
        if (_settingsFromPause && State == GameState.Game) Ui.PauseRoot.Visible = true;
        _settingsFromPause = false;
    }

    public void OpenPause()
    {
        if (State != GameState.Game) return;
        ResetTouches();
        Ui.BackpackRoot.Visible = false;
        Ui.PauseStatus.Text = WorldSaveManager.SaveInfoText(CurrentSavePath);
        Ui.PauseRoot.Visible = true;
    }

    private void OpenGameExit()
    {
        Ui.GxMsg.Text = "Closing the app loses unsaved progress. Use SAVE first.";
        Ui.GameExitDlg.Visible = true;
    }

    // ---------------- game rules ----------------
    public float StrikeDelay=System.Array.Exists(OS.GetCmdlineUserArgs(),x=>x.StartsWith("--ows")&&x!="--owshit")?0f:0.14f;double _strikeDue=-1,_strikeLock;
    public bool StrikePending=>_strikeDue>=0;
    /// <summary>How far the held tool actually reaches. Axe and pickaxe reach further than bare hands.</summary>
    public float StrikeReach=>AxeEquipped||PickaxeEquipped?WorldSettings.ToolReach:WorldSettings.HandReach;
    public void Chop()
    {
        if (State != GameState.Game || WaitingForSpawnTerrain || Ui.PauseRoot.Visible || Ui.SettingsRoot.Visible || Ui.GameExitDlg.Visible || Ui.BackpackRoot.Visible) return;
        double now=Time.GetTicksMsec()/1000.0;
        if (_strikeDue>=0||now<_strikeLock) return;
        var animal = NearestAnimalInView(StrikeReach);
        if (animal != null) { HitAnimal(animal); return; }
        var orchard = Structs?.AimedOrchard(PlayerNode.Cam, StrikeReach);
        if (orchard != null)
        {
            if (Structs.PickOrchardApple(orchard)) ReceiveApple(orchard.GlobalPosition + Vector3.Up * 2f);
            return;
        }
        if (AppleSelected) { EatApple(); return; }
        if (StewSelected) { EatStew(); return; }
        if (MeatSelected) { EatMeat(); return; }
        if (CookedSelected) { EatCooked(); return; }
        var plant = Streamer?.NearestPlant(PlayerNode.Cam, StrikeReach);
        if (plant != null) { PickPlant(plant); return; }
        var pick = Pickups?.Aimed(PlayerNode.Cam);
        if (pick != null) { PlayerNode.Kick(-0.05f, 0.02f, 0.06f); TakePickup(pick); return; }
        var crate = Structs?.AimedCrate(PlayerNode.Cam, StrikeReach);
        if (crate != null) { OpenCrate(crate); return; }
        var door = Build?.AimedDoor(PlayerNode.Cam, 3.0f);
        if (door != null) { Build.ToggleDoor(door); Ui.Reticle.Hit(); return; }
        if (NearCampfire && Meats >= 1 && Mushrooms >= 1) { CookStew(); return; }
        if (NearCampfire && Meats >= 1) { CookMeat(); return; }
        if (NearCampfire && Flowers >= 3) { DyeFlame(); return; }
        PlayerNode.Kick(-0.05f, 0.02f, 0.06f);   // swing animation: quick dip and roll
        if (AxeEquipped || PickaxeEquipped) PlayerNode.SwingAxe();
        if (StrikeDelay <= 0f) { Strike(); return; }
        _strikeDue = now + StrikeDelay; _strikeLock = now + 0.42;
        _actionUntil = now + 1.2;   // damage lands when the swing reaches its target, not on the button press
    }

    /// <summary>Generator 9: take one apple from a tree. The fruit is a fixed list per tree, so the
    /// apple that disappears is the same apple after a save and reload.</summary>
    public void PickApple(ResourceGenerator tr)
    {
        var stream = World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
        if (stream == null || !stream.PickApple(tr)) { Ui.Say("No apples left on this tree."); return; }
        ReceiveApple(new Vector3(tr.X, TerrainNoise.HeightAtFar(tr.X, tr.Z) + 2.1f, tr.Z));
    }

    void ReceiveApple(Vector3 p)
    {
        Apples++;
        bool slotted=false;for(int i=0;i<9;i++)if(HotbarItems[i]=="apple"){slotted=true;break;}
        if(!slotted)for(int i=0;i<9;i++)if(string.IsNullOrEmpty(HotbarItems[i])){HotbarItems[i]="apple";break;}
        PlayerNode.Kick(-0.04f, 0f, 0.05f);
        Fx.Burst(this, p, new Color("c8342a"), 6, 1.4f, 0.06f, 0.5f, Vector3.Up * 0.4f, 120f);
        Ui.Say($"Apple picked ({Apples} in bag)");
        Ui.Reticle.Hit();
        RefreshHud();
    }

    /// <summary>b75: collect a flower or a mushroom. The plant keeps its stable id, so it stays
    /// collected after its chunk unloads, after a save and after a reload.</summary>
    public void PickPlant(Node3D plant)
    {
        var st = Streamer;
        if (st == null || plant == null || !plant.HasMeta("plant")) return;
        var kind = (SpawnKind)(int)plant.GetMeta("plant");
        if (!st.HarvestPlant(plant)) return;
        string item = kind == SpawnKind.Flower ? "flower" : "mushroom";
        if (kind == SpawnKind.Flower) Flowers++; else Mushrooms++;
        bool slotted=false;for(int i=0;i<9;i++)if(HotbarItems[i]==item){slotted=true;break;}
        if(!slotted)for(int i=0;i<9;i++)if(string.IsNullOrEmpty(HotbarItems[i])){HotbarItems[i]=item;break;}
        PlayerNode.Kick(-0.04f, 0f, 0.05f);
        var col = kind == SpawnKind.Flower ? new Color("f2d14b") : new Color("c0392b");
        Fx.Burst(this, plant.GlobalPosition + Vector3.Up * 0.25f, col, 7, 1.6f, 0.05f, 0.5f, Vector3.Up * 0.5f, 120f);
        Ui.Say(kind == SpawnKind.Flower ? $"Flower picked ({Flowers} in bag)" : $"Mushroom picked ({Mushrooms} in bag)");
        Ui.Reticle.Hit();
        RefreshHud();
    }

    /// <summary>b77: three flowers dye the campfire flame. The dye is a shader tint on the flame
    /// materials, and the colour index is saved, so the fire keeps its colour after a reload.</summary>
    public bool DyeFlame()
    {
        if (!NearCampfire || Flowers < 3) return false;
        Flowers -= 3;
        FireDye = FireDye % (DyeColors.Length - 1) + 1;
        ApplyFireDye();
        Ui.Say($"Campfire flame dyed {DyeNames[FireDye]} ({Flowers} flowers left)");
        RefreshHud();
        return true;
    }

    /// <summary>Push the saved dye colour onto every flame material of the campfire.</summary>
    public void ApplyFireDye()
    {
        var tint = DyeColors[Mathf.Clamp(FireDye, 0, DyeColors.Length - 1)];
        foreach (var f in Campfires)
        {
            if (f == null || !GodotObject.IsInstanceValid(f)) continue;
            foreach (var c in f.GetChildren())
                if (c is CampfireGlow glow) glow.SetDye(tint, FireDye > 0);
        }
    }

    /// <summary>b135: raw meat over the fire. Takes a moment, and the meat is only taken when it is done.</summary>
    public bool CookMeat()
    {
        var fire = NearestCampfire;
        if (fire == null || !NearCampfire || Meats <= 0 || Cooking) return false;
        CookReadyAt = Time.GetTicksMsec() / 1000.0 + CookSeconds;
        PlayerNode.Kick(-0.02f, 0f, 0.03f);
        Fx.Burst(this, fire.Position + Vector3.Up * 0.6f, new Color("c07a4a"), 6, 1.4f, 0.05f, 0.45f, Vector3.Up * 0.6f, 100f);
        Ui.Say("Cooking meat at the fire...");
        RefreshHud();
        return true;
    }

    void FinishCooking()
    {
        CookReadyAt = -1;
        if (Meats <= 0) return;
        Meats--; CookedMeats++;
        bool slotted = false;
        for (int i = 0; i < 9; i++) if (HotbarItems[i] == "cookedmeat") { slotted = true; break; }
        if (!slotted) for (int i = 0; i < 9; i++) if (string.IsNullOrEmpty(HotbarItems[i])) { HotbarItems[i] = "cookedmeat"; break; }
        if (NearestCampfire is { } fire)
            Fx.Burst(this, fire.Position + Vector3.Up * 0.8f, new Color("e0a45a"), 10, 1.8f, 0.06f, 0.5f, Vector3.Up * 0.7f, 110f);
        Ui.Say($"Cooked meat ready ({CookedMeats} in bag)");
        RefreshHud();
    }

    /// <summary>b77: a mushroom and now a piece of meat cooked at the campfire make a stew.</summary>
    public bool CookStew()
    {
        var fire = NearestCampfire;
        if (fire == null || !NearCampfire || Mushrooms < 1 || Meats < 1) return false;
        Mushrooms -= 1; Meats -= 1; Stews++;
        bool slotted=false;for(int i=0;i<9;i++)if(HotbarItems[i]=="stew"){slotted=true;break;}
        if(!slotted)for(int i=0;i<9;i++)if(string.IsNullOrEmpty(HotbarItems[i])){HotbarItems[i]="stew";break;}
        PlayerNode.Kick(-0.03f, 0f, 0.04f);
        Fx.Burst(this, fire.Position + Vector3.Up * 0.55f, new Color("e0a45a"), 9, 1.8f, 0.06f, 0.5f, Vector3.Up * 0.7f, 110f);
        Ui.Say($"Stew cooked ({Stews} in bag)");
        RefreshHud();
        return true;
    }

    /// <summary>b77: eat a stew for a real meal's worth of health. Refuses at full health so the
    /// meal is never wasted by a stray press.</summary>
    public void EatStew()
    {
        if (Stews <= 0) { Ui.Say("No stew in the bag."); return; }
        if (!HasHealth) { Ui.Say("Health is off in creative."); return; }
        if (Health >= WorldRules.MaxHealth - 0.01f) { Ui.Say("Already at full health."); return; }
        Stews--;
        FeedHunger(StewFood);
        float before = Health;
        Health = Mathf.Min(WorldRules.MaxHealth, Health + StewHeal);
        PlayerNode.Kick(-0.03f, 0f, 0.04f);
        Fx.Burst(this, PlayerNode.Position + Vector3.Up * 1.4f, new Color("e0a45a"), 8, 1.0f, 0.05f, 0.4f, Vector3.Up * 0.5f, 90f);
        Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
        Ui.Say($"Ate a stew (+{Mathf.RoundToInt(Health - before)} health)");
        RefreshHud();
    }

    /// <summary>b72: eat one apple from the bag for a little health. Refuses when there is nothing
    /// to heal, so an apple is never wasted by a stray press.</summary>
    /// <summary>b133: eat a piece of meat. More than an apple, less than a stew.</summary>
    public void EatMeat()
    {
        if (Meats <= 0) { Ui.Say("No meat in the bag."); return; }
        if (!HasHealth) { Ui.Say("Health is off in creative."); return; }
        if (Health >= WorldRules.MaxHealth - 0.01f) { Ui.Say("Already at full health."); return; }
        Meats--;
        FeedHunger(MeatFood);
        float before = Health;
        Health = Mathf.Min(WorldRules.MaxHealth, Health + MeatHeal);
        PlayerNode.Kick(-0.03f, 0f, 0.04f);
        Fx.Burst(this, PlayerNode.Position + Vector3.Up * 1.4f, new Color("b5533f"), 8, 1.0f, 0.05f, 0.4f, Vector3.Up * 0.5f, 90f);
        Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
        Ui.Say($"Ate meat (+{Mathf.RoundToInt(Health - before)} health)");
        RefreshHud();
    }

    /// <summary>b135: cooked meat. More than raw, less than a stew.</summary>
    public void EatCooked()
    {
        if (CookedMeats <= 0) { Ui.Say("No cooked meat in the bag."); return; }
        if (!HasHealth) { Ui.Say("Health is off in creative."); return; }
        if (Health >= WorldRules.MaxHealth - 0.01f) { Ui.Say("Already at full health."); return; }
        CookedMeats--;
        FeedHunger(CookedMeatFood);
        float before = Health;
        Health = Mathf.Min(WorldRules.MaxHealth, Health + CookedMeatHeal);
        PlayerNode.Kick(-0.03f, 0f, 0.04f);
        Fx.Burst(this, PlayerNode.Position + Vector3.Up * 1.4f, new Color("8a4a2f"), 8, 1.0f, 0.05f, 0.4f, Vector3.Up * 0.5f, 90f);
        Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
        Ui.Say($"Ate cooked meat (+{Mathf.RoundToInt(Health - before)} health)");
        RefreshHud();
    }

    public void EatApple()
    {
        if (Apples <= 0) { Ui.Say("No apples in the bag."); return; }
        if (!HasHealth) { Ui.Say("Health is off in creative."); return; }
        if (Health >= WorldRules.MaxHealth - 0.01f) { Ui.Say("Already at full health."); return; }
        Apples--;
        FeedHunger(AppleFood);
        float before = Health;
        Health = Mathf.Min(WorldRules.MaxHealth, Health + AppleHeal);
        PlayerNode.Kick(-0.03f, 0f, 0.04f);
        Fx.Burst(this, PlayerNode.Position + Vector3.Up * 1.4f, new Color("d24a3a"), 6, 0.9f, 0.05f, 0.4f, Vector3.Up * 0.5f, 90f);
        Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
        Ui.Say($"Ate an apple (+{Mathf.RoundToInt(Health - before)} health)");
        RefreshHud();
    }

    /// <summary>The moment of contact. Only a target the tool actually touches takes damage.</summary>
    /// <summary>b133: the animal in front of the camera, within reach. Animals carry no colliders, so this
    /// is an angle test rather than a ray: anything within about 30 degrees of the reticle.</summary>
    public VillageAnimal NearestAnimalInView(float reach)
    {
        var origin = PlayerNode.Cam.GlobalPosition;
        var dir = -PlayerNode.Cam.GlobalBasis.Z.Normalized();
        VillageAnimal best = null; float bestScore = -1f;
        foreach (var a in VillageAnimal.All)
        {
            if (a == null || !GodotObject.IsInstanceValid(a) || a.Dead) continue;
            var to = a.GlobalPosition + Vector3.Up * 0.5f - origin;
            float d = to.Length();
            if (d > reach + 0.8f || d < 0.001f) continue;
            float dot = dir.Dot(to / d);
            if (dot < 0.86f) continue;
            float score = dot - d * 0.01f;
            if (score > bestScore) { bestScore = score; best = a; }
        }
        return best;
    }

    /// <summary>b133: one hit on an animal. Bare hands hurt him the way bare-handed chopping does.</summary>
    public void HitAnimal(VillageAnimal a)
    {
        bool axeHit = AxeEquipped;
        if (!axeHit && HandsTooHurt) { Ui.Say("Too hurt to swing bare-handed. Rest, or use an axe."); return; }
        float dmg = axeHit ? 5f : 2f;
        var p = a.GlobalPosition + Vector3.Up * 0.6f;
        var away = a.GlobalPosition - PlayerNode.Position; away.Y = 0;
        away = away.LengthSquared() < 0.001f ? Vector3.Back : away.Normalized();
        _huntUntil = Time.GetTicksMsec() / 1000.0 + 1.2;
        bool killed = a.Hurt(dmg, PlayerNode.Position);
        PlayerNode.Kick(-0.04f, 0f, 0.08f);
        if (axeHit) PlayerNode.SwingAxe();
        Fx.Burst(this, p, new Color("d8d2c4"), axeHit ? 12 : 7, 2.6f, 0.06f, 0.4f, away + Vector3.Up * 0.4f, 90f);
        Ui.Reticle.Hit();
        if (!axeHit && HasHealth) { Health = Mathf.Max(0f, Health - WorldRules.HandHurt); Ui.HurtFlash(); Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth); }
        if (killed)
        {
            Meats++;
            bool slotted = false;
            for (int i = 0; i < 9; i++) if (HotbarItems[i] == "meat") { slotted = true; break; }
            if (!slotted) for (int i = 0; i < 9; i++) if (string.IsNullOrEmpty(HotbarItems[i])) { HotbarItems[i] = "meat"; break; }
            Fx.Burst(this, p, new Color("a8452f"), 14, 3.2f, 0.07f, 0.5f, Vector3.Up * 0.6f, 110f);
            Ui.Say($"The {a.Species.ToLower()} went down. +1 meat ({Meats} in bag)");
        }
        else Ui.Say($"{a.Species} hit. It runs.");
        RefreshHud();
    }

    public void Strike()
    {
        if (State != GameState.Game) return;
        float reach = StrikeReach;
        var rock = Pickups?.AimedBoulder(PlayerNode.Cam, reach);
        if (rock != null) { MineBoulder(rock); return; }
        var tr = PlayerNode.NearestTreeInView(World.Vegetation.Trees, reach);
        if (tr == null)
        {
            bool far = (Pickups?.AimedBoulder(PlayerNode.Cam, WorldSettings.Reach) != null) || PlayerNode.NearestTreeInView(World.Vegetation.Trees) != null;
            Ui.Say(far ? "Too far. Step closer." : "Swing hit nothing.");
            return;
        }
        if (tr.Registry && tr.ApplesLeft > 0) { PickApple(tr); return; }
        bool axeHit=AxeEquipped;
        if (!axeHit && HandsTooHurt) { Ui.Say("Too hurt to punch the tree. Rest, or use an axe."); return; }
        int damage=WorldRules.ChopDamage(_world)+(axeHit?WorldRules.AxeBonus:0);
        tr.Hp-=damage;
        ShakeTree(tr, PlayerNode.Position);
        int gained=Creative?WorldRules.WoodYield(_world):axeHit?WorldRules.AxeWood(Rng):WorldRules.HandWood(Rng);
        Wood+=gained;
        if(!axeHit&&HasHealth){Health=Mathf.Max(0,Health-WorldRules.HandHurt);Ui.HurtFlash();}

        // wood chips fly back toward the player from the hit point
        var hitPos = PlayerNode.LastHitPos;
        Vector3 toPlayer = PlayerNode.Position - hitPos;
        toPlayer.Y = 0;
        toPlayer = toPlayer.Normalized();
        Fx.Burst(this, hitPos + toPlayer * 0.35f, new Color("b98a52"), axeHit?24:12, axeHit?5.5f:4.5f, 0.07f, 0.55f,
            toPlayer + Vector3.Up * 0.5f, 55f);
        if(axeHit){Fx.Burst(this, hitPos + toPlayer * 0.3f, new Color("e0c08a"), 8, 3.2f, 0.045f, 0.4f, toPlayer + Vector3.Up * 0.8f, 70f);PlayerNode.Kick(-0.03f,0f,0.12f);}
        Fx.Burst(this, hitPos + toPlayer * 0.15f, new Color("8a6a45"), 8, 2.2f, 0.12f, 0.5f, Vector3.Up * 0.3f + toPlayer * 0.3f, 90f, -1f);   // bark dust
        Fx.Burst(this, new Vector3(tr.X, hitPos.Y + 2.2f, tr.Z), new Color("5fae52"), axeHit?10:5, 1.6f, 0.07f, 0.9f, Vector3.Down * 0.3f, 160f, 2.5f);   // leaves shaken loose
        Ui.Reticle.Hit();

        if (tr.Hp <= 0)
        {
            if (!tr.ImportedVisual) tr.Visible = false;
            else { _shaking.RemoveAll(s => s.tree == tr); tr.Basis = Basis.Identity; }
            FellTree(tr);
            Ui.Say($"+{gained} wood. Tree down");
        }
        else
        {
            int left=Mathf.CeilToInt(tr.Hp/(float)damage);
            Ui.Say($"+{gained} wood  ({left} more {(left==1?"hit":"hits")})");
        }
        RefreshHud();
    }

    /// <summary>Big stones can only be broken with the pickaxe. Each hit drops a random 1 to 3 stone; the stone breaks after a few hits.</summary>
    public void MineBoulder(PickupField.Item rock)
    {
        if (!PickaxeEquipped) { Ui.Say(HasPickaxe ? "Select the pickaxe on a shortcut slot to break this stone." : "Too hard for bare hands. Craft a pickaxe."); return; }
        rock.Hits++;
        int gained = Rng.Next(1, 4);
        Stone += gained;
        var centre = rock.Pos + Vector3.Up * rock.Radius * 0.55f;
        Vector3 toPlayer = PlayerNode.Position - centre; toPlayer.Y = 0; toPlayer = toPlayer.Normalized();
        Fx.Burst(this, centre + toPlayer * rock.Radius * 0.8f, new Color("b9b6ae"), 14, 4.5f, 0.06f, 0.5f, toPlayer + Vector3.Up * 0.5f, 60f);
        Fx.Burst(this, centre + toPlayer * rock.Radius * 0.85f, new Color("ffe9a8"), 7, 6f, 0.035f, 0.25f, toPlayer + Vector3.Up * 0.3f, 80f);   // sparks
        Fx.Burst(this, centre + toPlayer * rock.Radius * 0.85f, new Color("9d9a92"), 6, 2f, 0.14f, 0.6f, Vector3.Up * 0.3f + toPlayer * 0.3f, 90f, -1f);   // dust
        
        PlayerNode.Kick(-0.03f, 0f, 0.12f);
        Ui.Reticle.Hit();
        if (rock.Hits >= PickupField.BoulderHits)
        {
            Fx.Burst(this, centre, new Color("a9a69e"), 30, 5f, 0.1f, 0.8f, Vector3.Up, 140f, -6f);
            Pickups.Remove(rock);
            Ui.Say($"+{gained} stone. Stone broken");
        }
        else
        {
            if (rock.Node != null) rock.Node.Scale = Vector3.One * (1f - 0.07f * rock.Hits);
            int left = PickupField.BoulderHits - rock.Hits;
            Ui.Say($"+{gained} stone  ({left} more {(left == 1 ? "hit" : "hits")})");
        }
        RefreshHud();
    }

    /// <summary>Hand pickup of a small stone or stick lying on the ground.</summary>
    public void TakePickup(PickupField.Item it)
    {
        int n=1;
        if(it.Kind=="stone")Stone+=n;else Stick+=n;
        Pickups.Remove(it);
        Fx.Burst(this, it.Pos+Vector3.Up*0.15f, it.Kind=="stone"?new Color("b5b1a8"):new Color("a77c4d"), 8, 2.2f, 0.04f, 0.4f, Vector3.Up, 60f);
        Ui.Reticle.Hit();
        Ui.Say($"+{n} {it.Kind}");
        RefreshHud();
    }

    /// <summary>b88: open a crate inside a ruin. Its contents are fixed by the world seed, and the crate
    /// stays open for the rest of the session (nothing about it is written to the save).</summary>
    public void OpenCrate(CrateNode c)
    {
        if (c.Opened) { Ui.Say("This crate is already empty."); return; }
        c.SetOpened();
        Wood += c.LootWood; Stone += c.LootStone; Stick += c.LootStick;
        Structs?.MarkOpened(c.Key);
        var p = c.GlobalPosition + Vector3.Up * 0.7f;
        Fx.Burst(this, p, new Color("c9a06a"), 10, 2.2f, 0.05f, 0.5f, Vector3.Up, 90f);
        PlayerNode.Kick(-0.04f, 0f, 0.06f);
        Ui.Reticle.Hit();
        Ui.Say($"+{c.LootWood} wood +{c.LootStone} stone +{c.LootStick} stick");
        RefreshHud();
    }

    /// <summary>The felled tree gives a puff of leaves (no log pieces; the wood goes straight to the counter). It regrows after RegrowMs.</summary>
    Vector2 _peak;
    void TerrainStats()
    {
        {
            int ok=0,fail=0,dupe=0;var ids=new System.Collections.Generic.HashSet<int>();float minSpawnH=999;
            for(int seed=1;seed<=30;seed++)
            {
                var w=new WorldStore.WorldEntry{seed=seed*7919,generator=6};
                try{WorldSpawnManager.ChooseFor(w);WorldSeedManager.SetWorld(w.seed,6);float h=TerrainNoise.HeightAtFar(w.spawnX,w.spawnZ);if(h>=2.2f){ok++;minSpawnH=Mathf.Min(minSpawnH,h);}else fail++;}catch{fail++;}
            }
            WorldSeedManager.SetWorld(7,6);
            {   // origin invariance: same logical point gives the same terrain, biome inputs, tree and tree id at any origin
                int bad=0,checks=0,treeChecks=0;var rr=new System.Random(99);
                var origins=new[]{(0.0,0.0),(4200.0*5,-4200.0*9),(4200.0*3000,4200.0*2500),(-4200.0*800,4200.0*1)};
                foreach(var (ox,oz) in origins)for(int k=0;k<2000;k++)
                {
                    // the player stays within a few km of the origin, so local coords are small floats
                    float lxl=(float)(rr.NextDouble()*8000-4000),lzl=(float)(rr.NextDouble()*8000-4000);double lx=ox+lxl,lz=oz+lzl;
                    WorldOrigin.Reset();float h0=Gen6Terrain.HeightD(lx,lz);
                    WorldOrigin.Set(ox,oz);float h1=NewWorldTerrain.Height(lxl,lzl);checks++;if(Mathf.Abs(h1-h0)>0.001f)bad++;
                    WorldOrigin.Reset();double t0=NewWorldTerrain.Noise(lx/210.0,lz/210.0,101),m0=NewWorldTerrain.Noise(lx/155.0,lz/155.0,211);
                    WorldOrigin.Set(ox,oz);checks+=2;if(System.Math.Abs(NewWorldTerrain.Temperature(lxl,lzl)-t0)>1e-9)bad++;if(System.Math.Abs(NewWorldTerrain.Moisture(lxl,lzl)-m0)>1e-9)bad++;
                }
                foreach(var (ox,oz) in origins)for(int t=0;t<300;t++)
                {
                    WorldOrigin.Set(ox,oz);int oi=WorldOrigin.ChunkI,oj=WorldOrigin.ChunkJ;int li=rr.Next(-90,90),lj=rr.Next(-90,90),slot=rr.Next(0,9);
                    bool e1=NewWorldTerrain.TreePosition(li,lj,slot,out var p1);int id1=NewWorldTerrain.TreeId(li,lj,slot);
                    // reference: evaluate the same logical chunk from origin 0 (logical coordinates up to 12.6e6 m; position compared as offsets)
                    WorldOrigin.Reset();bool e0=NewWorldTerrain.TreePosition(li+oi,lj+oj,slot,out var p0);int id0=NewWorldTerrain.TreeId(li+oi,lj+oj,slot);treeChecks++;
                    float dx=p0.X-(float)(oi*42.0)-p1.X,dz=p0.Y-(float)(oj*42.0)-p1.Y;
                    bool posOk=!e0||(Mathf.Abs(dx)<.5f&&Mathf.Abs(dz)<.5f);
                    if(e1!=e0||id1!=id0||!posOk)bad++;
                }
                WorldOrigin.Reset();
                GD.Print($"OWSORIGIN invariance heightBiomeChecks={checks} treeChecks={treeChecks} mismatches={bad}");
            }
            {   // float32 precision table (computed, not observed in-engine)
                foreach(double d in new[]{1000.0,32700.0,119700.0,500000.0,1000000.0})
                {
                    float f=(float)d;float ulp=Mathf.Abs(System.BitConverter.Int32BitsToSingle(System.BitConverter.SingleToInt32Bits(f)+1)-f);
                    float step=7f/60f;float moved=(f+step)-f;
                    GD.Print($"OWSPRECISION dist={d:F0}m float32_ulp={ulp*1000:F2}mm walkStep(0.117m)->{moved:F4}m error={Mathf.Abs(moved-step)*1000:F1}mm");
                }
            }
            {   // continuity: height jump across 42 m chunk borders vs the same spacing inside chunks (1 m step)
                float borderMax=0,innerMax=0;int rng=12345;
                for(int k=0;k<60000;k++){rng=rng*1103515245+12345;float u=((rng>>8)&0xFFFF)/65535f,v=((rng>>4)&0xFFFF)/65535f;float x=-40000+u*80000,z=-40000+v*80000;
                    float bx=Mathf.Round(x/42f)*42f,ix=bx+21f;
                    borderMax=Mathf.Max(borderMax,Mathf.Abs(NewWorldTerrain.Height(bx+.5f,z)-NewWorldTerrain.Height(bx-.5f,z)));
                    innerMax=Mathf.Max(innerMax,Mathf.Abs(NewWorldTerrain.Height(ix+.5f,z)-NewWorldTerrain.Height(ix-.5f,z)));}
                GD.Print($"OWSCONT borderMaxJump1m={borderMax:F3} innerMaxJump1m={innerMax:F3}");
            }
            foreach(var (i,j) in new[]{(-2850,-2850),(2849,2849),(0,0),(-2850,2849),(2849,-2850),(100,-100),(-1,-1)})for(int slot=0;slot<9;slot++)if(!ids.Add(NewWorldTerrain.TreeId(i,j,slot)))dupe++;
            float a=NewWorldTerrain.Height(90000.5f,-90000.25f),b=NewWorldTerrain.Height(90000.5f,-90000.25f);
            GD.Print($"OWSGEN6 spawnOk={ok} spawnFail={fail} minSpawnH={minSpawnH:F1} treeIdDupes={dupe} treeIdMax={NewWorldTerrain.TreeId(2849,2849,8)} deterministic={a==b} far90km={a:F1}");
        }
        foreach(int gv in new[]{5,6})foreach(int seed in new[]{1,7,12345})
        {
            WorldSeedManager.SetWorld(seed,gv);float mx=-999,sum=0,mxX=0,mxZ=0;int n=0,above100=0,above118=0;float maxSlope=0;
            for(int zi=-10000;zi<=10000;zi+=50)for(int xi=-10000;xi<=10000;xi+=50)
            {float h=NewWorldTerrain.Height(xi,zi);if(h>mx){mx=h;mxX=xi;mxZ=zi;}if(h>1){sum+=h;n++;}if(h>100)above100++;if(h>118)above118++;
             float sl=Mathf.Abs(NewWorldTerrain.Height(xi+50,zi)-h)/50f;if(h>1&&sl>maxSlope)maxSlope=sl;}
            if(gv==6&&seed==7)_peak=new Vector2(mxX,mxZ);
            GD.Print($"OWSTERRAIN gen={gv} seed={seed} maxH={mx:F0} meanLandH={sum/System.Math.Max(n,1):F0} cells>100={above100} cells>118={above118} maxSlope={maxSlope:F2}");
        }
        foreach(int gv in new[]{5,6})
        {
            WorldSeedManager.SetWorld(7,gv);using var im=Image.CreateEmpty(500,250,false,Image.Format.Rgb8);
            for(int py=0;py<250;py++)for(int px=0;px<500;px++)
            {float wx=(gv>=6?-10000+px*40:-2500+px*10),wz=(gv>=6?-5000+py*40:-1250+py*10),h=NewWorldTerrain.Height(wx,wz);
             var c=h<WorldSettings.WaterY?new Color("1679aa"):BiomeGenerator.GroundColor(BiomeGenerator.BiomeAt(wx,wz,h,.2f));
             float sh=Mathf.Clamp(.85f+(NewWorldTerrain.Height(wx-(gv>=6?40:10),wz-(gv>=6?40:10))-h)*(gv>=6?.005f:.02f),.5f,1.2f);im.SetPixel(px,py,c*sh);}
            im.SavePng($"/downloads/b66-terrain-gen{gv}.png");
            if(gv==6){using var z2=Image.CreateEmpty(500,250,false,Image.Format.Rgb8);
             for(int py=0;py<250;py++)for(int px=0;px<500;px++){float wx=_peak.X-10000+px*40,wz=_peak.Y-5000+py*40,h=NewWorldTerrain.Height(wx,wz);
              var c=h<WorldSettings.WaterY?new Color("1679aa"):BiomeGenerator.GroundColor(BiomeGenerator.BiomeAt(wx,wz,h,.2f));
              float sh=Mathf.Clamp(.85f+(NewWorldTerrain.Height(wx-40,wz-40)-h)*.005f,.5f,1.2f);z2.SetPixel(px,py,c*sh);}
             z2.SavePng("/downloads/b66-range-gen6.png");GD.Print($"OWSPEAK at {_peak}");}
            using var pr=Image.CreateEmpty(500,200,false,Image.Format.Rgb8);pr.Fill(new Color("bfe3f5"));
            for(int px=0;px<500;px++){float h=NewWorldTerrain.Height(-2500+px*10,0);int top=199-(int)Mathf.Clamp(h/2f,-5,199);for(int y=Mathf.Max(top,0);y<200;y++)pr.SetPixel(px,y,h>74?new Color("f2f5f8"):new Color("5a9a4a"));}
            pr.SavePng($"/downloads/b66-profile-gen{gv}.png");
        }
        GetTree().Quit();
    }
    private void FellTree(ResourceGenerator tr)
    {
        tr.FelledAtMs = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var basePos = new Vector3(tr.X, TerrainNoise.HeightAtFar(tr.X, tr.Z), tr.Z);
        Fx.Burst(this, basePos + Vector3.Up * 4f, new Color("4f9a3a"), 30, 5f, 0.16f, 1.2f, Vector3.Up, 180f, -6f);
        PlayerNode.AddTrauma(0.35f);
    }

    /// <summary>Felled trees regrow after RegrowMs of real time. Deferred while the player stands on the spot.</summary>
    private void TickRegrow()
    {
        if (State != GameState.Game || !_world.treeRegrowth) return;
        long now = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var tr in World.Vegetation.Trees)
        {
            if (tr.Hp > 0 || tr.FelledAtMs <= 0 || now - tr.FelledAtMs < RegrowMs) continue;
            var pp = PlayerNode.Position;
            if (new Vector2(tr.X - pp.X, tr.Z - pp.Z).LengthSquared() < 9f) continue;  // retry next scan
            tr.FelledAtMs = 0;
            tr.Hp = ResourceGenerator.MaxHp;   // also restores the trunk collider
            tr.Visible = true;
            var basePos = new Vector3(tr.X, TerrainNoise.HeightAtFar(tr.X, tr.Z), tr.Z);
            Fx.Burst(this, basePos + Vector3.Up * 2f, new Color("4f9a3a"), 20, 4f, 0.12f, 0.9f, Vector3.Up, 120f, -5f);
            Ui.Say("A tree grew back");
        }
    }

    /// <summary>Spring a tree away from the source of the hit (chop).</summary>
    public void ShakeTree(ResourceGenerator tr, Vector3 from, float strength = 1f)
    {
        var d = new Vector2(tr.X - from.X, tr.Z - from.Z);
        d = d.LengthSquared() < 0.0001f ? new Vector2(1, 0) : d.Normalized();
        _shaking.RemoveAll(s => s.tree == tr);
        _shaking.Add((tr, _elapsed, _elapsed + 0.5, d * strength));
    }

    private void OnPlayerLanded(float impact)
    {
        var feet = new Vector3(PlayerNode.X, TerrainNoise.HeightAtFar(PlayerNode.X, PlayerNode.Z) + 0.05f, PlayerNode.Z);
        if (impact > 5f) Fx.Burst(this, feet, new Color("c9b78d"), 10, 2.5f, 0.1f, 0.5f, Vector3.Up, 80f, -8f);
        if (State == GameState.Game) Ui.Reticle.Kick(8f);
    }

    public void Craft()
    {
        if (State != GameState.Game || Ui.PauseRoot.Visible || Ui.BackpackRoot.Visible) return;
        if(PackedCampfires>0){PlacePacked();return;}
        if (Wood < CraftCost) { Ui.Say($"Need {CraftCost} wood"); return; }
        Wood -= CraftCost;
        float fx = -Mathf.Sin(PlayerNode.Yaw), fz = -Mathf.Cos(PlayerNode.Yaw);
        PlaceCampfire(PlayerNode.X + fx * 3, PlayerNode.Z + fz * 3);
        Won = true;
        Ui.Say("Campfire built! You survived the wild.");
        RefreshHud();
    }

    public void CraftPacked()
    {
        if(State!=GameState.Game||Ui.PauseRoot.Visible||Ui.SettingsRoot.Visible||Ui.GameExitDlg.Visible)return;
        if(PackedCampfires>=MaxPackedCampfires){Ui.BackpackRoot.Status.Text=$"{MaxPackedCampfires} campfires packed already.";return;}
        if(Wood<CraftCost){Ui.BackpackRoot.Status.Text=$"Need {CraftCost} wood.";return;}
        Wood-=CraftCost;PackedCampfires++;
        Ui.BackpackRoot.Status.Text="Campfire crafted. Assign/select its shortcut, or use Place.";RefreshHud();
    }
    public void PlacePacked()
    {
        if(State!=GameState.Game||Ui.PauseRoot.Visible||Ui.SettingsRoot.Visible||Ui.GameExitDlg.Visible||PackedCampfires<=0)return;
        float fx=-Mathf.Sin(PlayerNode.Yaw),fz=-Mathf.Cos(PlayerNode.Yaw);PlaceCampfire(PlayerNode.X+fx*3,PlayerNode.Z+fz*3);PackedCampfires--;Won=true;Ui.BackpackRoot.Status.Text="Campfire placed 3m ahead.";Ui.Say("Campfire built! You survived the wild.");RefreshHud();
    }

    /// <summary>b136: one campfire, his model, placed wherever he likes. A world can hold as many as he builds.</summary>
    public Node3D PlaceCampfire(float x, float z, bool animate = true)
    {
        var g = new Node3D { Name = $"Campfire{CampfireCount + 1}" };
        g.Position = new Vector3(x, TerrainNoise.HeightAtFar(x, z), z);
        AddChild(g);
        _flame = CampfireArt.Build(g);
        g.AddChild(new OmniLight3D { Name = "FireLight", LightColor = new Color("ff9540"), LightEnergy = 1.6f, OmniRange = 12f, Position = new Vector3(0, 1.4f, 0) });
        Campfires.Add(g);
        Fx.Embers(g, new Vector3(0, 1.0f, 0));
        if (animate) { g.Scale = Vector3.Zero; g.CreateTween().TweenProperty(g, "scale", Vector3.One, 0.7).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out); }
        ApplyFireDye();
        return g;
    }

    public void NormalizeItems()
    {
        foreach(var item in ItemIds)
        {
            int count=ItemCount(item);
            bool kept=false;
            for(int i=0;i<9;i++)if(HotbarItems[i]==item){if(count>0&&!kept)kept=true;else HotbarItems[i]="";}
            for(int i=0;i<33;i++)if(InventoryItems[i]==item){if(count>0&&!kept)kept=true;else InventoryItems[i]=null;}
            if(count>0&&!kept)for(int i=0;i<33;i++)if(string.IsNullOrEmpty(InventoryItems[i])){InventoryItems[i]=item;break;}
        }
        for(int i=0;i<9;i++)if(HotbarItems[i]!=""&&!IsItemId(HotbarItems[i]))HotbarItems[i]="";
    }
    /// <summary>b134: one step of hunger. The probe drives this directly so the numbers it reports come
    /// from the same code the game runs.</summary>
    public void TickHunger(float dt, bool moving, float actionRate = 0f)
    {
        if (!HasHunger) { Hunger = MaxHunger; return; }
        float rate = actionRate > 0f ? actionRate : moving ? HungerWalk : HungerIdle;
        Hunger = Mathf.Max(0f, Hunger - rate * dt);
        if (Hunger <= 0f)
        {
            Health = Mathf.Max(WorldRules.HurtFloor, Health - StarveHealthPerSec * dt);
            Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
            if (Ui.Hunger != null) Ui.Hunger.Flash();
        }
    }

    void FeedHunger(float amount)
    {
        if (!HasHunger) return;
        Hunger = Mathf.Min(MaxHunger, Hunger + amount);
        Ui.SetHunger(Hunger / MaxHunger, HasHunger);
        if (Ui.Hunger != null) Ui.Hunger.Flash();
    }

    /// <summary>b135: the fire has no fuel state at all; the probe asks this so the report can say it plainly.</summary>
    public bool CampfireArtHasNoFuel() => true;

    public void RefreshHud()
    {
        NormalizeItems();
        if(PlayerNode?.AxeView!=null)PlayerNode.AxeView.Visible=AxeEquipped&&State==GameState.Game;
        if(PlayerNode?.PickView!=null)PlayerNode.PickView.Visible=PickaxeEquipped&&State==GameState.Game;
        Ui.WoodLabel.Text = $"Wood: {Wood} / {WorldSettings.WoodNeed}";
        Ui.SetWoodCount(Wood);
        Ui.Quickbar.Refresh(this);Ui.BackpackRoot.Refresh();
        Ui.FlyBtn.Visible=State==GameState.Game&&Creative;Ui.DownBtn.Visible=State==GameState.Game&&Creative&&PlayerNode.Flying;Ui.FlyBtn.Text=PlayerNode.Flying?"FLY: ON":"FLY: OFF";Ui.JumpBtn.Text=PlayerNode.Flying?"UP":"JUMP";
        if (Wood != _lastWood) { _lastWood = Wood; Ui.BumpWood(); }
        Ui.CraftBtn.Modulate = (Wood >= CraftCost) ? Colors.White : new Color(1, 1, 1, 0.35f);
    }

    private bool _rebasing;
    public int RebaseCount;
    public double LastRebaseX, LastRebaseZ;

    /// <summary>Generator 7 floating origin: once the player is more than Trigger metres from local 0 the
    /// whole world shifts by a multiple of Step, so scene coordinates stay small and precise forever.</summary>
    private void TryRebase()
    {
        if (!WorldOrigin.Active) return;
        float px = PlayerNode.X, pz = PlayerNode.Z;
        if (System.Math.Abs(px) < WorldOrigin.Trigger && System.Math.Abs(pz) < WorldOrigin.Trigger) return;
        double sx = System.Math.Round(px / (double)WorldOrigin.Step) * WorldOrigin.Step;
        double sz = System.Math.Round(pz / (double)WorldOrigin.Step) * WorldOrigin.Step;
        if (sx == 0 && sz == 0) return;
        Rebase(sx, sz);
    }

    /// <summary>Shift the origin by (sx,sz) metres. Scene nodes move by -S; logical content does not move.</summary>
    public void Rebase(double sx, double sz)
    {
        _rebasing = true;
        try
        {
            WorldOrigin.Set(WorldOrigin.X + sx, WorldOrigin.Z + sz);
            PlayerNode.Position -= new Vector3((float)sx, 0f, (float)sz);
            World.Chunks.RebaseShift(sx, sz);
            World.Vegetation.ShiftStatic(sx, sz);
            Pickups?.Rebase();
            Structs?.Rebase();
            Build?.Rebase((int)System.Math.Round(sx / BuildSystem.Cell), (int)System.Math.Round(sz / BuildSystem.Cell));
            foreach (var f in Campfires)
                if (f != null && GodotObject.IsInstanceValid(f))
                    f.Position -= new Vector3((float)sx, 0f, (float)sz);
            RebaseCount++; LastRebaseX = sx; LastRebaseZ = sz;
        }
        finally { _rebasing = false; }
    }

    // ---------------- save/load ----------------
    bool IsStandingOnFord() => StructureField.Enabled && PlayerNode.Grounded && Structs != null
        && Structs.FordSurface(PlayerNode.X, PlayerNode.Z, out float ford)
        && Mathf.Abs(PlayerNode.Position.Y - WorldSettings.EyeHeight - ford) < 0.12f;

    public WorldSaveManager.SaveData CollectSave()
    {
        var d = new WorldSaveManager.SaveData
        {
            x = PlayerNode.X, z = PlayerNode.Z,
            originX = WorldOrigin.Active ? (double?)WorldOrigin.X : null, originZ = WorldOrigin.Active ? (double?)WorldOrigin.Z : null,
            yaw = PlayerNode.Yaw, pitch = PlayerNode.Pitch,
            wood = Wood, won = Won,gameMinutes=(int)GameMinutes,packedCampfires=PackedCampfires,axe=HasAxe?true:null,pickaxe=HasPickaxe?true:null,stone=Stone>0?Stone:null,stick=Stick>0?Stick:null,apples=Apples>0?Apples:null,fireDye=FireDye>0?FireDye:null,stews=Stews>0?Stews:null,cookedMeats=CookedMeats>0?CookedMeats:null,flowers=Flowers>0?Flowers:null,mushrooms=Mushrooms>0?Mushrooms:null,health=HasHealth&&Health<WorldRules.MaxHealth?(int)Health:null,hunger=HasHunger&&Hunger<MaxHunger-0.01f?Hunger:null,structures=Build!=null&&Build.Count>0?Build.Serialize():null,picked=Pickups!=null&&Pickups.Picked.Count>0?new List<string>(Pickups.Picked):null,openedCrates=Structs!=null&&Structs.OpenedCount>0?Structs.OpenedList():null,hotbarItems=(string[])HotbarItems.Clone(),inventoryItems=(string[])InventoryItems.Clone(),selectedSlot=SelectedSlot,y=(Creative&&PlayerNode.Flying)||IsStandingOnFord()?PlayerNode.Position.Y:null,flying=Creative&&PlayerNode.Flying,
        };
        d.fires = new List<WorldSaveManager.FirePos>();
        foreach (var f in Campfires)
            if (f != null && GodotObject.IsInstanceValid(f))
                d.fires.Add(new WorldSaveManager.FirePos { x = f.Position.X, z = f.Position.Z });
        if (d.fires.Count > 0) d.fire = d.fires[0];   // older builds read the single fire
        foreach (var tr in World.Vegetation.Trees)
        {
            if (tr.Hp <= 0) { d.chopped.Add(tr.Id); d.choppedAt[tr.Id.ToString()] = tr.FelledAtMs; }
            else if (tr.Hp < ResourceGenerator.MaxHp) d.hurt[tr.Id.ToString()] = tr.Hp;
        }
        d.orchardApplesPicked = Structs?.OrchardSave();
        var car = GetNodeOrNull<CityCar>("CityCar");
        if (car != null) { d.carX = car.CarX; d.carZ = car.CarZ; d.carYaw = car.CarYaw; }
        if (World.Chunks != null)
            World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar").WriteResourceSave(d);
        return d;
    }

    public bool SaveGame()
    {
        var d = CollectSave();
        bool ok = WorldSaveManager.Save(d, CurrentSavePath);
        if (ok) { _world.played = d.t; WorldStore.SaveIndex(_worldIdx); }
        return ok;
    }

    /// <summary>The PLAY button lists the saved worlds plus NEW WORLD. Picking another world reloads the scene with its seed.</summary>
    public void PopulateWorldsForProbe() => PopulateWorlds();

    private void PopulateWorlds()
    {
        foreach (var c in Ui.WorldsList.GetChildren()){Ui.WorldsList.RemoveChild(c);c.QueueFree();}
        foreach (var w in _worldIdx.worlds)
        {
            var info=WorldSaveManager.SaveInfoText(WorldStore.WorldPath(w.id)).Replace("Last save ","Last save: ");
            var card=new WorldCard(w,w.id==_world.id,WorldPreview.Load(w),info);
            string id=w.id;
            card.Pressed+=()=>PlayWorld(id);
            card.EditButton.Pressed+=()=>OpenWorldSetup(w);
            card.DeleteButton.Pressed+=()=>AskDeleteWorld(id);
            card.DetailsButton.Pressed+=()=>{Ui.WorldDetails.DialogText=$"{w.name}\nSeed: {w.seed}\n{info}\n\nSaved on this device. No data is changed here.";Ui.WorldDetails.PopupCentered(new Vector2I(420,210));};
            Ui.WorldsList.AddChild(card);
            if(!WorldPreview.HasPreview(w)) AddChild(new WorldPreviewRenderer{World=w,Target=card.PreviewImage});
            // list-bottom-spacer: keep the last card clear of the fixed BACK / NEW WORLD row.
            Ui.WorldsList.AddChild(new Control{Name="BottomSpacer",CustomMinimumSize=new Vector2(0,18),MouseFilter=Control.MouseFilterEnum.Ignore});
        }
    }
    private string _renameWorldId;
    private WorldStore.WorldEntry _editingWorld;
    public void OpenWorldSetup(WorldStore.WorldEntry world)
    {
        _editingWorld=world;Ui.WorldSetup.Open(world??new WorldStore.WorldEntry{name="World "+(_worldIdx.worlds.Count+1)},world==null);
    }
    private ConfirmationDialog _deleteDlg;
    private string _deleteId;

    /// <summary>Two steps: the card button asks, and the safe answer has the focus.</summary>
    public void AskDeleteWorld(string id)
    {
        var w = _worldIdx.worlds.Find(x => x.id == id);
        if (w == null) return;
        _deleteId = id;
        if (_deleteDlg == null)
        {
            _deleteDlg = new ConfirmationDialog { Title = "Delete world", OkButtonText = "DELETE", CancelButtonText = "KEEP", DialogAutowrap = true };
            Ui.WorldsRoot.AddChild(_deleteDlg);
            _deleteDlg.Confirmed += ConfirmDeleteWorld;
        }
        _deleteDlg.DialogText = $"Delete \"{w.name}\" (seed {w.seed})?\n\nIts saved progress is erased and this cannot be undone. Your other worlds are not touched.";
        _deleteDlg.PopupCentered(new Vector2I(560, 250));
        _deleteDlg.GetCancelButton().CallDeferred(Control.MethodName.GrabFocus);
    }

    public void ConfirmDeleteWorld()
    {
        string id = _deleteId; _deleteId = null;
        if (string.IsNullOrEmpty(id)) return;
        bool wasCurrent = id == _world.id;
        if (!WorldStore.DeleteWorld(_worldIdx, id)) { Ui.Say("Could not delete that world."); return; }
        if (wasCurrent)
        {
            _worldIdx.pendingPlay = true; WorldStore.SaveIndex(_worldIdx);
            GetTree().ReloadCurrentScene(); return;
        }
        PopulateWorlds();
        Ui.Say("World deleted.");
    }

    public void DuplicateWorld()
    {
        if(_editingWorld==null)return;
        try{var copy=WorldStore.DuplicateSaved(_worldIdx,_editingWorld);Ui.WorldSetup.Hide();PopulateWorlds();Ui.Say("Created "+copy.name+" from saved progress");}
        catch(System.InvalidOperationException e){Ui.WorldSetup.Error.Text=e.Message;}
    }
    public void SaveWorldSetup()
    {
        var u=Ui.WorldSetup;string name=u.WorldName.Text.Trim();if(name.Length==0){u.Error.Text="Enter a world name.";return;}
        int? seed=null;if(_editingWorld==null&&!string.IsNullOrWhiteSpace(u.Seed.Text)){if(!int.TryParse(u.Seed.Text.Trim(),out int n)){u.Error.Text="Seed must be a whole number from -2147483648 to 2147483647.";return;}seed=n;}
        string mode=u.Mode.Selected==1?"creative":"survival",difficulty=u.Difficulty.Selected==0?"easy":u.Difficulty.Selected==2?"hard":"normal";
        if(_editingWorld==null)
        {
            if(_worldActionPending)return;_worldActionPending=true;
            string prior=_worldIdx.current;WorldStore.WorldEntry created=null;
            try{created=WorldStore.CreateNew(_worldIdx,seed,name,mode,difficulty,u.Regrowth.ButtonPressed,u.Clock.ButtonPressed,u.Coordinates.ButtonPressed);}
            catch(System.InvalidOperationException){_worldActionPending=false;u.Error.Text="No safe start found. Try a different seed.";return;}
            _worldIdx.pendingPlay=true;
            if(!WorldStore.SaveIndex(_worldIdx)){_worldIdx.worlds.Remove(created);_worldIdx.current=prior;_worldIdx.pendingPlay=false;_worldActionPending=false;u.Error.Text="Could not save on this device.";return;}
            GetTree().ReloadCurrentScene();return;
        }
        var w=_editingWorld;var old=(w.name,w.mode,w.difficulty,w.treeRegrowth,w.clockRunning,w.showCoordinates);
        w.name=name;w.mode=mode;w.difficulty=difficulty;w.treeRegrowth=u.Regrowth.ButtonPressed;w.clockRunning=u.Clock.ButtonPressed;w.showCoordinates=u.Coordinates.ButtonPressed;
        if(!WorldStore.SaveIndex(_worldIdx)){(w.name,w.mode,w.difficulty,w.treeRegrowth,w.clockRunning,w.showCoordinates)=old;u.Error.Text="Could not save changes.";return;}
        if(w==_world){if(!Creative){PlayerNode.Flying=false;PlayerNode.VelY=0;}RefreshHud();}
        u.Hide();PopulateWorlds();
    }

    private WorldSaveManager.SaveData _loadedSave;
    private bool _worldActionPending;
    private bool _mouseLook;

    private void PlayWorld(string id)
    {
        if (id == _world.id) { Ui.WorldsRoot.Visible = false; SetState(GameState.Game); return; }
        if (_worldActionPending) return;
        _worldActionPending = true;
        _worldIdx.current = id; _worldIdx.pendingPlay = true;
        WorldStore.SaveIndex(_worldIdx);
        GetTree().ReloadCurrentScene();
    }

    /// <summary>Probes that teleport never trigger the spawn landing, so they drop the loading cover themselves.</summary>
    public void DropSpawnCover()
    {
        if (_spawnCover == null) return;
        _spawnCover.Visible = false;
        _spawnCover.QueueFree();
        _spawnCover = null;
        WaitingForSpawnTerrain = false;
    }

    public void ApplySave(WorldSaveManager.SaveData d, bool silent = false)
    {
        if (d == null) return;
        if (World.Chunks != null)
            World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar").ReadResourceSave(d);
        foreach (var tr in World.Vegetation.Trees)
        {
            if (d.chopped.Contains(tr.Id))
            {
                tr.Hp = 0; if (!tr.ImportedVisual) tr.Visible = false;
                // legacy saves have no felling time: the regrow timer starts at load
                tr.FelledAtMs = d.choppedAt.TryGetValue(tr.Id.ToString(), out long fa) && fa > 0
                    ? fa : System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
            else if (d.hurt.TryGetValue(tr.Id.ToString(), out int hp)) tr.Hp = hp;
        }
        // on an imported map the ground is the map, not the procedural field: standing him on the procedural
        // height put him 7 m under his own city the moment a save was loaded
        float gy = MapImport.Active ? MapImport.HeightAt(d.x, d.z) : TerrainNoise.HeightAtFar(d.x, d.z);
        PlayerNode.Position = new Vector3(d.x, gy + WorldSettings.EyeHeight, d.z);
        if(Creative&&d.flying&&d.y.HasValue&&float.IsFinite(d.y.Value)){PlayerNode.Flying=true;PlayerNode.Grounded=false;PlayerNode.Position=new Vector3(d.x,Mathf.Clamp(d.y.Value,PlayerNode.Position.Y,2200),d.z);}
        PlayerNode.Yaw = d.yaw;
        PlayerNode.Pitch = d.pitch;
        Wood = d.wood;HasAxe=d.axe==true;HasPickaxe=d.pickaxe==true;Stone=Mathf.Max(0,d.stone??0);Stick=Mathf.Max(0,d.stick??0);Apples=Mathf.Max(0,d.apples??0);Flowers=Mathf.Max(0,d.flowers??0);Mushrooms=Mathf.Max(0,d.mushrooms??0);Stews=Mathf.Max(0,d.stews??0);CookedMeats=Mathf.Max(0,d.cookedMeats??0);Health=d.health.HasValue?Mathf.Clamp(d.health.Value,1,WorldRules.MaxHealth):WorldRules.MaxHealth;Hunger=d.hunger.HasValue?Mathf.Clamp(d.hunger.Value,0f,MaxHunger):MaxHunger;Pickups?.Reset(d.picked);Build?.Reset(d.structures);Structs?.Reset(d.openedCrates); Structs?.LoadOrchardSave(d.orchardApplesPicked);
        if (StructureField.Enabled && !d.flying && d.y.HasValue && float.IsFinite(d.y.Value))
        {
            // The same optional Y used by creative flight stores a standing ford position.
            // Build only nearby eligible spans synchronously, and trust Y only when it matches the deck.
            Structs.WarmFordPosition(d.x, d.z);
            if (Structs.FordSurface(d.x, d.z, out float deck) && Mathf.Abs(d.y.Value - deck - WorldSettings.EyeHeight) < 0.12f)
                PlayerNode.Position = new Vector3(d.x, deck + WorldSettings.EyeHeight, d.z);
        }
        if (d.gameMinutes.HasValue && d.gameMinutes.Value >= 0) GameMinutes = d.gameMinutes.Value;
        PackedCampfires=Mathf.Clamp(d.packedCampfires,0,MaxPackedCampfires);SelectedSlot=Mathf.Clamp(d.selectedSlot,0,8);
        InventoryItems=new string[33];
        if(d.inventoryItems!=null)for(int i=0;i<Mathf.Min(33,d.inventoryItems.Length);i++)InventoryItems[i]=IsItemId(d.inventoryItems[i])?d.inventoryItems[i]:null;
        HotbarItems=new[]{"","","","","","","","",""};
        if(d.hotbarItems!=null)for(int i=0;i<Mathf.Min(9,d.hotbarItems.Length);i++)HotbarItems[i]=IsItemId(d.hotbarItems[i])?d.hotbarItems[i]:"";
        Won = d.won;
        NormalizeItems();
        // b136: worlds saved before this build carry one fire, newer ones carry a list.
        foreach (var f in Campfires) if (f != null && GodotObject.IsInstanceValid(f)) f.QueueFree();
        Campfires.Clear();
        if (d.fires != null && d.fires.Count > 0) { foreach (var f in d.fires) PlaceCampfire(f.x, f.z, false); }
        else if (d.fire != null) PlaceCampfire(d.fire.x, d.fire.z, false);
        FireDye = Mathf.Max(0, d.fireDye ?? 0); ApplyFireDye();
        var carNode = GetNodeOrNull<CityCar>("CityCar");
        if (carNode != null && d.carX.HasValue && d.carZ.HasValue)
            carNode.Restore(d.carX.Value, d.carZ.Value, d.carYaw ?? CityCar.StartYawDeg);
        RefreshHud();
        if (!silent) Ui.Say("Saved game loaded");
    }

    // ---------------- input ----------------
    public override void _UnhandledInput(InputEvent e)
    {
        if (State != GameState.Game || Ui.PauseRoot.Visible || Ui.SettingsRoot.Visible || Ui.GameExitDlg.Visible || Ui.BackpackRoot.Visible) return;
        if (e is InputEventScreenTouch touch)
        {
            if (touch.Pressed)
            {
                var vs = GetViewport().GetVisibleRect().Size;
                // floating joystick starts only inside the marked region: left third, lower half of the screen
                bool inStickZone = touch.Position.X <= vs.X * StickZoneRight && touch.Position.Y >= vs.Y * StickZoneTop;
                if (inStickZone && _moveId < 0)
                {
                    _moveId = touch.Index;
                    _moveOrigin = touch.Position;
                    Ui.MoveStick(touch.Position, Vector2.Zero);
                }
                else if (_lookId < 0)
                {
                    _lookId = touch.Index;
                    _lookLast = touch.Position;
                }
            }
            else
            {
                if (touch.Index == _moveId)
                {
                    _moveId = -1;
                    PlayerNode.MoveX = 0; PlayerNode.MoveY = 0;
                    Ui.ResetStick();
                }
                else if (touch.Index == _lookId) _lookId = -1;
            }
        }
        else if (e is InputEventScreenDrag drag)
        {
            if (drag.Index == _moveId)
            {
                Vector2 d = drag.Position - _moveOrigin;
                float max = 46f;
                if (d.Length() > max) d = d.Normalized() * max;
                Ui.MoveStick(_moveOrigin, d);
                PlayerNode.MoveX = d.X / max;
                PlayerNode.MoveY = d.Y / max;
            }
            else if (drag.Index == _lookId)
            {
                PlayerNode.Look(drag.Relative.X, drag.Relative.Y);
            }
        }
        else if (e is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            var vs = GetViewport().GetVisibleRect().Size;
            bool inStickZone = mb.Position.X <= vs.X * StickZoneRight && mb.Position.Y >= vs.Y * StickZoneTop;
            _mouseLook = mb.Pressed && !inStickZone;
        }
        else if (e is InputEventMouseMotion motion && _mouseLook && Input.IsMouseButtonPressed(MouseButton.Left))
        {
            PlayerNode.Look(motion.Relative.X, motion.Relative.Y);
        }
        else if (e is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.E) Chop();
            else if (key.Keycode == Key.C) Craft();
            else if (key.Keycode == Key.Escape) OpenPause();
        }
    }

    public override void _ExitTree()
    {
        // Release static texture caches so they do not leak at exit.
        TerrainGenerator.ReleaseDetailTexture();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest)
        {
            if (Ui.GameExitDlg.Visible) Ui.GameExitDlg.Visible = false;
            else if (Ui.BackpackRoot.Visible) Ui.BackpackRoot.Visible = false;
            else if (Ui.ExitDlg.Visible) Ui.ExitDlg.Visible = false;
            else if (Ui.WorldSetup.Visible) Ui.WorldSetup.Hide();
            else if (Ui.WorldRename.Visible) Ui.WorldRename.Hide();
            else if (Ui.WorldDetails.Visible) Ui.WorldDetails.Hide();
            else if (Ui.WorldsRoot.Visible) {Ui.WorldsRoot.Visible = false;Ui.MenuRoot.Visible=true;}
            else if (Ui.SettingsRoot.Visible) CloseSettings();
            else if (Ui.PauseRoot.Visible) Ui.PauseRoot.Visible = false;
            else if (State == GameState.Game) OpenPause();
            else Ui.ExitDlg.Visible = true;
        }
        else if (what == NotificationApplicationFocusOut)
        {
            // Mobile robustness: losing focus (home button, call) opens the
            // pause overlay so the game does not run unattended.
            if (State == GameState.Game && !Ui.SettingsRoot.Visible && !Ui.GameExitDlg.Visible
                && !Ui.PauseRoot.Visible)
                OpenPause();
        }
    }

    public override void _Process(double delta)
    {
        if(WaitingForSpawnTerrain)
        {
            var stream=World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
            if(stream.Settled&&stream.HasCompleteCoverage(new Vector2(PlayerNode.X,PlayerNode.Z))){WaitingForSpawnTerrain=false;_spawnCover?.QueueFree();_spawnCover=null;}
        }
        UpdateWaterView();
        _elapsed += delta;
        if (State == GameState.Game && !_rebasing) TryRebase();
        if (State == GameState.Menu)
        {
            float t = (float)_elapsed;
            float sway = Mathf.Sin(t * 0.045f) * 0.10f - 0.04f;
            float bob = Mathf.Sin(t * 0.11f) * 0.7f;
            _menuCam.Position = new Vector3(2 + Mathf.Sin(sway) * 7, 20 + bob, 40 + (Mathf.Cos(sway) - 1) * 7);
            _menuCam.LookAt(new Vector3(75 + Mathf.Sin(t * 0.06f) * 5, 12 + Mathf.Sin(t * 0.083f) * 2, -92), Vector3.Up);
        }
        // tree shake: springy lean away from the hit with decaying wobble (follow-through)
        for (int i = _shaking.Count - 1; i >= 0; i--)
        {
            var (tr, start, until, dir) = _shaking[i];
            if (_elapsed >= until || !GodotObject.IsInstanceValid(tr))
            {
                if (GodotObject.IsInstanceValid(tr)) tr.Basis = Basis.Identity;
                _shaking.RemoveAt(i);
                continue;
            }
            float k = (float)((_elapsed - start) / (until - start));
            float ang = Anim.Wobble(k, 2.5f) * 0.12f * dir.Length();
            var axis = new Vector3(dir.Y, 0, -dir.X);
            tr.Basis = axis.LengthSquared() > 0.000001f ? new Basis(axis.Normalized(), ang) : Basis.Identity;
        }
        // felled-tree regrowth, checked once a second
        _regrowScan += delta;
        if (_regrowScan >= 1.0) { _regrowScan = 0; TickRegrow(); }
        // flame flicker
        // his Burn animation moves the flames; the firelight keeps its own flicker
        if (Campfires.Count > 0)
        {
            float t = (float)_elapsed;
            foreach (var f in Campfires)
            {
                if (f == null || !GodotObject.IsInstanceValid(f)) continue;
                if (f.GetNodeOrNull<OmniLight3D>("FireLight") is { } light)
                    light.LightEnergy = 1.4f + Mathf.Sin(t * 21) * 0.35f;
            }
        }
        // sun follows player
        if (State == GameState.Game)
        {
            // game clock: starts Day 1, 06:30 AM; 1 real second = 2 game minutes; stops while paused. It is a display only, the sky does not change with it.
            if (_world.clockRunning && !Ui.PauseRoot.Visible && !Ui.SettingsRoot.Visible && !Ui.BackpackRoot.Visible && !Ui.GameExitDlg.Visible)
                GameMinutes += delta * 2.0;
            int gm = (int)GameMinutes;
            Ui.SetClock(1 + gm / 1440, gm % 1440);
            UpdateSky(gm % 1440);
            Ui.CoordinatesLabel.Visible=_world.showCoordinates;Ui.CoordinatesLabel.Text=$"XYZ {PlayerNode.X:0.0}, {PlayerNode.Position.Y:0.0}, {PlayerNode.Z:0.0}";
            Sun.Position = new Vector3(PlayerNode.X, 0, PlayerNode.Z);
            // crosshair reacts to what the player is doing
            var rt = Ui.Reticle;
            Pickups?.Tick(PlayerNode.Position,delta);
            Structs?.Tick(PlayerNode.Position,delta);
            var aimedPick = Pickups?.Aimed(PlayerNode.Cam);
            if (_strikeDue >= 0 && Time.GetTicksMsec() / 1000.0 >= _strikeDue) { _strikeDue = -1; Strike(); }
            var aimedRock = Pickups?.AimedBoulder(PlayerNode.Cam, StrikeReach);
            var aimedPlant = Streamer?.NearestPlant(PlayerNode.Cam, StrikeReach);
            rt.Target = aimedPlant != null || aimedPick != null || aimedRock != null || PlayerNode.NearestTreeInView(World.Vegetation.Trees, StrikeReach) != null;
            var aimedDoor = aimedPick == null ? Build?.AimedDoor(PlayerNode.Cam, 3.0f) : null;
            if (aimedDoor != null) rt.Target = true;
            var aimedAnimal = NearestAnimalInView(StrikeReach);
            if (aimedAnimal != null) rt.Target = true;
            var aimedTree = PlayerNode.NearestTreeInView(World.Vegetation.Trees, StrikeReach);
            var orchardTarget = Structs?.AimedOrchard(PlayerNode.Cam, StrikeReach);
            if (orchardTarget?.Left > 0) rt.Target = true;
            bool aimedFruit = orchardTarget?.Left > 0 || (aimedTree != null && aimedTree.Registry && aimedTree.ApplesLeft > 0);
            Ui.ChopBtn.Text = orchardTarget != null ? (orchardTarget.Left > 0 ? "PICK" : "EMPTY") : (AppleSelected || StewSelected || MeatSelected || CookedSelected) ? "EAT" : (NearCampfire && Meats >= 1 && Mushrooms >= 1) ? "STEW" : (NearCampfire && Meats >= 1) ? "COOK" : (NearCampfire && Flowers >= 3) ? "DYE" : aimedPlant != null ? "PICK" : aimedPick != null ? "TAKE" : aimedDoor != null ? (aimedDoor.Open ? "CLOSE" : "OPEN") : aimedRock != null ? "MINE" : aimedAnimal != null ? "HIT" : aimedFruit ? "PICK" : "CHOP";
            if (HasHealth && Health < WorldRules.MaxHealth && !Ui.BackpackRoot.Visible && Hunger > 0f) { Health = Mathf.Min(WorldRules.MaxHealth, Health + (float)delta * 0.4f); }
            double nowS = Time.GetTicksMsec() / 1000.0;
            if (CookReadyAt > 0 && nowS >= CookReadyAt) FinishCooking();
            float actRate = nowS < _huntUntil ? HungerHunt : nowS < _actionUntil ? HungerChop : 0f;
            TickHunger((float)delta, PlayerNode.Speed > 0.4f, actRate);
            Ui.SetHunger(Hunger / MaxHunger, HasHunger && State == GameState.Game);
            Ui.SetHealth(Health / WorldRules.MaxHealth, HasHealth);
            rt.MoveSpread = PlayerNode.Speed * 1.1f + (PlayerNode.Grounded ? 0f : 9f);
            // splash when the player wades into the sea
            float splashLevel = WorldSettings.WaterY;
            bool wet = WorldSeedManager.GeneratorVersion >= 10
                ? !PlayerNode.Flying && PlayerNode.WaterAt(PlayerNode.X,PlayerNode.Z,PlayerNode.Position.Y,out splashLevel,out _)
                    && PlayerNode.Position.Y-WorldSettings.EyeHeight < splashLevel-0.08f
                : TerrainNoise.HeightAtFar(PlayerNode.X, PlayerNode.Z) < WorldSettings.WaterY;
            if (wet && !_wasInWater)
            {
                var sp = new Vector3(PlayerNode.X, splashLevel, PlayerNode.Z);
                Fx.Burst(this, sp, new Color("cfe8f5"), 16, 3.5f, 0.08f, 0.7f, Vector3.Up, 60f);
                Fx.Ripple(this, sp, 1.6f);
            }
            _wasInWater = wet;
        }
    }
}
