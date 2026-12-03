using Godot;

namespace LumiCraft;

public partial class Main : Control
{
    private VBoxContainer _menu = null!;
    private Control _menuLayer = null!;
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
        if (@event.IsActionPressed("ui_cancel") && _world is not null)
        {
            _world.TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildMenu()
    {
        _background = new ColorRect { Color = new Color("101b28"), MouseFilter = MouseFilterEnum.Ignore };
        _background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_background);

        _skyTint = new ColorRect { Color = new Color(0.18f, 0.35f, 0.4f, 0.22f), MouseFilter = MouseFilterEnum.Ignore };
        _skyTint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_skyTint);

        _menuLayer = new CenterContainer();
        _menuLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_menuLayer);
        _menu = new VBoxContainer { CustomMinimumSize = new Vector2(480, 0), Alignment = BoxContainer.AlignmentMode.Center };
        _menu.AddThemeConstantOverride("separation", 14);
        _menuLayer.AddChild(_menu);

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

        var controls = new Label { Text = "WASD mover   •   Espaço pular   •   Mouse olhar\nClique esquerdo ou F minerar   •   Clique direito ou R colocar   •   1–8 blocos   •   Esc pausa", HorizontalAlignment = HorizontalAlignment.Center };
        controls.AddThemeFontSizeOverride("font_size", 13);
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
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private static uint StableSeed(string value)
    {
        uint hash = 2166136261;
        foreach (char character in value) hash = (hash ^ character) * 16777619;
        return hash == 0 ? 1 : hash;
    }
}
