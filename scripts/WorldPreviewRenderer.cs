using Godot;
namespace OpenWorldSeries;
/// <summary>Render a real seeded world preview once, without touching its save.</summary>
public partial class WorldPreviewRenderer : Node
{
 public WorldStore.WorldEntry World;
 public TextureRect Target;
 private static bool _busy;
 private static int _active;
 public static bool IsBusy=>_busy||_active>0;
 private SubViewport _view;
 private int _frame;
 public override void _Process(double delta)
 {
  if(_view==null&&World.generator>=3)
  {
   // A top-down biome map around the persisted start, not an unrelated origin render.
   if(WorldPreview.Load(World) is ImageTexture map){using var im=map.GetImage();im.SavePng(WorldPreview.PathFor(World.id));if(GodotObject.IsInstanceValid(Target))Target.Texture=map;}
   QueueFree();SetProcess(false);return;
  }
  if(_view==null)
  {
   if(_busy)return;_busy=true;
   _active++;
   _view=new SubViewport{Size=new Vector2I(320,180),OwnWorld3D=true,RenderTargetUpdateMode=SubViewport.UpdateMode.Always};AddChild(_view);
   int old=WorldSeedManager.Current,oldVersion=WorldSeedManager.GeneratorVersion;WorldSeedManager.SetWorld(World.seed,World.generator);
   var scene=new WorldGenerator();_view.AddChild(scene);
   scene.Vegetation.SetProcess(false);scene.Vegetation.SwayEnabled=false;
   var stream=scene.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");stream.SetProcess(false);
   WorldSeedManager.SetWorld(old,oldVersion);
   var env=new Godot.Environment{BackgroundMode=Godot.Environment.BGMode.Color,BackgroundColor=new Color("48a5df"),AmbientLightSource=Godot.Environment.AmbientSource.Color,AmbientLightColor=Colors.White,AmbientLightEnergy=.7f};_view.AddChild(new WorldEnvironment{Environment=env});
   _view.AddChild(new DirectionalLight3D{RotationDegrees=new Vector3(-50,-35,0),LightEnergy=1.2f,ShadowEnabled=true});
   // V2 mountains can exceed the old25m preview camera. Frame above sampled landscape.
   int savedSeed=WorldSeedManager.Current,savedVersion=WorldSeedManager.GeneratorVersion;WorldSeedManager.SetWorld(World.seed,World.generator);
   float top=0;for(int z=-80;z<=100;z+=12)for(int x=-80;x<=100;x+=12)top=Mathf.Max(top,TerrainNoise.HeightAt(x,z));
   WorldSeedManager.SetWorld(savedSeed,savedVersion);
   var cam=new Camera3D{Position=World.generator>=2?new Vector3(95,top+50,115):new Vector3(40,25,65),Current=true,Fov=65};_view.AddChild(cam);cam.LookAt(World.generator>=2?new Vector3(10,top*.4f,0):new Vector3(15,5,0));_frame=0;return;
  }
  if(++_frame<4)return;
  using var image=_view.GetTexture().GetImage();image.SavePng(WorldPreview.PathFor(World.id));
  if(GodotObject.IsInstanceValid(Target))Target.Texture=ImageTexture.CreateFromImage(image);
  QueueFree();SetProcess(false);
 }
 public override void _ExitTree(){if(_view!=null){_busy=false;_active--;}}
}
