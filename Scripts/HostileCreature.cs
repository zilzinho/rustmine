using Godot;

namespace LumiCraft;

public partial class HostileCreature : CharacterBody3D
{
    public VoxelWorld World { get; set; } = null!;
    public uint WanderSeed { get; set; }
    private int _health = 3;
    private float _attackCooldown;
    private float _hopPhase;
    private MeshInstance3D _body = null!;
    private StandardMaterial3D _material = null!;
    private StandardMaterial3D _eyeMaterial = null!;
    private bool _lastNightState;

    public override void _Ready()
    {
        AddToGroup("creatures");
        AddToGroup("hostiles");
        _hopPhase = (WanderSeed % 1000) * 0.006f;
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.43f, Height = 0.9f },
            Position = new Vector3(0, 0.45f, 0)
        });
        _material = new StandardMaterial3D { AlbedoColor = new Color("594786"), Roughness = 0.82f };
        _body = AddCube(new Vector3(0, 0.48f, 0), new Vector3(0.86f, 0.82f, 0.86f), _material);
        var dark = new StandardMaterial3D { AlbedoColor = new Color("231c38"), Roughness = 1 };
        _eyeMaterial = new StandardMaterial3D { AlbedoColor = new Color("302743"), Roughness = 0.9f };
        AddCube(new Vector3(-0.2f, 0.58f, -0.44f), new Vector3(0.12f, 0.15f, 0.05f), _eyeMaterial);
        AddCube(new Vector3(0.2f, 0.58f, -0.44f), new Vector3(0.12f, 0.15f, 0.05f), _eyeMaterial);
        AddCube(new Vector3(0, 0.34f, -0.45f), new Vector3(0.22f, 0.07f, 0.05f), dark);
        UpdateNightAppearance();
    }

    public override void _PhysicsProcess(double delta)
    {
        _attackCooldown = Math.Max(0, _attackCooldown - (float)delta);
        _hopPhase += (float)delta * 5f;
        UpdateNightAppearance();
        Vector3 toPlayer = World.PlayerPosition - GlobalPosition;
        toPlayer.Y = 0;
        float distance = toPlayer.Length();
        Vector3 velocity = Velocity;
        float detectionRange = World.IsNight ? 20f : 14f;
        float movementSpeed = World.IsNight ? 2.45f : 1.7f;
        if (distance > 1.35f && distance < detectionRange)
        {
            Vector3 direction = toPlayer.Normalized();
            velocity.X = direction.X * movementSpeed;
            velocity.Z = direction.Z * movementSpeed;
            Rotation = new Vector3(0, Mathf.Atan2(-direction.X, -direction.Z), 0);
            if (IsOnFloor() && _hopPhase % 1.1f < 0.12f) velocity.Y = 4.2f;
        }
        else
        {
            velocity.X = Mathf.MoveToward(velocity.X, 0, 7f * (float)delta);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0, 7f * (float)delta);
        }
        velocity.Y = IsOnFloor() && velocity.Y < 0 ? -0.1f : velocity.Y - 24f * (float)delta;
        Velocity = velocity;
        MoveAndSlide();

        if (distance <= 1.45f && _attackCooldown <= 0)
        {
            _attackCooldown = World.IsNight ? 1.0f : 1.25f;
            World.PlayerTakeDamage(World.IsNight ? 12 : 8);
        }
        float squash = IsOnFloor() ? 1f + Mathf.Sin(_hopPhase * 2f) * 0.035f : 1f;
        _body.Scale = new Vector3(1f / squash, squash, 1f / squash);
    }

    public void TakeHit(int damage)
    {
        _health -= Math.Max(1, damage);
        _material.AlbedoColor = new Color("c49bcf");
        if (_health <= 0)
        {
            World.OnHostileDefeated(this);
            QueueFree();
            return;
        }
        Vector3 away = GlobalPosition - World.PlayerPosition;
        away.Y = 0;
        if (away.LengthSquared() > 0.01f)
        {
            away = away.Normalized();
            Velocity = new Vector3(away.X * 3f, 2.2f, away.Z * 3f);
        }
    }

    private void UpdateNightAppearance()
    {
        if (_eyeMaterial is null || _lastNightState == World.IsNight) return;
        _lastNightState = World.IsNight;
        _eyeMaterial.AlbedoColor = World.IsNight ? new Color("ff7757") : new Color("302743");
        _eyeMaterial.EmissionEnabled = World.IsNight;
        _eyeMaterial.Emission = new Color("ff3f26");
        _eyeMaterial.EmissionEnergyMultiplier = World.IsNight ? 1.8f : 0f;
    }

    private MeshInstance3D AddCube(Vector3 position, Vector3 size, Material material)
    {
        var mesh = new MeshInstance3D
        {
            Position = position,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(mesh);
        return mesh;
    }
}
