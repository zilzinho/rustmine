using Godot;

namespace LumiCraft;

public partial class PlayerController : CharacterBody3D
{
    private sealed record RecipeDefinition((byte Item, int Count)[] Ingredients, byte Result, int ResultCount);

    public VoxelWorld World { get; set; } = null!;
    private Camera3D _camera = null!;
    private RayCast3D _ray = null!;
    private float _pitch = -0.22f;
    private static readonly byte[] HotbarBlocks = [VoxelWorld.Grass, VoxelWorld.Dirt, VoxelWorld.Stone, VoxelWorld.Sand, VoxelWorld.Snow, VoxelWorld.Ore, VoxelWorld.Log, VoxelWorld.Leaves];
    public const int HotbarSlotCount = 8;
    public const int StonePickaxeMaxDurability = 64;
    public const int MaxHealth = 100;
    private int _health = MaxHealth;
    private float _attackCooldown;
    private float _damageCooldown;
    private readonly Dictionary<byte, int> _inventory = [];
    private byte _equippedTool;
    private int _toolDurability;
    private int _selectedSlot;
    private bool _groundedLastFrame;
    private bool _mineHeld;
    private Vector3I? _breakingBlock;
    private float _breakProgress;
    private float _tapMiningCredit;
    private Node3D _toolVisual = null!;
    public string ActionFeedback { get; private set; } = "Mira livre";

    public override void _Ready()
    {
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.34f, Height = 1.8f } });
        var pivot = new Node3D { Position = new Vector3(0, 0.62f, 0) };
        AddChild(pivot);
        _camera = new Camera3D { Current = true, Fov = 78, Near = 0.06f };
        _camera.Rotation = new Vector3(_pitch, 0, 0);
        pivot.AddChild(_camera);
        _ray = new RayCast3D { TargetPosition = new Vector3(0, 0, -10), CollisionMask = 1, Enabled = true, CollideWithAreas = false };
        _ray.AddException(this);
        _camera.AddChild(_ray);
        var hand = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.10f, 0.16f) }, Position = new Vector3(0.36f, -0.35f, -0.42f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        hand.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("d49466"), Roughness = 1 };
        _camera.AddChild(hand);
        _toolVisual = new Node3D { Position = new Vector3(0.42f, -0.32f, -0.48f), Rotation = new Vector3(0.3f, -0.45f, 0.35f), Visible = false };
        _toolVisual.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.075f, 0.42f, 0.075f) },
            Position = new Vector3(0, -0.1f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("9b7046"), Roughness = 1 }
        });
        _toolVisual.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.11f, 0.13f) },
            Position = new Vector3(0.02f, 0.12f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("aeb9bb"), Metallic = 0.12f, Roughness = 0.78f
            }
        });
        _camera.AddChild(_toolVisual);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured && @event is InputEventMouseMotion motion)
        {
            RotateY(-motion.Relative.X * 0.0024f);
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * 0.0024f, -1.52f, 1.52f);
            _camera.Rotation = new Vector3(_pitch, 0, 0);
        }
        if (@event is InputEventMouseButton mouse && mouse.ButtonIndex == MouseButton.Left)
        {
            _mineHeld = mouse.Pressed;
            if (!mouse.Pressed) return;
            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                ActionFeedback = "Mouse capturado";
                GetViewport().SetInputAsHandled();
                return;
            }
            GetViewport().SetInputAsHandled();
        }
        if (@event is InputEventMouseButton rightMouse && rightMouse.Pressed && rightMouse.ButtonIndex == MouseButton.Right)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                ActionFeedback = "Mouse capturado";
                GetViewport().SetInputAsHandled();
                return;
            }
            Place();
        }
        if (@event is InputEventKey key && key.Keycode == Key.F)
        {
            if (!key.Pressed) { _mineHeld = false; return; }
            if (key.Echo) return;
            if (Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                _mineHeld = true;
                _tapMiningCredit += 0.2f;
            }
        }
        if (@event is InputEventKey keyAction && keyAction.Pressed && !keyAction.Echo)
        {
            if (Input.MouseMode == Input.MouseModeEnum.Captured && keyAction.Keycode == Key.R) Place();
            int slot = keyAction.Keycode switch
            {
                Key.Key1 => 0, Key.Key2 => 1, Key.Key3 => 2, Key.Key4 => 3,
                Key.Key5 => 4, Key.Key6 => 5, Key.Key7 => 6, Key.Key8 => 7,
                _ => -1
            };
            if (slot >= 0) _selectedSlot = slot;
        }
    }

    public override void _Process(double delta)
    {
        _attackCooldown = Math.Max(0, _attackCooldown - (float)delta);
        _damageCooldown = Math.Max(0, _damageCooldown - (float)delta);
        if (Input.MouseMode != Input.MouseModeEnum.Captured || GetTree().Paused)
        {
            _mineHeld = false;
            _tapMiningCredit = 0;
            return;
        }

        bool tapCredit = _tapMiningCredit > 0;
        if (!_mineHeld && !tapCredit) return;
        if (!TryGetHitBlock(out var position, out _))
        {
            ResetMining("Mira livre");
            _tapMiningCredit = 0;
            return;
        }

        byte block = World.GetBlock(position)!.Value;
        if (_breakingBlock != position)
        {
            _breakingBlock = position;
            _breakProgress = 0;
        }
        float work = _mineHeld ? (float)delta : 0f;
        work += Math.Min(_tapMiningCredit, 0.2f);
        _tapMiningCredit = Math.Max(0, _tapMiningCredit - 0.2f);
        _breakProgress += work;

        float required = block switch
        {
            VoxelWorld.Stone => 1.1f,
            VoxelWorld.Ore => 1.4f,
            VoxelWorld.Log => 0.55f,
            _ => 0.35f
        };
        bool pickaxeApplies = block is VoxelWorld.Stone or VoxelWorld.Ore;
        bool pickaxeActive = pickaxeApplies && _equippedTool == VoxelWorld.StonePickaxe && _toolDurability > 0;
        if (pickaxeActive) required *= 0.3f;
        if (_breakProgress >= required)
        {
            CollectBlock(position, block);
            if (pickaxeActive) DamageEquippedTool();
            _breakingBlock = null;
            _breakProgress = 0;
        }
        else
        {
            int percent = Mathf.Clamp(Mathf.RoundToInt(_breakProgress / required * 100), 0, 99);
            ActionFeedback = $"Minerando {ShortName(block)}: {percent}%";
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        bool active = Input.MouseMode == Input.MouseModeEnum.Captured;
        Vector3 velocity = Velocity;
        if (!IsOnFloor()) velocity.Y -= 24f * (float)delta;
        else if (!_groundedLastFrame) velocity.Y = 0;
        if (active)
        {
            Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
            Vector3 direction = (Transform.Basis * new Vector3(input.X, 0, input.Y)).Normalized();
            float speed = Input.IsKeyPressed(Key.Shift) ? 7.4f : 5.2f;
            velocity.X = direction.X * speed;
            velocity.Z = direction.Z * speed;
            if (Input.IsActionJustPressed("jump") && IsOnFloor()) velocity.Y = 8.2f;
        }
        else
        {
            velocity.X = Mathf.MoveToward(velocity.X, 0, 20f * (float)delta);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0, 20f * (float)delta);
        }
        Velocity = velocity;
        MoveAndSlide();
        _groundedLastFrame = IsOnFloor();
        if (GlobalPosition.Y < -20) GlobalPosition = new Vector3(GlobalPosition.X, World.TerrainHeight(Mathf.RoundToInt(GlobalPosition.X), Mathf.RoundToInt(GlobalPosition.Z)) + 5, GlobalPosition.Z);
    }

    private byte SelectedBlock => HotbarBlocks[_selectedSlot];
    public IReadOnlyDictionary<byte, int> Inventory => _inventory;
    public int Health => _health;
    public string HealthHud => $"Vida {_health}/{MaxHealth}";
    public byte EquippedTool => _equippedTool;
    public int ToolDurability => _toolDurability;
    public string ToolEquipmentText => _equippedTool == VoxelWorld.StonePickaxe && _toolDurability > 0
        ? $"Picareta de pedra equipada • Durabilidade {_toolDurability}/{StonePickaxeMaxDurability}"
        : $"Picareta de pedra: {_inventory.GetValueOrDefault(VoxelWorld.StonePickaxe)} no inventário • não equipada";
    public string EquippedToolHud => _equippedTool == VoxelWorld.StonePickaxe && _toolDurability > 0
        ? $"Picareta de pedra {_toolDurability}/{StonePickaxeMaxDurability}"
        : "Sem ferramenta equipada";
    public int SelectedCount => _inventory.GetValueOrDefault(SelectedBlock);
    public string SelectedBlockName => SelectedName(SelectedBlock);

    private static string SelectedName(byte block) => block switch
    {
        VoxelWorld.Grass => "Grama", VoxelWorld.Dirt => "Terra", VoxelWorld.Stone => "Pedra",
        VoxelWorld.Sand => "Areia", VoxelWorld.Snow => "Neve", VoxelWorld.Ore => "Minério",
        VoxelWorld.Log => "Tronco", VoxelWorld.Leaves => "Folhas", _ => "Bloco"
    };

    public string HotbarText => string.Join("  ", HotbarBlocks.Select((block, index) =>
        $"[{index + 1} {ShortName(block)}:{_inventory.GetValueOrDefault(block)}]"));

    public string GetHotbarEntryName(int slot) => SelectedName(HotbarBlocks[slot]);
    public int GetHotbarEntryCount(int slot) => _inventory.GetValueOrDefault(HotbarBlocks[slot]);
    public bool IsHotbarSlotSelected(int slot) => slot == _selectedSlot;
    public void SelectHotbarSlot(int slot)
    {
        if (slot >= 0 && slot < HotbarBlocks.Length) _selectedSlot = slot;
    }

    private static RecipeDefinition? GetRecipe(int recipe) => recipe switch
    {
        0 => new RecipeDefinition([(VoxelWorld.Log, 1)], VoxelWorld.Planks, 4),
        1 => new RecipeDefinition([(VoxelWorld.Planks, 2)], VoxelWorld.Sticks, 4),
        2 => new RecipeDefinition([(VoxelWorld.Stone, 3), (VoxelWorld.Sticks, 2)], VoxelWorld.StonePickaxe, 1),
        _ => null
    };

    public bool CanCraft(int recipe)
    {
        var definition = GetRecipe(recipe);
        if (definition is null || _inventory.GetValueOrDefault(definition.Result) + definition.ResultCount > 64) return false;
        return definition.Ingredients.All(item => _inventory.GetValueOrDefault(item.Item) >= item.Count);
    }

    public bool TryCraft(int recipe)
    {
        var definition = GetRecipe(recipe);
        if (definition is null || !CanCraft(recipe)) return false;
        foreach (var item in definition.Ingredients)
        {
            int remaining = _inventory[item.Item] - item.Count;
            if (remaining == 0) _inventory.Remove(item.Item);
            else _inventory[item.Item] = remaining;
        }
        _inventory[definition.Result] = _inventory.GetValueOrDefault(definition.Result) + definition.ResultCount;
        World.MarkSaveDirty();
        return true;
    }

    public bool ToggleStonePickaxe()
    {
        if (_equippedTool == VoxelWorld.StonePickaxe)
        {
            _equippedTool = 0;
            _toolVisual.Visible = false;
            World.MarkSaveDirty();
            ActionFeedback = "Picareta guardada";
            return true;
        }
        if (_inventory.GetValueOrDefault(VoxelWorld.StonePickaxe) <= 0) return false;
        if (_toolDurability <= 0) _toolDurability = StonePickaxeMaxDurability;
        _equippedTool = VoxelWorld.StonePickaxe;
        _toolVisual.Visible = true;
        World.MarkSaveDirty();
        ActionFeedback = $"Picareta equipada ({_toolDurability}/{StonePickaxeMaxDurability})";
        return true;
    }

    private void DamageEquippedTool()
    {
        _toolDurability = Math.Max(0, _toolDurability - 1);
        if (_toolDurability == 0)
        {
            int tools = _inventory.GetValueOrDefault(VoxelWorld.StonePickaxe) - 1;
            if (tools > 0) _inventory[VoxelWorld.StonePickaxe] = tools;
            else _inventory.Remove(VoxelWorld.StonePickaxe);
            _equippedTool = 0;
            _toolVisual.Visible = false;
            ActionFeedback = "A picareta quebrou; fabrique outra para continuar";
        }
        World.MarkSaveDirty();
    }

    public static string GetRecipeResultName(int recipe) => GetRecipe(recipe) is { } definition ? ItemName(definition.Result) : "item";

    public static string GetRecipeText(int recipe, IReadOnlyDictionary<byte, int> inventory)
    {
        var definition = GetRecipe(recipe);
        if (definition is null) return "Receita desconhecida";
        string ingredients = string.Join(" + ", definition.Ingredients.Select(item =>
            $"{item.Count} {ItemName(item.Item)} ({inventory.GetValueOrDefault(item.Item)})"));
        return $"{ingredients}   →   {definition.ResultCount} {ItemName(definition.Result)}";
    }

    public string OtherItemsText => $"Outros itens: Tábuas {_inventory.GetValueOrDefault(VoxelWorld.Planks)}   •   Gravetos {_inventory.GetValueOrDefault(VoxelWorld.Sticks)}   •   Gel curativo {_inventory.GetValueOrDefault(VoxelWorld.SlimeGel)}   •   Picareta de pedra {_inventory.GetValueOrDefault(VoxelWorld.StonePickaxe)}";
    public static string GetItemDisplayName(byte item) => ItemName(item);
    public void SetActionFeedback(string message) => ActionFeedback = message;

    public void LoadInventory(IReadOnlyDictionary<byte, int> inventory)
    {
        _inventory.Clear();
        foreach (var pair in inventory)
            if (pair.Value > 0) _inventory[pair.Key] = Math.Min(64, pair.Value);
    }

    public void LoadToolState(byte equippedTool, int durability)
    {
        bool ownsPickaxe = _inventory.GetValueOrDefault(VoxelWorld.StonePickaxe) > 0;
        _equippedTool = equippedTool == VoxelWorld.StonePickaxe && ownsPickaxe ? equippedTool : (byte)0;
        _toolDurability = ownsPickaxe ? Math.Clamp(durability, 0, StonePickaxeMaxDurability) : 0;
        if (_equippedTool != 0 && _toolDurability == 0) _equippedTool = 0;
        if (_toolVisual is not null) _toolVisual.Visible = _equippedTool != 0;
    }

    public void LoadHealth(int health) => _health = Math.Clamp(health, 1, MaxHealth);

    public bool TryStartAttack()
    {
        if (_attackCooldown > 0 || Input.MouseMode != Input.MouseModeEnum.Captured || GetTree().Paused) return false;
        _attackCooldown = 0.42f;
        return World.TryHitHostile();
    }

    public bool TryUseHealingGel()
    {
        if (Input.MouseMode != Input.MouseModeEnum.Captured || GetTree().Paused) return false;
        int gel = _inventory.GetValueOrDefault(VoxelWorld.SlimeGel);
        if (gel <= 0)
        {
            ActionFeedback = "Você não tem gel curativo";
            return false;
        }
        if (_health >= MaxHealth)
        {
            ActionFeedback = "Sua vida já está cheia";
            return false;
        }
        if (gel == 1) _inventory.Remove(VoxelWorld.SlimeGel);
        else _inventory[VoxelWorld.SlimeGel] = gel - 1;
        int restored = Math.Min(25, MaxHealth - _health);
        _health += restored;
        World.MarkSaveDirty();
        ActionFeedback = $"Usou gel curativo: +{restored} de vida";
        return true;
    }

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || _damageCooldown > 0 || GetTree().Paused) return;
        _damageCooldown = 0.85f;
        _health = Math.Max(0, _health - amount);
        World.MarkSaveDirty();
        if (_health == 0)
        {
            _health = 60;
            GlobalPosition = new Vector3(World.SpawnPosition.X, World.TerrainHeight(World.SpawnPosition.X, World.SpawnPosition.Y) + 1.1f, World.SpawnPosition.Y);
            Velocity = Vector3.Zero;
            ActionFeedback = "Você foi derrubado e voltou ao ponto inicial com 60 de vida";
        }
        else ActionFeedback = $"Recebeu {amount} de dano";
    }

    public int AddItems(byte item, int amount)
    {
        int current = _inventory.GetValueOrDefault(item);
        int accepted = Math.Min(Math.Max(0, amount), 64 - current);
        if (accepted > 0) _inventory[item] = current + accepted;
        return accepted;
    }

    private static string ShortName(byte block) => block switch
    {
        VoxelWorld.Grass => "GRA", VoxelWorld.Dirt => "TER", VoxelWorld.Stone => "PED",
        VoxelWorld.Sand => "ARE", VoxelWorld.Snow => "NEV", VoxelWorld.Ore => "MIN",
        VoxelWorld.Log => "TRN", VoxelWorld.Leaves => "FOL", _ => "???"
    };

    private static string ItemName(byte item) => item switch
    {
        VoxelWorld.Grass => "Grama", VoxelWorld.Dirt => "Terra", VoxelWorld.Stone => "Pedra",
        VoxelWorld.Sand => "Areia", VoxelWorld.Snow => "Neve", VoxelWorld.Ore => "Minério",
        VoxelWorld.Log => "Tronco", VoxelWorld.Leaves => "Folhas", VoxelWorld.Planks => "Tábuas",
        VoxelWorld.Sticks => "Gravetos", VoxelWorld.StonePickaxe => "Picareta de pedra",
        VoxelWorld.SlimeGel => "Gel curativo", _ => "Item"
    };

    public string AimStatus => _ray.IsColliding() ? $"Mira: {_ray.GetCollider()?.GetType().Name}" : "Mira livre";

    private void ResetMining(string message)
    {
        _breakingBlock = null;
        _breakProgress = 0;
        ActionFeedback = message;
    }

    private void CollectBlock(Vector3I position, byte block)
    {
        World.SetBlock(position, null);
        World.SpawnDroppedItem(new Vector3(position.X + 0.5f, position.Y + 0.18f, position.Z + 0.5f), block, 1);
        ActionFeedback = $"Quebrou {ShortName(block)}; item no chão";
    }

    private void Place()
    {
        if (!TryGetHitBlock(out var hitCell, out var normal)) { ActionFeedback = "Nenhum bloco na mira"; return; }
        var direction = new Vector3I(Mathf.RoundToInt(normal.X), Mathf.RoundToInt(normal.Y), Mathf.RoundToInt(normal.Z));
        var position = hitCell + direction;
        int count = SelectedCount;
        if (count <= 0) { ActionFeedback = $"Sem {SelectedBlockName} no inventário"; return; }
        Vector3 center = new(position.X + 0.5f, position.Y + 0.5f, position.Z + 0.5f);
        if (center.DistanceTo(GlobalPosition + Vector3.Up * 0.6f) < 1.05f) { ActionFeedback = "Muito perto do personagem"; return; }
        if (World.GetBlock(position).HasValue) { ActionFeedback = "Esse espaço já está ocupado"; return; }
        World.SetBlock(position, SelectedBlock);
        _inventory[SelectedBlock] = count - 1;
        ActionFeedback = $"Colocou {ShortName(SelectedBlock)} ({count - 1} restantes)";
    }

    private bool TryGetHitBlock(out Vector3I block, out Vector3 normal)
    {
        normal = Vector3.Zero;
        block = default;
        // March through the voxel grid directly. Physics ray hits on the merged chunk
        // mesh can land on shared edges, where recovering the owning cell is ambiguous.
        Vector3 origin = _camera.GlobalPosition;
        Vector3 direction = -_camera.GlobalTransform.Basis.Z;
        Vector3I previousCell = new(int.MinValue, int.MinValue, int.MinValue);
        for (float distance = 0.15f; distance <= 10f; distance += 0.05f)
        {
            Vector3 point = origin + direction * distance;
            var cell = new Vector3I(Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Y), Mathf.FloorToInt(point.Z));
            if (cell == previousCell) continue;
            if (World.GetBlock(cell).HasValue)
            {
                block = cell;
                if (previousCell.X != int.MinValue)
                {
                    Vector3I step = previousCell - cell;
                    normal = new Vector3(step.X, step.Y, step.Z);
                }
                return true;
            }
            previousCell = cell;
        }
        return false;
    }
}
