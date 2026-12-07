using Godot;
namespace OpenWorldSeries;
public static class SettingsSliderArt
{
 public static Texture2D Thumb(){var image=Image.CreateEmpty(36,36,false,Image.Format.Rgba8);image.Fill(Colors.Transparent);for(int y=0;y<36;y++)for(int x=0;x<36;x++){float d=new Vector2(x-17.5f,y-17.5f).Length();if(d<17)image.SetPixel(x,y,d<11.5f?new Color("f6fff1"):d<14?new Color("77ec16"):new Color("1e5f27"));}return ImageTexture.CreateFromImage(image);}
}
