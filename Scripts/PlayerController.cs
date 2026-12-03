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
    private readonly Dictionary<byte, int> _inventory = [];
    private int _selectedSlot;
    private bool _groundedLastFrame;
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
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured && @event is InputEventMouseMotion motion)
        {
            RotateY(-motion.Relative.X * 0.0024f);
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * 0.0024f, -1.52f, 1.52f);
            _camera.Rotation = new Vector3(_pitch, 0, 0);
        }
        if (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                ActionFeedback = "Mouse capturado";
                GetViewport().SetInputAsHandled();
                return;
            }
            if (mouse.ButtonIndex == MouseButton.Left) Mine();
            if (mouse.ButtonIndex == MouseButton.Right) Place();
        }
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (Input.MouseMode == Input.MouseModeEnum.Captured && key.Keycode == Key.F) Mine();
            if (Input.MouseMode == Input.MouseModeEnum.Captured && key.Keycode == Key.R) Place();
            int slot = key.Keycode switch
            {
                Key.Key1 => 0, Key.Key2 => 1, Key.Key3 => 2, Key.Key4 => 3,
                Key.Key5 => 4, Key.Key6 => 5, Key.Key7 => 6, Key.Key8 => 7,
                _ => -1
            };
            if (slot >= 0) _selectedSlot = slot;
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
        return true;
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

    public string OtherItemsText => $"Outros itens: Tábuas {_inventory.GetValueOrDefault(VoxelWorld.Planks)}   •   Gravetos {_inventory.GetValueOrDefault(VoxelWorld.Sticks)}   •   Picareta de pedra {_inventory.GetValueOrDefault(VoxelWorld.StonePickaxe)}";

    public void LoadInventory(IReadOnlyDictionary<byte, int> inventory)
    {
        _inventory.Clear();
        foreach (var pair in inventory)
            if (pair.Value > 0) _inventory[pair.Key] = Math.Min(64, pair.Value);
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
        VoxelWorld.Sticks => "Gravetos", VoxelWorld.StonePickaxe => "Picareta de pedra", _ => "Item"
    };

    public string AimStatus => _ray.IsColliding() ? $"Mira: {_ray.GetCollider()?.GetType().Name}" : "Mira livre";

    private void Mine()
    {
        if (!TryGetHitBlock(out var position, out _)) { ActionFeedback = "Nenhum bloco na mira"; return; }
        byte block = World.GetBlock(position)!.Value;
        int count = _inventory.GetValueOrDefault(block);
        if (count >= 64) { ActionFeedback = "Pilha cheia; bloco não coletado"; return; }
        World.SetBlock(position, null);
        _inventory[block] = count + 1;
        ActionFeedback = $"Coletou {ShortName(block)} ({count + 1}/64)";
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
