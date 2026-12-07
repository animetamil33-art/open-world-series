using Godot;
namespace OpenWorldSeries;
/// <summary>Gear's isolated real-time3D stage, renders only while shown.</summary>
public partial class ExplorerPreview:SubViewportContainer
{
 public bool Navy;public ExplorerModel Model;public SubViewport Stage;
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;Stretch=true;Stage=new SubViewport{Size=new Vector2I(360,456),OwnWorld3D=true,TransparentBg=false,GuiDisableInput=true,RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled};AddChild(Stage);var env=new WorldEnvironment{Environment=new Godot.Environment{BackgroundMode=Godot.Environment.BGMode.Color,BackgroundColor=new Color(Navy?"082b40":"d3e7ec"),AmbientLightSource=Godot.Environment.AmbientSource.Color,AmbientLightColor=Colors.White,AmbientLightEnergy=.65f,TonemapMode=Godot.Environment.ToneMapper.Filmic}};Stage.AddChild(env);var light=new DirectionalLight3D{RotationDegrees=new Vector3(-35,-35,0),LightEnergy=1.7f};Stage.AddChild(light);Model=new ExplorerModel{RotationDegrees=new Vector3(0,-18,0)};Stage.AddChild(Model);var floor=new MeshInstance3D{Mesh=new CylinderMesh{TopRadius=.58f,BottomRadius=.65f,Height=.08f,RadialSegments=48},Position=new Vector3(0,-.045f,0),MaterialOverride=new StandardMaterial3D{AlbedoColor=new Color(Navy?"124b5c":"9ebdc9"),Roughness=1}};Stage.AddChild(floor);var camera=new Camera3D{Position=new Vector3(0,1.04f,-3.15f),Fov=37,Current=true};Stage.AddChild(camera);camera.LookAt(new Vector3(0,.94f,0));}
 public override void _Process(double dt){Stage.RenderTargetUpdateMode=IsVisibleInTree()?SubViewport.UpdateMode.Always:SubViewport.UpdateMode.Disabled;}
}
