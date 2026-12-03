using Godot;

namespace LumiCraft;

public partial class DroppedItem : Node3D
{
    public VoxelWorld World { get; set; } = null!;
    public byte Item { get; set; }
    public int Count { get; set; }
    private Vector3 _restPosition;
    private float _phase;
    private bool _inventoryFullNotice;
    public Vector3 SavePosition => _restPosition;

    public override void _Ready()
    {
        _restPosition = Position;
        _phase = (Item * 0.73f + Position.X * 0.31f + Position.Z * 0.19f) % Mathf.Tau;
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.27f, 0.27f, 0.27f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = ItemColor(Item),
                Roughness = 0.9f
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(mesh);
    }

    public override void _Process(double delta)
    {
        float time = (float)Time.GetTicksMsec() / 1000f + _phase;
        Position = _restPosition + Vector3.Up * (0.08f + Mathf.Sin(time * 2.4f) * 0.045f);
        RotateY((float)delta * 1.25f);
        if (World.TryCollectDroppedItem(this)) _inventoryFullNotice = false;
        else if (!_inventoryFullNotice && World.IsPlayerNear(this, 1.35f))
        {
            World.SetItemPickupFeedback("Inventário cheio; item continua no chão");
            _inventoryFullNotice = true;
        }
    }

    private static Color ItemColor(byte item) => item switch
    {
        VoxelWorld.Grass => new Color("78b94f"),
        VoxelWorld.Dirt => new Color("9a704c"),
        VoxelWorld.Stone => new Color("a3aaab"),
        VoxelWorld.Sand => new Color("e5ce83"),
        VoxelWorld.Snow => new Color("f2f5f0"),
        VoxelWorld.Ore => new Color("d39c4c"),
        VoxelWorld.Log => new Color("a87848"),
        VoxelWorld.Leaves => new Color("71a94c"),
        VoxelWorld.SlimeGel => new Color("a278d1"),
        _ => new Color("ded6ae")
    };
}
