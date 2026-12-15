using Godot;

namespace OpenWorldSeries;

/// <summary>All UI built in code: menu, HUD, joystick, settings, pause, dialogs.</summary>
public partial class GameUI : CanvasLayer
{
    // HUD
    public Label WoodLabel;
    public Label CoordinatesLabel;
    public Label CrossLabel;
    public Label MsgLabel;
    public Panel StickBase, StickKnob;
    public Button ChopBtn, CraftBtn, GearBtn;
    public Button JumpBtn;
    public Button BackpackBtn;
    public Minimap Map;
    public Control ClockPanel, Hotbar;
    public Label DayLabel, TimeLabel;
    public InventoryPanel BackpackRoot;
    public InventoryBar Quickbar;
    public Button BackpackClose;
    private readonly System.Collections.Generic.List<Label> _woodCounts = new();
    public Crosshair Reticle;
    public HealthBar Health;
    public HungerBar Hunger;
    /// <summary>This build is a city game, not the survival game: the health and hunger bars, the CHOP button,
    /// the nine numbered slots and the wood counter have no place on screen.</summary>
    public bool SurvivalHidden;
    public void CityShell()
    {
        SurvivalHidden = true;
        if (ChopBtn != null) ChopBtn.Visible = false;
        if (CraftBtn != null) CraftBtn.Visible = false;
        if (Hotbar != null) Hotbar.Visible = false;
        if (Health != null) Health.Visible = false;
        if (Hunger != null) Hunger.Visible = false;
        if (WoodLabel != null) WoodLabel.Visible = false;
        if (CrossLabel != null) CrossLabel.Visible = false;
    }
    public void SetHealth(float fraction,bool show){if(Health==null)return;Health.Fraction=fraction;Health.Visible=!SurvivalHidden&&show&&Reticle!=null&&Reticle.Visible;}
    public void SetHunger(float fraction,bool show){if(Hunger==null)return;Hunger.Fraction=fraction;Hunger.Visible=!SurvivalHidden&&show&&Reticle!=null&&Reticle.Visible;}
    public void HurtFlash()=>Health?.Flash();
    // menu
    public Control MenuRoot, WorldsRoot;
    public VBoxContainer WorldsList;
    public Button WorldsNew, WorldsBack;
    public ConfirmationDialog WorldRename;
    public AcceptDialog WorldDetails;
    public LineEdit WorldName;
    private PanelContainer _worldPanel;
    public Button PlayBtn, SettingsBtn, ExitBtn;
    public Label VersionTag;
    public HomeParallax HomeArtwork;
    public WorldSetupPanel WorldSetup;
    public Button FlyBtn,DownBtn;
    // settings
    public Control SettingsRoot;
    public HSlider SensSlider;
    public Label SensVal;
    public Button InvertOff, InvertOn;
    public Button[] QualityBtns;
    public Button SettingsBack;
    // pause
    public Control PauseRoot;
    public Button PPlay, PSave, PSettings, PExit;
    public Label PauseStatus;
    // dialogs
    public Control ExitDlg, GameExitDlg;
    public Button ExitNo, ExitYes, GxCancel, GxMenu, GxQuit;
    public Label GxMsg;

    private double _msgUntil;

    public static StyleBoxFlat BtnStyle(Color bg, float radius = 22, int border = 0, Color? borderCol = null)
    {
        var s = new StyleBoxFlat { BgColor = bg };
        s.CornerRadiusTopLeft = s.CornerRadiusTopRight = s.CornerRadiusBottomLeft = s.CornerRadiusBottomRight = (int)radius;
        if (border > 0)
        {
            s.BorderColor = borderCol ?? Colors.White;
            s.BorderWidthTop = s.BorderWidthBottom = s.BorderWidthLeft = s.BorderWidthRight = border;
        }
        s.ContentMarginLeft = 18; s.ContentMarginRight = 18; s.ContentMarginTop = 10; s.ContentMarginBottom = 10;
        return s;
    }

    private Button MakeBtn(string text, Color bg, int fontSize = 20, float radius = 22)
    {
        var b = new Button { Text = text };
        var n = BtnStyle(bg, radius);
        var h = BtnStyle(bg.Lightened(0.15f), radius);
        var p = BtnStyle(bg.Darkened(0.1f), radius);
        b.AddThemeStyleboxOverride("normal", n);
        b.AddThemeStyleboxOverride("hover", h);
        b.AddThemeStyleboxOverride("pressed", p);
        b.AddThemeStyleboxOverride("focus", n);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", Colors.White);
        return b;
    }

    private Panel Circle(Color col, int size, bool borderOnly = false, Color? fill = null)
    {
        var p = new Panel { CustomMinimumSize = new Vector2(size, size), Size = new Vector2(size, size) };
        p.MouseFilter = Control.MouseFilterEnum.Ignore;
        var s = new StyleBoxFlat { BgColor = borderOnly ? (fill ?? new Color(0, 0, 0, 0)) : col };
        s.CornerRadiusTopLeft = s.CornerRadiusTopRight = s.CornerRadiusBottomLeft = s.CornerRadiusBottomRight = size / 2;
        if (borderOnly)
        {
            s.BorderColor = col;
            s.BorderWidthTop = s.BorderWidthBottom = s.BorderWidthLeft = s.BorderWidthRight = 3;
        }
        p.AddThemeStyleboxOverride("panel", s);
        return p;
    }

    private Control FullscreenPanel(Color bg)
    {
        var c = new Control();
        c.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var r = new ColorRect { Color = bg };
        r.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        c.AddChild(r);
        c.Visible = false;
        AddChild(c);
        return c;
    }

    private CenterContainer Centered(Control parent, Control panel)
    {
        var cc = new CenterContainer();
        cc.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        cc.AddChild(panel);
        parent.AddChild(cc);
        return cc;
    }

    private PanelContainer PanelBox()
    {
        var p = new PanelContainer();
        var s = BtnStyle(new Color(0.06f, 0.13f, 0.2f, 0.92f), 18, 1, new Color(1, 1, 1, 0.14f));
        s.ContentMarginLeft = 34; s.ContentMarginRight = 34; s.ContentMarginTop = 26; s.ContentMarginBottom = 26;
        p.AddThemeStyleboxOverride("panel", s);
        return p;
    }

    public override void _Ready()
    {
        Layer = 10;
        BuildHud();
        BuildMenu();
        WorldSetup=new WorldSetupPanel();AddChild(WorldSetup);
        BuildSettings();
        BuildPause();
        BuildBackpack();
        BuildDialogs();
        ApplySafeArea();
    }

    // Keep corner UI (stick, buttons, labels) out of display notches and
    // rounded corners. No-op on devices whose safe area equals the window.
    private void ApplySafeArea()
    {
        var win = DisplayServer.WindowGetSize();
        var safe = DisplayServer.GetDisplaySafeArea();
        // probe-only simulated insets (window pixels): --owsinsets l,t,r,b
        var ua = OS.GetCmdlineUserArgs();
        int si = System.Array.IndexOf(ua, "--owsinsets");
        if (si >= 0 && si + 1 < ua.Length)
        {
            var q = ua[si + 1].Split(',');
            int sl = int.Parse(q[0]), st = int.Parse(q[1]), sr = int.Parse(q[2]), sb = int.Parse(q[3]);
            safe = new Rect2I(sl, st, win.X - sl - sr, win.Y - st - sb);
            GD.Print("OWSSAFE SIMULATED insets in use");
        }
        if (safe.Size.X <= 0 || safe == new Rect2I(Vector2I.Zero, win)) { GD.Print("OWSSAFE insets none"); return; }
        float scale = GetTree().Root.GetFinalTransform().Scale.X;
        if (scale <= 0f) scale = 1f;
        float il = safe.Position.X / scale, it = safe.Position.Y / scale;
        float ir = (win.X - safe.End.X) / scale, ib = (win.Y - safe.End.Y) / scale;
        GD.Print($"OWSSAFE insets l={il:0} t={it:0} r={ir:0} b={ib:0}");
        _hud.OffsetLeft = il; _hud.OffsetTop = it; _hud.OffsetRight = -ir; _hud.OffsetBottom = -ib;
        // menu: the scrim stays full-bleed, only the content moves inward
        foreach (var c in _menuContent)
            c.Position += c == VersionTag ? new Vector2(il, -ib) : new Vector2(il, it);
    }

    private Control _hud;
    private readonly System.Collections.Generic.List<Control> _menuContent = new();

    private void BuildHud()
    {
        _hud = new Control();
        _hud.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _hud.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_hud);

        WoodLabel = new Label { Text = "Wood: 0 / 5", MouseFilter = Control.MouseFilterEnum.Ignore };
        WoodLabel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        WoodLabel.Position = new Vector2(-170, 12);
        WoodLabel.GrowHorizontal = Control.GrowDirection.Begin;
        WoodLabel.AddThemeFontSizeOverride("font_size", 22);
        WoodLabel.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.7f));
        WoodLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        WoodLabel.AddThemeConstantOverride("shadow_offset_y", 2);
        _hud.AddChild(WoodLabel);
        CoordinatesLabel=new Label{Position=new Vector2(22,130),MouseFilter=Control.MouseFilterEnum.Ignore};CoordinatesLabel.AddThemeFontSizeOverride("font_size",18);CoordinatesLabel.AddThemeColorOverride("font_shadow_color",Colors.Black);CoordinatesLabel.AddThemeConstantOverride("shadow_offset_x",2);CoordinatesLabel.AddThemeConstantOverride("shadow_offset_y",2);_hud.AddChild(CoordinatesLabel);

        CrossLabel = new Label { Text = "+", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        CrossLabel.SetAnchorsPreset(Control.LayoutPreset.Center);
        CrossLabel.Position = new Vector2(-12, -22);
        CrossLabel.AddThemeFontSizeOverride("font_size", 30);
        CrossLabel.Modulate = new Color(1, 1, 1, 0.8f);
        CrossLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hud.AddChild(CrossLabel);
        CrossLabel.Visible = false;   // replaced by the animated Crosshair below
        Reticle = new Crosshair { Name = "Reticle" };
        _hud.AddChild(Reticle);
        Health = new HealthBar { Name = "HealthBar", Visible = false };
        Hunger = new HungerBar { Name = "HungerBar", Visible = false };
        _hud.AddChild(Health);
        _hud.AddChild(Hunger);

        MsgLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        MsgLabel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        MsgLabel.Position = new Vector2(-300, -140);
        MsgLabel.Size = new Vector2(600, 40);
        MsgLabel.AddThemeFontSizeOverride("font_size", 20);
        MsgLabel.AddThemeColorOverride("font_color", Colors.White);
        MsgLabel.Modulate = new Color(1, 1, 1, 0);
        _hud.AddChild(MsgLabel);

        var hint = new Label { Name="ControlHint", Text = OS.HasFeature("mobile")||System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmobilehint")>=0 ? "Left thumb: move  /  drag right: look" : "WASD: move  /  drag: look  /  SPACE: jump", Modulate = new Color(1, 1, 1, 0.45f), MouseFilter = Control.MouseFilterEnum.Ignore };
        hint.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        hint.Position = new Vector2(-270, -26);
        hint.AddThemeFontSizeOverride("font_size", 14);
        _hud.AddChild(hint);

        StickBase = Circle(new Color(1, 1, 1, 0.55f), 132, borderOnly: true, fill: new Color(0.05f, 0.1f, 0.16f, 0.4f));
        StickBase.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        StickBase.Position = new Vector2(26, -166);
        StickKnob = Circle(new Color(1, 1, 1, 0.75f), 56);
        StickKnob.Position = new Vector2(38, 38);
        StickBase.AddChild(StickKnob);
        _hud.AddChild(StickBase);

        ChopBtn = MakeBtn("CHOP", new Color(0.14f, 0.28f, 0.42f, 0.6f), 18, 45);
        ChopBtn.CustomMinimumSize = new Vector2(90, 90);
        ChopBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        ChopBtn.Position = new Vector2(-114, -236);
        _hud.AddChild(ChopBtn);

        CraftBtn = MakeBtn("CRAFT", new Color(0.14f, 0.28f, 0.42f, 0.6f), 18, 45);
        CraftBtn.CustomMinimumSize = new Vector2(90, 90);
        CraftBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        CraftBtn.Position = new Vector2(-214, -124);
        _hud.AddChild(CraftBtn);

        JumpBtn = MakeBtn("JUMP", new Color(0.12f, 0.32f, 0.22f, 0.6f), 18, 45);
        JumpBtn.CustomMinimumSize = new Vector2(90, 90);
        JumpBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        JumpBtn.Position = new Vector2(-214, -236);
        _hud.AddChild(JumpBtn);

        FlyBtn=MakeBtn("FLY: OFF",new Color("15506b"),17);FlyBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);FlyBtn.Position=new Vector2(-330,-310);FlyBtn.Size=new Vector2(126,55);_hud.AddChild(FlyBtn);
        DownBtn=MakeBtn("DOWN",new Color("15506b"),17);DownBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);DownBtn.Position=new Vector2(-330,-236);DownBtn.Size=new Vector2(100,70);_hud.AddChild(DownBtn);
        foreach (var b in new[] { ChopBtn, CraftBtn, JumpBtn }) Fx.PressSquash(b);

        BuildTopRight();
        BuildHotbar();
    }

    private Button IconBtn(HudIcon.Kind kind)
    {
        var b = MakeBtn("", new Color(0.06f, 0.13f, 0.28f, 0.72f), 14, 14);
        b.CustomMinimumSize = new Vector2(52, 52);
        b.Size = new Vector2(52, 52);
        var n = BtnStyle(new Color(0.06f, 0.13f, 0.28f, 0.72f), 14, 2, new Color(0.45f, 0.55f, 1f, 0.9f));
        b.AddThemeStyleboxOverride("normal", n); b.AddThemeStyleboxOverride("focus", n);
        b.AddThemeStyleboxOverride("hover", BtnStyle(new Color(0.12f, 0.2f, 0.4f, 0.8f), 14, 2, new Color(0.6f, 0.7f, 1f, 1f)));
        b.AddThemeStyleboxOverride("pressed", BtnStyle(new Color(0.04f, 0.08f, 0.2f, 0.9f), 14, 2, new Color(0.45f, 0.55f, 1f, 0.9f)));
        var ic = new HudIcon { Shape = kind, Position = new Vector2(10, 10), Size = new Vector2(32, 32) };
        b.AddChild(ic);
        return b;
    }

    private Panel Slot(bool selected)
    {
        var p = new Panel { CustomMinimumSize = new Vector2(52, 52), Size = new Vector2(52, 52), MouseFilter = Control.MouseFilterEnum.Ignore };
        var s = BtnStyle(new Color(0.05f, 0.09f, 0.18f, 0.75f), 6, selected ? 3 : 2, selected ? new Color(1f, 0.85f, 0.2f) : new Color(0.5f, 0.6f, 0.9f, 0.7f));
        p.AddThemeStyleboxOverride("panel", s);
        return p;
    }

    private void FillSlots(Control parent, bool absolute)
    {
        for (int i = 0; i < 9; i++)
        {
            var sl = Slot(i == 0);
            if (absolute) sl.Position = new Vector2(i * 56, 0);
            parent.AddChild(sl);
            var num = new Label { Text = (i + 1).ToString(), Position = new Vector2(4, 0), Modulate = new Color(1, 1, 1, 0.6f), MouseFilter = Control.MouseFilterEnum.Ignore };
            num.AddThemeFontSizeOverride("font_size", 12);
            sl.AddChild(num);
            if (i == 0)
            {
                // the only item the game has is wood, so slot 1 holds it
                sl.AddChild(new HudIcon { Shape = HudIcon.Kind.Log, Position = new Vector2(8, 10), Size = new Vector2(36, 30) });
                var cnt = new Label { Text = "0", HorizontalAlignment = HorizontalAlignment.Right, Position = new Vector2(2, 28), Size = new Vector2(46, 22), MouseFilter = Control.MouseFilterEnum.Ignore };
                cnt.AddThemeFontSizeOverride("font_size", 16);
                cnt.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.9f));
                cnt.AddThemeConstantOverride("shadow_offset_x", 1); cnt.AddThemeConstantOverride("shadow_offset_y", 1);
                sl.AddChild(cnt);
                _woodCounts.Add(cnt);
            }
        }
    }

    private void BuildTopRight()
    {
        BackpackBtn = IconBtn(HudIcon.Kind.Backpack);
        BackpackBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        BackpackBtn.Position = new Vector2(-128, 10);
        _hud.AddChild(BackpackBtn);
        GearBtn = IconBtn(HudIcon.Kind.Gear);
        GearBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        GearBtn.Position = new Vector2(-66, 10);
        _hud.AddChild(GearBtn);

        Map = new Minimap();
        Map.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        Map.Position = new Vector2(-166, 74);
        _hud.AddChild(Map);

        var cp = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        cp.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        cp.Position = new Vector2(-322, 108); cp.Size = new Vector2(148, 54);
        cp.AddThemeStyleboxOverride("panel", BtnStyle(new Color(0.05f, 0.09f, 0.2f, 0.72f), 12, 2, new Color(0.45f, 0.55f, 1f, 0.8f)));
        DayLabel = new Label { Text = "Day 1", Position = new Vector2(14, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
        DayLabel.AddThemeFontSizeOverride("font_size", 17);
        TimeLabel = new Label { Text = "06:30 AM", Position = new Vector2(14, 26), MouseFilter = Control.MouseFilterEnum.Ignore };
        TimeLabel.AddThemeFontSizeOverride("font_size", 19);
        cp.AddChild(DayLabel); cp.AddChild(TimeLabel);
        ClockPanel = cp;
        _hud.AddChild(cp);
    }

    private void BuildHotbar()
    {
        Quickbar=new InventoryBar();Hotbar=Quickbar;
        Hotbar.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        Hotbar.Position=new Vector2(-310,-74);Hotbar.Size=new Vector2(620,62);
        _hud.AddChild(Hotbar);
    }

    private void BuildBackpack()
    {
        BackpackRoot=new InventoryPanel();AddChild(BackpackRoot);BackpackClose=BackpackRoot.Close;
    }

    public void SetWoodCount(int n) { foreach (var l in _woodCounts) l.Text = n.ToString(); }

    public void SetClock(int day, int minuteOfDay)
    {
        int h24 = minuteOfDay / 60 % 24, m = minuteOfDay % 60;
        int h12 = h24 % 12 == 0 ? 12 : h24 % 12;
        DayLabel.Text = $"Day {day}";
        TimeLabel.Text = $"{h12:00}:{m:00} {(h24 < 12 ? "AM" : "PM")}";
    }

    private Button TitleButton(string text,int icon,string fill,string edge)
    {
        var b=new Button{Text="      "+text,CustomMinimumSize=new Vector2(292,64)};b.AddThemeFontSizeOverride("font_size",27);
        foreach(string state in new[]{"normal","focus","hover","pressed"}){var box=BtnStyle(new Color(fill).Lightened(state=="hover"?.12f:state=="pressed"?-.08f:0),22,3,new Color(edge));box.ShadowColor=new Color(0,.05f,.08f,.65f);box.ShadowSize=5;box.ShadowOffset=new Vector2(0,4);b.AddThemeStyleboxOverride(state,box);}
        var sheen=new TitleButtonSheen{Size=new Vector2(292,64)};b.AddChild(sheen);var art=new TitleActionIcon{Kind=icon,Position=new Vector2(28,14),Size=new Vector2(38,38)};b.AddChild(art);return b;
    }

    private void BuildMenu()
    {
        MenuRoot = new Control();
        MenuRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        HomeArtwork=new HomeParallax();MenuRoot.AddChild(HomeArtwork);
        var scrim = new ColorRect { Color = new Color(0.01f, 0.04f, 0.07f, 0.08f) };
        scrim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        scrim.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuRoot.AddChild(scrim);

        var title = new Label { Text = "OPEN WORLD\nSERIES", Position = new Vector2(28, 24) };
        title.AddThemeFontSizeOverride("font_size", 44);
        title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.65f));
        title.AddThemeConstantOverride("shadow_offset_x", 2);
        title.AddThemeConstantOverride("shadow_offset_y", 3);
        MenuRoot.AddChild(title);
        var tag = new Label { Text = "C# EDITION  ·  AN ORIGINAL OPEN-WORLD SURVIVAL DEMO", Position = new Vector2(30, 152), Modulate = new Color(1, 1, 1, 0.75f) };
        tag.AddThemeFontSizeOverride("font_size", 13);
        MenuRoot.AddChild(tag);

        var stack = new VBoxContainer();stack.SetAnchorsPreset(Control.LayoutPreset.CenterLeft);stack.Position=new Vector2(30,-100);stack.AddThemeConstantOverride("separation",12);
        PlayBtn=TitleButton("PLAY",0,"3b8616","c5f24e");SettingsBtn=TitleButton("SETTINGS",1,"173e56","7ba8be");ExitBtn=TitleButton("EXIT",2,"9c202d","f17474");
        stack.AddChild(PlayBtn);stack.AddChild(SettingsBtn);stack.AddChild(ExitBtn);MenuRoot.AddChild(stack);


        VersionTag = new Label { Text = "v" + ProjectSettings.GetSetting("application/config/version", "0.2.0-p3-cs1").AsString(), Position = new Vector2(30, 0), Modulate = new Color(1, 1, 1, 0.9f) };
        VersionTag.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        VersionTag.Position = new Vector2(30, -28);
        VersionTag.AddThemeFontSizeOverride("font_size", 13);
        MenuRoot.AddChild(VersionTag);
        _menuContent.AddRange(new Control[] { title, tag, stack, VersionTag });
        AddChild(MenuRoot);
        BuildWorlds();
    }

    private void BuildWorlds()
    {
        WorldsRoot = FullscreenPanel(new Color(0.01f,0.07f,0.1f,0.28f));var worldBackdrop=new HomeParallax();WorldsRoot.AddChild(worldBackdrop);WorldsRoot.MoveChild(worldBackdrop,0);
        _worldPanel=new PanelContainer();
        var panel=BtnStyle(new Color("082b40"),26,3,new Color("41e4ec"));
        panel.ContentMarginLeft=panel.ContentMarginRight=24;panel.ContentMarginTop=panel.ContentMarginBottom=20;
        panel.ShadowColor=new Color(0,.08f,.13f,.65f);panel.ShadowSize=12;panel.ShadowOffset=new Vector2(0,8);
        _worldPanel.AddThemeStyleboxOverride("panel",panel);WorldsRoot.AddChild(_worldPanel);
        var v=new VBoxContainer();v.AddThemeConstantOverride("separation",12);_worldPanel.AddChild(v);
        var heading=new HBoxContainer{Alignment=BoxContainer.AlignmentMode.Center};heading.AddThemeConstantOverride("separation",16);v.AddChild(heading);heading.AddChild(new WorldMenuIcon{Kind=0,CustomMinimumSize=new Vector2(48,48)});var h1=new Label{Text="WORLDS",VerticalAlignment=VerticalAlignment.Center};h1.AddThemeFontSizeOverride("font_size",34);heading.AddChild(h1);
        var sub=new Label{Text="Pick a world, or start a new one",HorizontalAlignment=HorizontalAlignment.Center};sub.AddThemeFontSizeOverride("font_size",19);v.AddChild(sub);
        var scroll=new WorldTouchScroll{SizeFlagsVertical=Control.SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};v.AddChild(scroll);var bar=scroll.GetVScrollBar();bar.CustomMinimumSize=new Vector2(12,0);bar.AddThemeStyleboxOverride("scroll",BtnStyle(new Color("12465c"),6,0,Colors.Transparent));bar.AddThemeStyleboxOverride("grabber",BtnStyle(new Color("42e8e4"),6,0,Colors.Transparent));bar.AddThemeStyleboxOverride("grabber_highlight",BtnStyle(new Color("8cfff1"),6,0,Colors.Transparent));
        WorldsList=new VBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};WorldsList.AddThemeConstantOverride("separation",12);scroll.AddChild(WorldsList);
        var footer=new HBoxContainer();footer.AddThemeConstantOverride("separation",16);v.AddChild(footer);
        WorldsBack=TitleButton("BACK",3,"17445f","72b3d6");WorldsBack.CustomMinimumSize=new Vector2(184,58);
        WorldsNew=TitleButton("NEW WORLD",4,"3c9307","bdff3c");WorldsNew.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;WorldsNew.CustomMinimumSize=new Vector2(0,58);

        footer.AddChild(WorldsBack);footer.AddChild(WorldsNew);
        WorldRename=new ConfirmationDialog{Title="Rename world",OkButtonText="SAVE",CancelButtonText="CANCEL"};
        WorldName=new LineEdit{MaxLength=40,PlaceholderText="World name",CustomMinimumSize=new Vector2(360,52)};WorldRename.AddChild(WorldName);WorldsRoot.AddChild(WorldRename);
        WorldDetails=new AcceptDialog{Title="World details",OkButtonText="BACK"};WorldsRoot.AddChild(WorldDetails);
        LayoutWorlds();WorldsRoot.Resized+=LayoutWorlds;WorldsRoot.Visible=false;
    }

    private void LayoutWorlds()
    {
        var size=GetViewport().GetVisibleRect().Size;
        _worldPanel.Position=new Vector2(Mathf.Max(24,(size.X-820)/2),32);
        _worldPanel.Size=new Vector2(Mathf.Min(820,size.X-48),size.Y-64);
    }

    /// <summary>A world row in the WORLDS panel; the current world is highlighted.</summary>
    public Button MakeListButton(string text, bool current)
    {
        return MakeBtn(text, current ? new Color(0.18f, 0.49f, 0.2f) : new Color(0.06f, 0.13f, 0.2f, 0.75f), 18);
    }

    private void BuildSettings()
    {
        SettingsRoot=FullscreenPanel(new Color(.01f,.04f,.07f,.38f));
        var box=new PanelContainer{CustomMinimumSize=new Vector2(640,0)};
        var panel=BtnStyle(new Color("082b40"),26,3,new Color("41e4ec"));panel.ContentMarginLeft=panel.ContentMarginRight=32;panel.ContentMarginTop=panel.ContentMarginBottom=22;panel.ShadowColor=new Color(0,.1f,.14f,.65f);panel.ShadowSize=10;box.AddThemeStyleboxOverride("panel",panel);
        var v=new VBoxContainer();v.AddThemeConstantOverride("separation",12);box.AddChild(v);
        var heading=new HBoxContainer{Alignment=BoxContainer.AlignmentMode.Center};heading.AddThemeConstantOverride("separation",16);heading.AddChild(new TitleActionIcon{Kind=1,CustomMinimumSize=new Vector2(38,38)});var h=new Label{Text="SETTINGS"};h.AddThemeFontSizeOverride("font_size",34);heading.AddChild(h);v.AddChild(heading);
        var sub=new Label{Text="Adjust your game preferences",HorizontalAlignment=HorizontalAlignment.Center};sub.AddThemeFontSizeOverride("font_size",20);v.AddChild(sub);
        VBoxContainer Section(string title){var shell=new PanelContainer();var style=BtnStyle(new Color("062536"),17,2,new Color("205268"));style.ContentMarginLeft=style.ContentMarginRight=16;style.ContentMarginTop=style.ContentMarginBottom=10;shell.AddThemeStyleboxOverride("panel",style);v.AddChild(shell);var content=new VBoxContainer();content.AddThemeConstantOverride("separation",5);shell.AddChild(content);if(title!=""){var label=new Label{Text=title};label.AddThemeFontSizeOverride("font_size",20);content.AddChild(label);}return content;}
        var sens=Section("");var sr=new HBoxContainer();sr.AddChild(new Label{Text="Look Sensitivity",SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});SensVal=new Label{Text="1.0x"};sr.AddChild(SensVal);sens.AddChild(sr);
        SensSlider=new HSlider{MinValue=.5,MaxValue=2,Step=.1,Value=1,CustomMinimumSize=new Vector2(0,30)};
        var track=BtnStyle(new Color("285263"),7);track.ContentMarginTop=track.ContentMarginBottom=6;
        var fill=BtnStyle(new Color("77ec16"),7);fill.ContentMarginTop=fill.ContentMarginBottom=6;
        SensSlider.AddThemeStyleboxOverride("slider",track);SensSlider.AddThemeStyleboxOverride("grabber_area",fill);SensSlider.AddThemeStyleboxOverride("grabber_area_highlight",fill);SensSlider.AddThemeIconOverride("grabber",SettingsSliderArt.Thumb());SensSlider.AddThemeIconOverride("grabber_highlight",SettingsSliderArt.Thumb());sens.AddChild(SensSlider);v.AddChild(new Control{CustomMinimumSize=new Vector2(0,1)});
        var inv=Section("Invert Look (Up/Down)");var ir=new HBoxContainer();ir.AddThemeConstantOverride("separation",12);InvertOff=MakeBtn("OFF",new Color("398b13"),20,18);InvertOn=MakeBtn("ON",new Color("234b60"),20,18);foreach(var button in new[]{InvertOff,InvertOn}){button.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;button.CustomMinimumSize=new Vector2(0,44);ir.AddChild(button);}inv.AddChild(ir);
        var quality=Section("Graphics Quality");var qr=new HBoxContainer();qr.AddThemeConstantOverride("separation",12);QualityBtns=new Button[4];string[] names={"LOW","MED","HIGH","ULTRA"};for(int i=0;i<4;i++){var button=MakeBtn(names[i],new Color("234b60"),18,18);button.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;button.CustomMinimumSize=new Vector2(0,44);qr.AddChild(button);QualityBtns[i]=button;}quality.AddChild(qr);
        v.AddChild(new WorldSeedSetupUI());
        SettingsBack=TitleButton("BACK",3,"398b13","b9f743");SettingsBack.CustomMinimumSize=new Vector2(0,60);v.AddChild(SettingsBack);Centered(SettingsRoot,box);

    }

    private void BuildPause()
    {
        PauseRoot = FullscreenPanel(new Color(0.01f,0.04f,0.07f,0.38f));
        var box=new PanelContainer{CustomMinimumSize=new Vector2(528,0)};var panel=BtnStyle(new Color("082b40"),26,3,new Color("41e4ec"));panel.ContentMarginLeft=panel.ContentMarginRight=44;panel.ContentMarginTop=panel.ContentMarginBottom=22;panel.ShadowColor=new Color(0,.1f,.14f,.65f);panel.ShadowSize=10;box.AddThemeStyleboxOverride("panel",panel);
        var v=new VBoxContainer();v.AddThemeConstantOverride("separation",12);box.AddChild(v);
        var heading=new HBoxContainer{Alignment=BoxContainer.AlignmentMode.Center};heading.AddThemeConstantOverride("separation",16);heading.AddChild(new TitleActionIcon{Kind=6,CustomMinimumSize=new Vector2(38,38)});var h=new Label{Text="PAUSED"};h.AddThemeFontSizeOverride("font_size",34);heading.AddChild(h);v.AddChild(heading);
        var sub=new Label{Text="PLAY returns to the game",HorizontalAlignment=HorizontalAlignment.Center};sub.AddThemeFontSizeOverride("font_size",20);v.AddChild(sub);
        PPlay=TitleButton("PLAY",0,"398b13","b9f743");PSave=TitleButton("SAVE",5,"075c83","58dff8");PSettings=TitleButton("SETTINGS",1,"384e5c","95b9c7");PExit=TitleButton("EXIT",2,"9c202d","f17474");
        foreach(var b in new[]{PPlay,PSave,PSettings,PExit}){b.CustomMinimumSize=new Vector2(440,61);v.AddChild(b);}
        PauseStatus=new Label{Text="",HorizontalAlignment=HorizontalAlignment.Center,CustomMinimumSize=new Vector2(0,30)};PauseStatus.AddThemeFontSizeOverride("font_size",16);PauseStatus.AddThemeColorOverride("font_color",new Color("d6eaed"));v.AddChild(PauseStatus);
        Centered(PauseRoot,box);PauseRoot.AddChild(new PauseCornerArt{Panel=box});

    }

    private void BuildDialogs()
    {
        ExitDlg = FullscreenPanel(new Color(0.02f, 0.05f, 0.09f, 0.7f));
        var b1 = PanelBox();
        var v1 = new VBoxContainer();
        v1.AddThemeConstantOverride("separation", 12);
        var t1 = new Label { Text = "EXIT GAME?", HorizontalAlignment = HorizontalAlignment.Center };
        t1.AddThemeFontSizeOverride("font_size", 24);
        var s1 = new Label { Text = "Are you sure you want to quit?", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.75f) };
        var r1 = new HBoxContainer();
        r1.AddThemeConstantOverride("separation", 12);
        r1.Alignment = BoxContainer.AlignmentMode.Center;
        ExitNo = MakeBtn("CANCEL", new Color(0.35f, 0.35f, 0.38f), 18);
        ExitYes = MakeBtn("EXIT", new Color(0.65f, 0.2f, 0.18f), 18);
        r1.AddChild(ExitNo);
        r1.AddChild(ExitYes);
        v1.AddChild(t1);
        v1.AddChild(s1);
        v1.AddChild(r1);
        b1.AddChild(v1);
        Centered(ExitDlg, b1);

        GameExitDlg = FullscreenPanel(new Color(0.02f, 0.05f, 0.09f, 0.7f));
        var b2 = PanelBox();
        var v2 = new VBoxContainer();
        v2.AddThemeConstantOverride("separation", 12);
        var t2 = new Label { Text = "EXIT GAME?", HorizontalAlignment = HorizontalAlignment.Center };
        t2.AddThemeFontSizeOverride("font_size", 24);
        GxMsg = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.75f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        GxMsg.CustomMinimumSize = new Vector2(340, 0);
        var r2 = new HBoxContainer();
        r2.AddThemeConstantOverride("separation", 10);
        r2.Alignment = BoxContainer.AlignmentMode.Center;
        GxCancel = MakeBtn("CANCEL", new Color(0.35f, 0.35f, 0.38f), 16);
        GxMenu = MakeBtn("MAIN MENU", new Color(0.35f, 0.35f, 0.38f), 16);
        GxQuit = MakeBtn("CLOSE APP", new Color(0.65f, 0.2f, 0.18f), 16);
        r2.AddChild(GxCancel);
        r2.AddChild(GxMenu);
        r2.AddChild(GxQuit);
        v2.AddChild(t2);
        v2.AddChild(GxMsg);
        v2.AddChild(r2);
        b2.AddChild(v2);
        Centered(GameExitDlg, b2);
    }

    public void Say(string text, double seconds = 2.2)
    {
        MsgLabel.Text = text;
        MsgLabel.Modulate = new Color(1, 1, 1, 1);
        _msgUntil = Time.GetTicksMsec() / 1000.0 + seconds;
        Fx.Pop(MsgLabel, 0.6f, 0.3f);
    }

    public void BumpWood() => Fx.Pop(WoodLabel, 1.35f, 0.4f);

    public override void _Process(double delta)
    {
        if (MsgLabel.Modulate.A > 0 && Time.GetTicksMsec() / 1000.0 > _msgUntil)
            MsgLabel.Modulate = new Color(1, 1, 1, 0);
    }

    public void SetHudVisible(bool v)
    {
        CoordinatesLabel.Visible=false;
        WoodLabel.Visible = false;   // wood now lives in hotbar slot 1
        BackpackBtn.Visible = v; Map.Visible = v; ClockPanel.Visible = v; Hotbar.Visible = v;
        CrossLabel.Visible = false;
        Reticle.Visible = v;
        JumpBtn.Visible = v;
        ChopBtn.Visible = v;
        CraftBtn.Visible = false;
        GearBtn.Visible = v;
        StickBase.Visible = v;
    }

    public void ResetStick()
    {
        // stick lives under the (inset) HUD wrapper, so place in its local space
        float h = _hud != null && _hud.Size.Y > 10 ? _hud.Size.Y : GetViewport().GetVisibleRect().Size.Y;
        if (h < 10) h = 720;
        StickBase.Position = new Vector2(26, h - 166);
        StickKnob.Position = new Vector2(38, 38);
    }

    public void MoveStick(Vector2 origin, Vector2 knob)
    {
        StickBase.Position = origin - (_hud != null ? _hud.GlobalPosition : Vector2.Zero) - new Vector2(66, 66);
        StickKnob.Position = knob + new Vector2(38, 38);
    }
}
