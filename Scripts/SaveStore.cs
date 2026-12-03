using Godot;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

namespace LumiCraft;

public static class SaveStore
{
    private sealed class SaveData
    {
        public uint Seed { get; set; }
        public List<BlockEdit> Edits { get; set; } = [];
        public List<ItemStack> Inventory { get; set; } = [];
        public List<DroppedItemData> DroppedItems { get; set; } = [];
        public int EquippedTool { get; set; }
        public int ToolDurability { get; set; }
        public int PlayerHealth { get; set; } = 100;
        public double WorldTimeSeconds { get; set; }
    }

    public sealed class BlockEdit
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public int Block { get; set; }
    }

    public sealed class ItemStack
    {
        public int Block { get; set; }
        public int Count { get; set; }
    }

    public sealed class DroppedItemData
    {
        public int Item { get; set; }
        public int Count { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
    }

    private static string SavePath(uint seed) => $"user://worlds/world_{seed}.json";

    public static Dictionary<Vector3I, byte?> Load(uint seed)
    {
        var result = new Dictionary<Vector3I, byte?>();
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return result;
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            if (data is null) return result;
            foreach (var edit in data.Edits)
                result[new Vector3I(edit.X, edit.Y, edit.Z)] = edit.Block < 0 ? null : (byte)edit.Block;
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler o mundo {seed}: {exception.Message}");
        }
        return result;
    }

    public static Dictionary<byte, int> LoadInventory(uint seed)
    {
        var result = new Dictionary<byte, int>();
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return result;
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            if (data is null) return result;
            foreach (var stack in data.Inventory)
                if (stack.Block is > 0 and <= byte.MaxValue && stack.Count > 0)
                    result[(byte)stack.Block] = Math.Min(64, stack.Count);
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler o inventário do mundo {seed}: {exception.Message}");
        }
        return result;
    }

    public static List<DroppedItemData> LoadDroppedItems(uint seed)
    {
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return [];
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            return data?.DroppedItems ?? [];
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler os itens no chão do mundo {seed}: {exception.Message}");
            return [];
        }
    }

    public static (byte EquippedTool, int Durability) LoadToolState(uint seed)
    {
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return (0, 0);
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            if (data is null || data.EquippedTool is < 0 or > byte.MaxValue) return (0, 0);
            return ((byte)data.EquippedTool, Math.Clamp(data.ToolDurability, 0, 64));
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler a ferramenta equipada do mundo {seed}: {exception.Message}");
            return (0, 0);
        }
    }

    public static int LoadPlayerHealth(uint seed)
    {
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return 100;
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            return Math.Clamp(data?.PlayerHealth ?? 100, 1, 100);
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler a vida do jogador no mundo {seed}: {exception.Message}");
            return 100;
        }
    }

    public static double LoadWorldTime(uint seed)
    {
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Read);
        if (file is null) return 0;
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(file.GetAsText());
            return Math.Clamp(data?.WorldTimeSeconds ?? 0, 0, 86_400_000);
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Não foi possível ler o horário do mundo {seed}: {exception.Message}");
            return 0;
        }
    }

    public static void Save(uint seed, Dictionary<Vector3I, byte?> edits, IReadOnlyDictionary<byte, int> inventory, IEnumerable<DroppedItemData> droppedItems, byte equippedTool, int toolDurability, int playerHealth, double worldTimeSeconds)
    {
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://worlds"));
        var data = new SaveData { Seed = seed, EquippedTool = equippedTool, ToolDurability = Math.Clamp(toolDurability, 0, 64), PlayerHealth = Math.Clamp(playerHealth, 1, 100), WorldTimeSeconds = Math.Clamp(worldTimeSeconds, 0, 86_400_000) };
        foreach (var pair in edits)
            data.Edits.Add(new BlockEdit { X = pair.Key.X, Y = pair.Key.Y, Z = pair.Key.Z, Block = pair.Value ?? -1 });
        foreach (var stack in inventory)
            if (stack.Value > 0) data.Inventory.Add(new ItemStack { Block = stack.Key, Count = stack.Value });
        data.DroppedItems.AddRange(droppedItems.Where(item => item.Item > 0 && item.Item <= byte.MaxValue && item.Count > 0));
        using var file = FileAccess.Open(SavePath(seed), FileAccess.ModeFlags.Write);
        if (file is not null) file.StoreString(JsonSerializer.Serialize(data));
    }

    public static uint FindMostRecentSeed()
    {
        var dir = DirAccess.Open("user://worlds");
        if (dir is null) return 0;
        string latest = "";
        ulong latestTime = 0;
        dir.ListDirBegin();
        string name;
        while ((name = dir.GetNext()) != "")
        {
            if (dir.CurrentIsDir() || !name.StartsWith("world_") || !name.EndsWith(".json")) continue;
            ulong time = FileAccess.GetModifiedTime($"user://worlds/{name}");
            if (time > latestTime) { latestTime = time; latest = name; }
        }
        dir.ListDirEnd();
        return uint.TryParse(latest.Replace("world_", "").Replace(".json", ""), out uint seed) ? seed : 0;
    }
}
