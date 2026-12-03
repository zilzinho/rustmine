using Godot;

namespace LumiCraft;

public partial class VoxelWorld : Node3D
{
    public const int ChunkSize = 16;
    public const int AtlasTileCount = 9;
    public const byte Grass = 1, Dirt = 2, Stone = 3, Sand = 4, Snow = 5, Ore = 6, Log = 7, Leaves = 8;
    public const byte Planks = 9, Sticks = 10, StonePickaxe = 11, SlimeGel = 12;
    private const int RenderRadius = 3;
    public uint Seed { get; set; }
    public bool LoadExisting { get; set; }
    public event Action? ReturnToMenu;
    public Vector2I SpawnPosition => _spawnPoint;
    public Vector3 PlayerPosition => _player is not null && IsInstanceValid(_player) ? _player.GlobalPosition : Vector3.Zero;
    public bool IsNight { get; private set; }

    private FastNoiseLite _surface = null!;
    private FastNoiseLite _detail = null!;
    private FastNoiseLite _climate = null!;
    private FastNoiseLite _caves = null!;
    private FastNoiseLite _forest = null!;
    private readonly Dictionary<Vector3I, byte?> _edits = [];
    private readonly Dictionary<Vector2I, VoxelChunk> _chunks = [];
    private readonly List<DroppedItem> _droppedItems = [];
    private readonly HashSet<Vector2I> _queuedSet = [];
    private readonly Queue<Vector2I> _queue = [];
    private readonly HashSet<Vector2I> _dirty = [];
    private Vector2I? _lastCenter;
    private PlayerController _player = null!;
    private Vector2I _spawnPoint;
    private Label _hud = null!;
    private Label _hotbar = null!;
    private Label _crosshair = null!;
    private StandardMaterial3D _terrainMaterial = null!;
    private Godot.Environment _environment = null!;
    private ProceduralSkyMaterial _skyMaterial = null!;
    private DirectionalLight3D _sun = null!;
    private double _worldTimeSeconds;
    private double _lastClockSaveMark;
    private const double DayCycleSeconds = 1200.0;
    private bool _saved;
    private Control _pauseOverlay = null!;
    private Control _inventoryOverlay = null!;
    private readonly List<Button> _inventoryButtons = [];
    private Label _inventoryResources = null!;
    private Button _equipToolButton = null!;
    private Control _craftingOverlay = null!;
    private readonly List<Button> _craftingButtons = [];
    private Label _craftingHint = null!;

    public StandardMaterial3D TerrainMaterial => _terrainMaterial;

    public override void _Ready()
    {
        GetTree().Root.GetWindow().CloseRequested += Save;
        ConfigureNoise();
        if (LoadExisting) foreach (var edit in SaveStore.Load(Seed)) _edits[edit.Key] = edit.Value;
        _worldTimeSeconds = LoadExisting ? SaveStore.LoadWorldTime(Seed) : 0;
        _terrainMaterial = CreateTerrainMaterial();
        CreateEnvironment();
        UpdateDayNight();
        CreatePlayer();
        if (LoadExisting)
            foreach (var item in SaveStore.LoadDroppedItems(Seed))
                if (((item.Item >= Grass && item.Item <= Leaves) || item.Item == SlimeGel) && item.Count > 0 && item.Count <= 64)
                    SpawnDroppedItem(new Vector3(item.X, item.Y, item.Z), (byte)item.Item, item.Count);
        CreateInterface();
        SpawnCreatures();
        SpawnHostileCreatures();
    }

    public override void _Process(double delta)
    {
        _worldTimeSeconds += delta;
        if (_worldTimeSeconds - _lastClockSaveMark >= 15.0)
        {
            _lastClockSaveMark = _worldTimeSeconds;
            _saved = false;
        }
        UpdateDayNight();
        if (_player is null || !IsInstanceValid(_player)) return;
        var center = new Vector2I(Mathf.FloorToInt(_player.GlobalPosition.X / ChunkSize), Mathf.FloorToInt(_player.GlobalPosition.Z / ChunkSize));
        if (_lastCenter != center)
        {
            _lastCenter = center;
            var wanted = new List<Vector2I>();
            for (int x = -RenderRadius; x <= RenderRadius; x++)
                for (int z = -RenderRadius; z <= RenderRadius; z++)
                    if (x * x + z * z <= RenderRadius * RenderRadius)
                    {
                        var point = center + new Vector2I(x, z);
                        if (!_chunks.ContainsKey(point) && _queuedSet.Add(point)) wanted.Add(point);
                    }
            wanted.Sort((a, b) => a.DistanceSquaredTo(center).CompareTo(b.DistanceSquaredTo(center)));
            foreach (var point in wanted) _queue.Enqueue(point);
        }

        foreach (var stale in _chunks.Keys.Where(point => point.DistanceSquaredTo(center) > (RenderRadius + 1) * (RenderRadius + 1)).ToArray())
        {
            _chunks[stale].QueueFree();
            _chunks.Remove(stale);
        }

        if (_dirty.Count > 0)
        {
            var coord = _dirty.First();
            _dirty.Remove(coord);
            if (_chunks.TryGetValue(coord, out var old)) old.Rebuild();
            return;
        }

        while (_queue.Count > 0)
        {
            var coord = _queue.Dequeue();
            _queuedSet.Remove(coord);
            if (_chunks.ContainsKey(coord) || coord.DistanceSquaredTo(center) > (RenderRadius + 1) * (RenderRadius + 1)) continue;
            var chunk = new VoxelChunk { Coordinate = coord, World = this };
            AddChild(chunk);
            chunk.Rebuild();
            _chunks[coord] = chunk;
            break;
        }
        UpdateHud();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest || what == NotificationApplicationPaused) Save();
    }

    public override void _ExitTree()
    {
        if (GetTree().Root is Window rootWindow) rootWindow.CloseRequested -= Save;
        Save();
    }

    public void ConfigureNoise()
    {
        _surface = Noise(Seed, 0.006f, FastNoiseLite.NoiseTypeEnum.Simplex);
        _detail = Noise(Seed ^ 0x4c3192a7u, 0.035f, FastNoiseLite.NoiseTypeEnum.Perlin);
        _climate = Noise(Seed ^ 0x21a710u, 0.0023f, FastNoiseLite.NoiseTypeEnum.Simplex);
        _caves = Noise(Seed ^ 0x1b310001u, 0.065f, FastNoiseLite.NoiseTypeEnum.SimplexSmooth);
        _forest = Noise(Seed ^ 0xa73f19d1u, 0.045f, FastNoiseLite.NoiseTypeEnum.Cellular);
    }

    private static FastNoiseLite Noise(uint seed, float frequency, FastNoiseLite.NoiseTypeEnum type) => new()
    {
        Seed = unchecked((int)seed), Frequency = frequency, NoiseType = type
    };

    public int TerrainHeight(int x, int z) => Mathf.Clamp(22 + Mathf.RoundToInt(_surface.GetNoise2D(x, z) * 13f + _detail.GetNoise2D(x, z) * 3.2f), 7, 42);

    public byte? GetBlock(Vector3I position)
    {
        if (position.Y < 0 || position.Y > 52) return null;
        if (_edits.TryGetValue(position, out var edit)) return edit;
        int top = TerrainHeight(position.X, position.Z);
        if (position.Y <= top)
        {
            if (position.Y > 3 && position.Y < top - 3 && _caves.GetNoise3D(position.X, position.Y, position.Z) > 0.43f) return null;
            if (position.Y == top)
            {
                float climate = _climate.GetNoise2D(position.X, position.Z);
                return climate < -0.28f ? Sand : climate > 0.38f ? Snow : Grass;
            }
            if (position.Y >= top - 3) return Dirt;
            return position.Y < 13 && _detail.GetNoise3D(position.X + 19, position.Y, position.Z - 37) > 0.62f ? Ore : Stone;
        }
        return GetTreeBlock(position, top);
    }

    private byte? GetTreeBlock(Vector3I p, int ground)
    {
        if (_climate.GetNoise2D(p.X, p.Z) < -0.28f || _climate.GetNoise2D(p.X, p.Z) > 0.38f) return null;
        const int spacing = 14;
        int cellX = Mathf.FloorToInt(p.X / (float)spacing);
        int cellZ = Mathf.FloorToInt(p.Z / (float)spacing);
        for (int cx = cellX - 1; cx <= cellX + 1; cx++)
            for (int cz = cellZ - 1; cz <= cellZ + 1; cz++)
            {
                int baseX = cx * spacing, baseZ = cz * spacing;
                if (_forest.GetNoise2D(baseX + spacing / 2, baseZ + spacing / 2) < 0.2f) continue;
                int tx = baseX + (int)(Hash(cx, cz, Seed) % 9) - 4;
                int tz = baseZ + (int)(Hash(cx + 37, cz - 11, Seed) % 9) - 4;
                if (_climate.GetNoise2D(tx, tz) < -0.28f || _climate.GetNoise2D(tx, tz) > 0.38f) continue;
                int h = TerrainHeight(tx, tz);
                int trunk = 4 + (int)(Hash(tx, tz, Seed) % 3);
                if (p.X == tx && p.Z == tz && p.Y > h && p.Y <= h + trunk) return Log;
                int dy = p.Y - h - trunk;
                if (dy < 0 || dy > 3) continue;
                int radius = dy == 3 ? 1 : 2;
                if (Math.Abs(p.X - tx) + Math.Abs(p.Z - tz) <= radius && !(p.X == tx && p.Z == tz && dy < 2)) return Leaves;
            }
        return null;
    }

    private static uint Hash(int x, int z, uint seed)
    {
        uint h = seed ^ unchecked((uint)x * 0x9E3779B9u) ^ unchecked((uint)z * 0x85EBCA6Bu);
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return h;
    }

    public void SetBlock(Vector3I position, byte? block)
    {
        if (position.Y < 0 || position.Y > 52) return;
        _edits[position] = block;
        int cx = Mathf.FloorToInt(position.X / (float)ChunkSize), cz = Mathf.FloorToInt(position.Z / (float)ChunkSize);
        MarkDirty(new Vector2I(cx, cz));
        int lx = position.X - cx * ChunkSize, lz = position.Z - cz * ChunkSize;
        if (lx == 0) MarkDirty(new Vector2I(cx - 1, cz));
        if (lx == ChunkSize - 1) MarkDirty(new Vector2I(cx + 1, cz));
        if (lz == 0) MarkDirty(new Vector2I(cx, cz - 1));
        if (lz == ChunkSize - 1) MarkDirty(new Vector2I(cx, cz + 1));
        _saved = false;
    }

    private void MarkDirty(Vector2I coordinate)
    {
        if (_chunks.ContainsKey(coordinate)) _dirty.Add(coordinate);
    }

    private void Save()
    {
        if (_saved || Seed == 0) return;
        SaveStore.Save(Seed, _edits, _player.Inventory, _droppedItems.Where(item => IsInstanceValid(item)).Select(item => new SaveStore.DroppedItemData
        {
            Item = item.Item, Count = item.Count,
            X = item.SavePosition.X, Y = item.SavePosition.Y, Z = item.SavePosition.Z
        }), _player.EquippedTool, _player.ToolDurability, _player.Health, _worldTimeSeconds);
        _saved = true;
    }

    public void SpawnDroppedItem(Vector3 position, byte item, int count)
    {
        if (count <= 0) return;
        var dropped = new DroppedItem { World = this, Position = position, Item = item, Count = count };
        _droppedItems.Add(dropped);
        AddChild(dropped);
        _saved = false;
    }

    public void MarkSaveDirty() => _saved = false;

    public bool IsPlayerNear(DroppedItem item, float distance) =>
        _player is not null && IsInstanceValid(_player) &&
        item.GlobalPosition.DistanceTo(_player.GlobalPosition + Vector3.Up * 0.55f) <= distance;

    public bool TryCollectDroppedItem(DroppedItem item)
    {
        if (!IsInstanceValid(item) || !IsPlayerNear(item, 1.35f)) return false;
        int accepted = _player.AddItems(item.Item, item.Count);
        if (accepted <= 0) return false;
        item.Count -= accepted;
        _saved = false;
        if (item.Count == 0)
        {
            _droppedItems.Remove(item);
            item.QueueFree();
        }
        _player.SetActionFeedback($"Coletou {PlayerController.GetItemDisplayName(item.Item)} x{accepted}");
        return true;
    }

    public void SetItemPickupFeedback(string message)
    {
        if (_player is not null && IsInstanceValid(_player)) _player.SetActionFeedback(message);
    }

    public void PlayerTakeDamage(int amount)
    {
        if (_player is not null && IsInstanceValid(_player)) _player.TakeDamage(amount);
    }

    public bool TryPlayerAttack() => _player is not null && IsInstanceValid(_player) && _player.TryStartAttack();
    public bool TryUseHealingGel() => _player is not null && IsInstanceValid(_player) && _player.TryUseHealingGel();

    public bool TryHitHostile()
    {
        HostileCreature? target = null;
        float nearest = 2.35f;
        Vector3 forward = -_player.GlobalTransform.Basis.Z;
        foreach (var node in GetTree().GetNodesInGroup("hostiles"))
        {
            if (node is not HostileCreature hostile || !IsInstanceValid(hostile)) continue;
            Vector3 offset = hostile.GlobalPosition + Vector3.Up * 0.5f - (_player.GlobalPosition + Vector3.Up * 0.6f);
            float distance = offset.Length();
            if (distance > nearest || distance < 0.01f || forward.Dot(offset.Normalized()) < 0.35f) continue;
            nearest = distance;
            target = hostile;
        }
        if (target is null)
        {
            _player.SetActionFeedback("Golpe no ar");
            return false;
        }
        target.TakeHit(1);
        _player.SetActionFeedback("Acertou a criatura sombria");
        return true;
    }

    public void OnHostileDefeated(HostileCreature hostile)
    {
        SpawnDroppedItem(hostile.GlobalPosition + Vector3.Up * 0.35f, SlimeGel, 1);
    }

    private void SpawnHostileCreatures()
    {
        Vector2I[] offsets = [new(18, 0), new(-18, 0), new(0, 18), new(0, -18), new(14, 14), new(-14, -14)];
        int spawned = 0;
        int start = (int)(Seed % (uint)offsets.Length);
        for (int index = 0; index < offsets.Length && spawned < 2; index++)
        {
            Vector2I point = _spawnPoint + offsets[(start + index) % offsets.Length];
            if (!IsSpawnClear(point.X, point.Y)) continue;
            var enemy = new HostileCreature
            {
                World = this,
                Position = new Vector3(point.X + 0.5f, TerrainHeight(point.X, point.Y) + 1, point.Y + 0.5f),
                WanderSeed = Seed ^ unchecked((uint)(index + 1) * 0x9E3779B9u)
            };
            AddChild(enemy);
            spawned++;
        }
    }

    private void CreateEnvironment()
    {
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("b8d1d8"),
            AmbientLightEnergy = 0.7f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic
        };
        _skyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color("3976a7"), SkyHorizonColor = new Color("c8d8cb"), GroundBottomColor = new Color("253342"), GroundHorizonColor = new Color("b9c9b5") };
        _environment.Sky = new Sky { SkyMaterial = _skyMaterial };
        AddChild(new WorldEnvironment { Environment = _environment });
        _sun = new DirectionalLight3D { Rotation = new Vector3(Mathf.DegToRad(-48), Mathf.DegToRad(32), 0), LightEnergy = 1.3f, ShadowEnabled = true };
        AddChild(_sun);
    }

    private void UpdateDayNight()
    {
        double phase = (_worldTimeSeconds / DayCycleSeconds + 0.25) % 1.0;
        double angle = phase * Math.PI * 2.0;
        float elevation = (float)Math.Sin(angle);
        float daylight = Mathf.SmoothStep(-0.16f, 0.14f, elevation);
        IsNight = elevation < -0.12f;
        float elevationAngle = Mathf.Asin(Mathf.Clamp(elevation, -1f, 1f));
        _sun.Rotation = new Vector3(-elevationAngle, (float)(phase * Mathf.Tau), 0);
        _sun.LightEnergy = Mathf.Lerp(0.035f, 1.3f, daylight);
        _environment.AmbientLightColor = new Color("263550").Lerp(new Color("b8d1d8"), daylight);
        _environment.AmbientLightEnergy = Mathf.Lerp(0.22f, 0.7f, daylight);
        _skyMaterial.SkyTopColor = new Color("101a36").Lerp(new Color("3976a7"), daylight);
        _skyMaterial.SkyHorizonColor = new Color("493b5b").Lerp(new Color("c8d8cb"), daylight);
        _skyMaterial.GroundBottomColor = new Color("111827").Lerp(new Color("253342"), daylight);
        _skyMaterial.GroundHorizonColor = new Color("4a4056").Lerp(new Color("b9c9b5"), daylight);
    }

    private string ClockText
    {
        get
        {
            double phase = (_worldTimeSeconds / DayCycleSeconds + 0.25) % 1.0;
            int minuteOfDay = (int)(phase * 24.0 * 60.0);
            return $"Dia {1 + (int)(_worldTimeSeconds / DayCycleSeconds)} • {minuteOfDay / 60:00}:{minuteOfDay % 60:00}";
        }
    }

    private StandardMaterial3D CreateTerrainMaterial()
    {
        const int tileSize = 16, tileCount = AtlasTileCount;
        Color[] palette = [new("68a84b"), new("886143"), new("777f83"), new("dfc77f"), new("e5edf0"), new("9a7145"), new("4b8e50"), new("b48343"), new("886143")];
        var image = Image.CreateEmpty(tileSize * tileCount, tileSize, false, Image.Format.Rgba8);
        uint state = Seed == 0 ? 1 : Seed;
        for (int tile = 0; tile < tileCount; tile++)
            for (int y = 0; y < tileSize; y++)
                for (int x = 0; x < tileSize; x++)
                {
                    state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                    float shade = ((int)(state % 43) - 21) / 255f;
                    if (tile == 5 && (x + (state % 3)) % 5 == 0) shade -= 0.12f;
                    if (tile == 6 && state % 7 == 0) shade -= 0.08f;
                    if (tile == 7 && (x + y) % 6 == 0) shade += 0.12f;
                    Color c = tile == 8 && y < 5 ? palette[0] : palette[tile];
                    image.SetPixel(tile * tileSize + x, y, new Color(Mathf.Clamp(c.R + shade, 0, 1), Mathf.Clamp(c.G + shade, 0, 1), Mathf.Clamp(c.B + shade, 0, 1)));
                }
        var texture = ImageTexture.CreateFromImage(image);
        return new StandardMaterial3D { AlbedoTexture = texture, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1f };
    }

    private void CreatePlayer()
    {
        _spawnPoint = FindSpawn();
        var coordinate = new Vector2I(Mathf.FloorToInt(_spawnPoint.X / (float)ChunkSize), Mathf.FloorToInt(_spawnPoint.Y / (float)ChunkSize));
        var initialChunk = new VoxelChunk { Coordinate = coordinate, World = this };
        AddChild(initialChunk);
        initialChunk.Rebuild();
        _chunks[coordinate] = initialChunk;
        _player = new PlayerController { World = this, Position = new Vector3(_spawnPoint.X, TerrainHeight(_spawnPoint.X, _spawnPoint.Y) + 1.1f, _spawnPoint.Y) };
        AddChild(_player);
        if (LoadExisting)
        {
            _player.LoadInventory(SaveStore.LoadInventory(Seed));
            var toolState = SaveStore.LoadToolState(Seed);
            _player.LoadToolState(toolState.EquippedTool, toolState.Durability);
            _player.LoadHealth(SaveStore.LoadPlayerHealth(Seed));
        }
    }

    private Vector2I FindSpawn()
    {
        Vector2I best = Vector2I.Zero;
        int bestScore = int.MaxValue;
        for (int x = -32; x <= 32; x += 2)
            for (int z = -32; z <= 32; z += 2)
            {
                if (!IsSpawnClear(x, z)) continue;
                int center = TerrainHeight(x, z);
                int east = TerrainHeight(x + 2, z), west = TerrainHeight(x - 2, z);
                int north = TerrainHeight(x, z - 2), south = TerrainHeight(x, z + 2);
                int slope = Math.Max(Math.Max(Math.Abs(center - east), Math.Abs(center - west)), Math.Max(Math.Abs(center - north), Math.Abs(center - south)));
                int localMin = center, localMax = center;
                for (int dx = -4; dx <= 4; dx += 2)
                    for (int dz = -4; dz <= 4; dz += 2)
                    {
                        int height = TerrainHeight(x + dx, z + dz);
                        localMin = Math.Min(localMin, height);
                        localMax = Math.Max(localMax, height);
                    }
                int roughness = localMax - localMin;
                if (roughness > 4) continue;
                float climate = _climate.GetNoise2D(x, z);
                int biomePenalty = climate < -0.28f || climate > 0.38f ? 120 : 0;
                int score = roughness * 45 + slope * 40 + biomePenalty + Math.Abs(center - 22);
                if (score < bestScore) { bestScore = score; best = new Vector2I(x, z); }
            }
        return best;
    }

    private bool IsSpawnClear(int x, int z)
    {
        int ground = TerrainHeight(x, z);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                for (int y = ground + 1; y <= ground + 2; y++)
                {
                    byte? block = GetBlock(new Vector3I(x + dx, y, z + dz));
                    if (block == Log || block == Leaves) return false;
                }
        return true;
    }

    private void CreateInterface()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _crosshair = new Label { Text = "+", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _crosshair.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _crosshair.AddThemeFontSizeOverride("font_size", 26);
        _crosshair.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.88f));
        layer.AddChild(_crosshair);

        _hud = new Label { Position = new Vector2(18, 18), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.AddThemeFontSizeOverride("font_size", 15);
        _hud.AddThemeColorOverride("font_color", new Color("f7f6e9"));
        layer.AddChild(_hud);

        _hotbar = new Label { Text = _player.HotbarText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _hotbar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _hotbar.OffsetTop = -48;
        _hotbar.AddThemeFontSizeOverride("font_size", 16);
        _hotbar.AddThemeColorOverride("font_color", new Color("f3e9ca"));
        layer.AddChild(_hotbar);

        var pause = new Button { Text = "PAUSAR", AnchorLeft = 1, AnchorRight = 1, OffsetLeft = -184, OffsetRight = -18, OffsetTop = 18, OffsetBottom = 58 };
        pause.Pressed += TogglePause;
        layer.AddChild(pause);

        _pauseOverlay = new ColorRect { Color = new Color(0.025f, 0.045f, 0.055f, 0.92f), Visible = false, ProcessMode = Node.ProcessModeEnum.Always };
        _pauseOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_pauseOverlay);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _pauseOverlay.AddChild(center);
        var buttons = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 12);
        center.AddChild(buttons);
        var title = new Label { Text = "JOGO PAUSADO", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", new Color("b9f2a2"));
        buttons.AddChild(title);
        var resume = new Button { Text = "CONTINUAR", CustomMinimumSize = new Vector2(300, 44) };
        resume.Pressed += TogglePause;
        buttons.AddChild(resume);
        var saveExit = new Button { Text = "SALVAR E VOLTAR AO MENU", CustomMinimumSize = new Vector2(300, 44) };
        saveExit.Pressed += SaveAndExit;
        buttons.AddChild(saveExit);

        _inventoryOverlay = new ColorRect { Color = new Color(0.015f, 0.035f, 0.05f, 0.76f), Visible = false, ProcessMode = Node.ProcessModeEnum.Always };
        _inventoryOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_inventoryOverlay);
        var inventoryCenter = new CenterContainer();
        inventoryCenter.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _inventoryOverlay.AddChild(inventoryCenter);
        var inventoryPanel = new PanelContainer { CustomMinimumSize = new Vector2(700, 0) };
        inventoryPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("152932"), CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16,
            CornerRadiusBottomLeft = 16, CornerRadiusBottomRight = 16,
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 24, ContentMarginBottom = 24
        });
        inventoryCenter.AddChild(inventoryPanel);
        var inventoryLayout = new VBoxContainer();
        inventoryLayout.AddThemeConstantOverride("separation", 16);
        inventoryPanel.AddChild(inventoryLayout);
        var inventoryTitle = new Label { Text = "INVENTÁRIO", HorizontalAlignment = HorizontalAlignment.Center };
        inventoryTitle.AddThemeFontSizeOverride("font_size", 28);
        inventoryTitle.AddThemeColorOverride("font_color", new Color("b9f2a2"));
        inventoryLayout.AddChild(inventoryTitle);
        var inventoryHint = new Label { Text = "Escolha um bloco para equipar • E ou Esc fecha", HorizontalAlignment = HorizontalAlignment.Center };
        inventoryHint.AddThemeColorOverride("font_color", new Color("c9d6d9"));
        inventoryLayout.AddChild(inventoryHint);
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        inventoryLayout.AddChild(grid);
        for (int slot = 0; slot < PlayerController.HotbarSlotCount; slot++)
        {
            int selectedSlot = slot;
            var itemButton = new Button { CustomMinimumSize = new Vector2(150, 58), FocusMode = Control.FocusModeEnum.All };
            itemButton.Pressed += () => SelectInventorySlot(selectedSlot);
            _inventoryButtons.Add(itemButton);
            grid.AddChild(itemButton);
        }
        _inventoryResources = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _inventoryResources.AddThemeColorOverride("font_color", new Color("c9d6d9"));
        inventoryLayout.AddChild(_inventoryResources);
        _equipToolButton = new Button { CustomMinimumSize = new Vector2(500, 46), FocusMode = Control.FocusModeEnum.All };
        _equipToolButton.Pressed += TogglePickaxeEquipment;
        inventoryLayout.AddChild(_equipToolButton);
        RefreshInventoryUi();

        _craftingOverlay = new ColorRect { Color = new Color(0.015f, 0.035f, 0.05f, 0.8f), Visible = false, ProcessMode = Node.ProcessModeEnum.Always };
        _craftingOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_craftingOverlay);
        var craftingCenter = new CenterContainer();
        craftingCenter.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _craftingOverlay.AddChild(craftingCenter);
        var craftingPanel = new PanelContainer { CustomMinimumSize = new Vector2(680, 0) };
        craftingPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("152932"), CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16,
            CornerRadiusBottomLeft = 16, CornerRadiusBottomRight = 16,
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 24, ContentMarginBottom = 24
        });
        craftingCenter.AddChild(craftingPanel);
        var craftingLayout = new VBoxContainer();
        craftingLayout.AddThemeConstantOverride("separation", 12);
        craftingPanel.AddChild(craftingLayout);
        var craftingTitle = new Label { Text = "RECEITAS", HorizontalAlignment = HorizontalAlignment.Center };
        craftingTitle.AddThemeFontSizeOverride("font_size", 28);
        craftingTitle.AddThemeColorOverride("font_color", new Color("b9f2a2"));
        craftingLayout.AddChild(craftingTitle);
        var craftingHint = new Label { Text = "C ou Esc fecha", HorizontalAlignment = HorizontalAlignment.Center };
        craftingHint.AddThemeColorOverride("font_color", new Color("c9d6d9"));
        craftingLayout.AddChild(craftingHint);
        for (int recipe = 0; recipe < 3; recipe++)
        {
            int recipeIndex = recipe;
            var recipeButton = new Button { CustomMinimumSize = new Vector2(620, 54), FocusMode = Control.FocusModeEnum.All };
            recipeButton.Pressed += () => CraftRecipe(recipeIndex);
            _craftingButtons.Add(recipeButton);
            craftingLayout.AddChild(recipeButton);
        }
        _craftingHint = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _craftingHint.AddThemeColorOverride("font_color", new Color("f3d79b"));
        craftingLayout.AddChild(_craftingHint);
        RefreshCraftingUi();
    }

    private void UpdateHud()
    {
        _hud.Text = $"LUMICRAFT  |  SEED {Seed}  •  {ClockText}\nPosição: {Mathf.FloorToInt(_player.GlobalPosition.X)}, {Mathf.FloorToInt(_player.GlobalPosition.Y)}, {Mathf.FloorToInt(_player.GlobalPosition.Z)}\n{_player.HealthHud}  •  Bloco: {_player.SelectedBlockName} x{_player.SelectedCount}\nFerramenta: {_player.EquippedToolHud}\nChunks: {_chunks.Count}  •  criaturas: {GetTree().GetNodesInGroup("creatures").Count}\n{_player.AimStatus}  •  Mouse: {(Input.MouseMode == Input.MouseModeEnum.Captured ? "capturado" : "visível")}  •  {_player.ActionFeedback}";
        _hotbar.Text = _player.HotbarText;
    }

    public void TogglePause()
    {
        if (_inventoryOverlay.Visible || _craftingOverlay.Visible)
        {
            ClosePanels();
            return;
        }
        bool pause = !_pauseOverlay.Visible;
        _pauseOverlay.Visible = pause;
        GetTree().Paused = pause;
        Input.MouseMode = pause ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    public void ToggleInventory()
    {
        if (_pauseOverlay.Visible || _craftingOverlay.Visible) return;
        bool open = !_inventoryOverlay.Visible;
        _inventoryOverlay.Visible = open;
        if (open) RefreshInventoryUi();
        GetTree().Paused = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void CloseInventory()
    {
        _inventoryOverlay.Visible = false;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void ToggleCrafting()
    {
        if (_pauseOverlay.Visible || _inventoryOverlay.Visible) return;
        bool open = !_craftingOverlay.Visible;
        _craftingOverlay.Visible = open;
        if (open) RefreshCraftingUi();
        GetTree().Paused = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void ClosePanels()
    {
        _inventoryOverlay.Visible = false;
        _craftingOverlay.Visible = false;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SelectInventorySlot(int slot)
    {
        _player.SelectHotbarSlot(slot);
        CloseInventory();
        UpdateHud();
    }

    private void RefreshInventoryUi()
    {
        for (int slot = 0; slot < _inventoryButtons.Count; slot++)
        {
            string marker = _player.IsHotbarSlotSelected(slot) ? "✓ " : "";
            _inventoryButtons[slot].Text = $"{marker}{slot + 1}  {_player.GetHotbarEntryName(slot)}\n{_player.GetHotbarEntryCount(slot)} / 64";
        }
        _inventoryResources.Text = _player.OtherItemsText;
        _equipToolButton.Text = _player.ToolEquipmentText + " • clicar para alternar";
        _equipToolButton.Disabled = _player.Inventory.GetValueOrDefault(VoxelWorld.StonePickaxe) <= 0 && _player.EquippedTool != VoxelWorld.StonePickaxe;
    }

    private void TogglePickaxeEquipment()
    {
        _player.ToggleStonePickaxe();
        RefreshInventoryUi();
        UpdateHud();
    }

    private void CraftRecipe(int recipe)
    {
        bool crafted = _player.TryCraft(recipe);
        _craftingHint.Text = crafted ? $"Feito: {PlayerController.GetRecipeResultName(recipe)}" : "Faltam materiais ou a pilha de saída está cheia.";
        RefreshCraftingUi();
        UpdateHud();
    }

    private void RefreshCraftingUi()
    {
        for (int recipe = 0; recipe < _craftingButtons.Count; recipe++)
        {
            _craftingButtons[recipe].Text = PlayerController.GetRecipeText(recipe, _player.Inventory);
            _craftingButtons[recipe].Disabled = !_player.CanCraft(recipe);
        }
    }

    private void SpawnCreatures()
    {
        int minX = Mathf.FloorToInt(_spawnPoint.X / (float)ChunkSize) * ChunkSize;
        int minZ = Mathf.FloorToInt(_spawnPoint.Y / (float)ChunkSize) * ChunkSize;
        var occupied = new List<Vector2I>();
        for (int x = minX + 1; x <= minX + 14 && occupied.Count < 6; x += 3)
            for (int z = minZ + 1; z <= minZ + 14 && occupied.Count < 6; z += 3)
        {
            var point = new Vector2I(x, z);
            if (!IsSpawnClear(x, z) || point.DistanceSquaredTo(_spawnPoint) < 16 || occupied.Any(other => point.DistanceSquaredTo(other) < 25)) continue;
            occupied.Add(point);
            int index = occupied.Count;
            var sheep = new WanderingCreature { World = this, Position = new Vector3(x, TerrainHeight(x, z) + 1, z), WanderSeed = unchecked(Seed + (uint)index * 7919) };
            AddChild(sheep);
        }
    }

    public void SaveAndExit()
    {
        Save();
        ReturnToMenu?.Invoke();
    }
}
