using Godot;
using System;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Inline choices avoid modal PopupMenu touch capture. Same saved indices as before.</summary>
public partial class InlineChoice:HBoxContainer
{
 private readonly List<Button> _buttons=new();public IReadOnlyList<Button> Choices=>_buttons;
 public int Selected{get;private set;}public event Action<long> ItemSelected;
 private bool _disabled;
 public bool Disabled{get=>_disabled;set{_disabled=value;foreach(var b in _buttons)b.Disabled=value;}}
 public void AddItem(string text)
 {
  int index=_buttons.Count;var b=new Button{Text=text,ToggleMode=true,SizeFlagsHorizontal=SizeFlags.ExpandFill,CustomMinimumSize=new Vector2(0,52)};
  b.AddThemeFontSizeOverride("font_size",21);
  foreach(var state in new[]{"normal","hover","focus"})b.AddThemeStyleboxOverride(state,GameUI.BtnStyle(new Color("15506b"),12,2,new Color("39a5bd")));
  b.AddThemeStyleboxOverride("pressed",GameUI.BtnStyle(new Color("087d2b"),12,3,new Color("a4ef7c")));
  b.Pressed+=()=>{Select(index);ItemSelected?.Invoke(index);};_buttons.Add(b);AddChild(b);Select(Selected);
 }
 public void Select(int index){Selected=Math.Clamp(index,0,Math.Max(0,_buttons.Count-1));for(int i=0;i<_buttons.Count;i++)_buttons[i].SetPressedNoSignal(i==Selected);}
}
