using Godot;

namespace LumiCraft;

public partial class Main : Control
{
    private VBoxContainer _menu = null!;
    private Control _menuLayer = null!;
    private TextureRect _menuBackdrop = null!;
    private ColorRect _background = null!;
    private ColorRect _skyTint = null!;
    private LineEdit _seedInput = null!;
    private Label _status = null!;
    private VoxelWorld? _world;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ConfigureInput();
        BuildMenu();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_world is null) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.E)
        {
            _world.ToggleInventory();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey recipeKey && recipeKey.Pressed && !recipeKey.Echo && recipeKey.Keycode == Key.C)
        {
            _world.ToggleCrafting();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey attackKey && attackKey.Pressed && !attackKey.Echo && attackKey.Keycode == Key.Q)
        {
            _world.TryPlayerAttack();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey healKey && healKey.Pressed && !healKey.Echo && healKey.Keycode == Key.H)
        {
            _world.TryUseHealingGel();
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionPressed("ui_cancel"))
        {
            _world.TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildMenu()
    {
        Image menuImage = Image.LoadFromFile(ProjectSettings.GlobalizePath("res://assets/menu/lumi-valley.png"));
        _menuBackdrop = new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(menuImage),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _menuBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_menuBackdrop);

        _background = new ColorRect { Color = new Color(0.025f, 0.045f, 0.065f, 0.18f), MouseFilter = MouseFilterEnum.Ignore };
        _background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_background);

        _skyTint = new ColorRect { Color = new Color(0.08f, 0.18f, 0.18f, 0.14f), MouseFilter = MouseFilterEnum.Ignore };
        _skyTint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_skyTint);

        _menuLayer = new CenterContainer();
        _menuLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _menuLayer.AnchorLeft = 0.40f;
        _menuLayer.AnchorRight = 0.96f;
        AddChild(_menuLayer);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.025f, 0.055f, 0.075f, 0.74f),
            CornerRadiusTopLeft = 20, CornerRadiusTopRight = 20,
            CornerRadiusBottomLeft = 20, CornerRadiusBottomRight = 20,
            ContentMarginLeft = 26, ContentMarginRight = 26,
            ContentMarginTop = 22, ContentMarginBottom = 22
        };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        _menuLayer.AddChild(panel);
        _menu = new VBoxContainer { CustomMinimumSize = new Vector2(468, 0), Alignment = BoxContainer.AlignmentMode.Center };
        _menu.AddThemeConstantOverride("separation", 14);
        panel.AddChild(_menu);

        var mark = new Label { Text = "✦  LUMICRAFT  ✦", HorizontalAlignment = HorizontalAlignment.Center };
        mark.AddThemeFontSizeOverride("font_size", 44);
        mark.AddThemeColorOverride("font_color", new Color("b9f2a2"));
        _menu.AddChild(mark);
        var subtitle = new Label { Text = "EXPLORE • CONSTRUA • DESCUBRA", HorizontalAlignment = HorizontalAlignment.Center };
        subtitle.AddThemeFontSizeOverride("font_size", 14);
        subtitle.AddThemeColorOverride("font_color", new Color("d6e2d4"));
        _menu.AddChild(subtitle);

        _seedInput = new LineEdit { PlaceholderText = "Seed (vazio gera uma aleatória)", Alignment = HorizontalAlignment.Center };
        _seedInput.CustomMinimumSize = new Vector2(380, 42);
        _menu.AddChild(_seedInput);
        AddMenuButton("CRIAR MUNDO", StartWorld);
        AddMenuButton("CONTINUAR MUNDO", ContinueWorld);
        AddMenuButton("SAIR", () => GetTree().Quit());
        _status = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeColorOverride("font_color", new Color("f3d79b"));
        _menu.AddChild(_status);

        var controls = new Label
        {
            Text = "WASD mover • Espaço pular • Mouse olhar\nF/clique esquerdo minerar • Q atacar • H curar • R colocar\n1–8 selecionar • E inventário • C receitas • Esc pausa",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(440, 0)
        };
        controls.AddThemeFontSizeOverride("font_size", 12);
        controls.AddThemeColorOverride("font_color", new Color("c0cbd0"));
        _menu.AddChild(controls);
    }

    private void AddMenuButton(string text, Action action)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(380, 44), FocusMode = Control.FocusModeEnum.All };
        button.AddThemeFontSizeOverride("font_size", 17);
        var normal = new StyleBoxFlat { BgColor = new Color("263d43"), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
        var hover = new StyleBoxFlat { BgColor = new Color("375a4e"), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeColorOverride("font_color", new Color("eef5e8"));
        button.Pressed += action;
        _menu.AddChild(button);
    }

    private static void ConfigureInput()
    {
        AddKeyAction("move_left", Key.A);
        AddKeyAction("move_right", Key.D);
        AddKeyAction("move_forward", Key.W);
        AddKeyAction("move_back", Key.S);
        AddKeyAction("jump", Key.Space);
    }

    private static void AddKeyAction(string action, Key key)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        var input = new InputEventKey { PhysicalKeycode = key };
        InputMap.ActionAddEvent(action, input);
    }

    private void StartWorld()
    {
        string value = _seedInput.Text.Trim();
        uint seed = string.IsNullOrWhiteSpace(value) ? (uint)GD.Randi()
            : uint.TryParse(value, out uint numericSeed) ? numericSeed : StableSeed(value);
        if (seed == 0) seed = 1;
        LaunchWorld(seed, loadExisting: false);
    }

    private void ContinueWorld()
    {
        uint seed = SaveStore.FindMostRecentSeed();
        if (seed == 0)
        {
            _status.Text = "Ainda não há mundo salvo. Crie um mundo primeiro.";
            return;
        }
        LaunchWorld(seed, loadExisting: true);
    }

    private void LaunchWorld(uint seed, bool loadExisting)
    {
        _menuLayer.Visible = false;
        _background.Visible = false;
        _skyTint.Visible = false;
        _menuBackdrop.Visible = false;
        _world = new VoxelWorld { Seed = seed, LoadExisting = loadExisting };
        AddChild(_world);
        _world.ReturnToMenu += ReturnToMenu;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void ReturnToMenu()
    {
        GetTree().Paused = false;
        _world?.QueueFree();
        _world = null;
        _menuLayer.Visible = true;
        _background.Visible = true;
        _skyTint.Visible = true;
        _menuBackdrop.Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private static uint StableSeed(string value)
    {
        uint hash = 2166136261;
        foreach (char character in value) hash = (hash ^ character) * 16777619;
        return hash == 0 ? 1 : hash;
    }
}
