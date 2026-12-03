using Godot;

namespace LumiCraft;

public partial class WanderingCreature : CharacterBody3D
{
    public VoxelWorld World { get; set; } = null!;
    public uint WanderSeed { get; set; }
    private readonly RandomNumberGenerator _random = new();
    private Vector2 _direction = Vector2.Right;
    private double _turnTime;
    private float _phase;

    public override void _Ready()
    {
        AddToGroup("creatures");
        _random.Seed = WanderSeed;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.43f, Height = 0.95f }, Position = new Vector3(0, 0.49f, 0) });
        var wool = new StandardMaterial3D { AlbedoColor = new Color("eee9d8"), Roughness = 1 };
        var face = new StandardMaterial3D { AlbedoColor = new Color("95634c"), Roughness = 1 };
        AddCube(new Vector3(0, 0.63f, 0), new Vector3(0.95f, 0.62f, 0.66f), wool);
        AddCube(new Vector3(0, 0.72f, -0.48f), new Vector3(0.39f, 0.4f, 0.39f), face);
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0 ? -1 : 1) * 0.29f;
            float z = (i < 2 ? -1 : 1) * 0.2f;
            AddCube(new Vector3(x, 0.2f, z), new Vector3(0.15f, 0.4f, 0.16f), face);
        }
        _direction = RandomDirection();
        _turnTime = _random.RandfRange(1.2f, 4f);
    }

    public override void _PhysicsProcess(double delta)
    {
        _turnTime -= delta;
        if (_turnTime <= 0) { _direction = RandomDirection(); _turnTime = _random.RandfRange(1.5f, 4.5f); }
        Vector3 velocity = Velocity;
        velocity.X = _direction.X * 0.78f;
        velocity.Z = _direction.Y * 0.78f;
        velocity.Y = IsOnFloor() ? -0.1f : velocity.Y - 24f * (float)delta;
        Velocity = velocity;
        MoveAndSlide();
        float ground = World.TerrainHeight(Mathf.RoundToInt(GlobalPosition.X), Mathf.RoundToInt(GlobalPosition.Z));
        if (GlobalPosition.Y < ground - 2) GlobalPosition = new Vector3(GlobalPosition.X, ground + 1, GlobalPosition.Z);
        Rotation = new Vector3(0, Mathf.Atan2(-_direction.X, -_direction.Y), 0);
        _phase += (float)delta * 7f;
    }

    private Vector2 RandomDirection()
    {
        float angle = _random.RandfRange(0, Mathf.Tau);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private void AddCube(Vector3 position, Vector3 size, Material material)
    {
        AddChild(new MeshInstance3D { Position = position, Mesh = new BoxMesh { Size = size }, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
    }
}
