using Godot;
namespace OpenWorldSeries;
public static class WorldPreview
{
 public static bool HasPreview(WorldStore.WorldEntry w)=>FileAccess.FileExists(PathFor(w.id));
 public static string PathFor(string id)=>WorldStore.WorldsDir+"/"+id+"-preview.png";
 public static Texture2D Load(WorldStore.WorldEntry w)
 {
  if(FileAccess.FileExists(PathFor(w.id))){using var im=Image.LoadFromFile(PathFor(w.id));if(im!=null)return ImageTexture.CreateFromImage(im);}
  // A deterministic height-map preview of this seed, not a borrowed screenshot.
  int old=WorldSeedManager.Current,oldVersion=WorldSeedManager.GeneratorVersion;WorldSeedManager.SetWorld(w.seed,w.generator);
  using var image=Image.CreateEmpty(240,132,false,Image.Format.Rgb8);
  for(int z=0;z<132;z++)for(int x=0;x<240;x++)
  {
   float wx=(w.spawnVersion>0?w.spawnX:0)+(x-120)*3,wz=(w.spawnVersion>0?w.spawnZ:0)+(z-66)*3,h=TerrainNoise.HeightAtFar(wx,wz);
   var color=h<WorldSettings.WaterY?new Color("1679aa"):w.generator>=3?BiomeGenerator.GroundColor(BiomeGenerator.BiomeAt(wx,wz,h,.2f)):new Color("78b548").Lerp(new Color("d8cf8c"),Mathf.Clamp((h-7)/8,0,1));
   float shade=Mathf.Clamp(.8f+(TerrainNoise.HeightAtFar(wx-2,wz-2)-h)*.15f,.5f,1.2f);image.SetPixel(x,z,color*shade);
  }
  WorldSeedManager.SetWorld(old,oldVersion);return ImageTexture.CreateFromImage(image);
 }
}
