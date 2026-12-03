using Godot;

namespace LumiCraft;

public partial class VoxelChunk : Node3D
{
    public Vector2I Coordinate { get; set; }
    public VoxelWorld World { get; set; } = null!;
    private MeshInstance3D? _meshInstance;
    private StaticBody3D? _body;

    public void Rebuild()
    {
        if (_meshInstance is not null) { RemoveChild(_meshInstance); _meshInstance.QueueFree(); _meshInstance = null; }
        if (_body is not null) { RemoveChild(_body); _body.QueueFree(); _body = null; }
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        int x0 = Coordinate.X * VoxelWorld.ChunkSize, z0 = Coordinate.Y * VoxelWorld.ChunkSize;
        var blocks = new Dictionary<Vector3I, byte>();
        for (int x = x0 - 1; x <= x0 + VoxelWorld.ChunkSize; x++)
            for (int z = z0 - 1; z <= z0 + VoxelWorld.ChunkSize; z++)
                for (int y = 0; y <= 48; y++)
                {
                    var p = new Vector3I(x, y, z);
                    var block = World.GetBlock(p);
                    if (block.HasValue) blocks[p] = block.Value;
                }

        int facesAdded = 0;
        foreach (var pair in blocks)
        {
            Vector3I p = pair.Key;
            if (p.X < x0 || p.X >= x0 + VoxelWorld.ChunkSize || p.Z < z0 || p.Z >= z0 + VoxelWorld.ChunkSize) continue;
            for (int face = 0; face < FaceDirections.Length; face++)
            {
                if (blocks.ContainsKey(p + FaceDirections[face])) continue;
                AddFace(surface, p, pair.Value, face, x0, z0);
                facesAdded++;
            }
        }
        if (facesAdded == 0) return;
        ArrayMesh mesh = surface.Commit();
        _meshInstance = new MeshInstance3D { Mesh = mesh, MaterialOverride = World.TerrainMaterial };
        AddChild(_meshInstance);
        _body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        _body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
        AddChild(_body);
        Position = new Vector3(x0, 0, z0);
    }

    private static readonly Vector3I[] FaceDirections =
    [Vector3I.Right, Vector3I.Left, Vector3I.Up, Vector3I.Down, Vector3I.Back, Vector3I.Forward];

    private static readonly Vector3[][] FaceCorners =
    [
        [new(1,0,1),new(1,0,0),new(1,1,0),new(1,1,1)],
        [new(0,0,0),new(0,0,1),new(0,1,1),new(0,1,0)],
        [new(0,1,1),new(1,1,1),new(1,1,0),new(0,1,0)],
        [new(0,0,0),new(1,0,0),new(1,0,1),new(0,0,1)],
        [new(1,0,1),new(1,1,1),new(0,1,1),new(0,0,1)],
        [new(0,0,0),new(0,1,0),new(1,1,0),new(1,0,0)]
    ];

    private static readonly Vector3[] Normals = [Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward];

    private static void AddFace(SurfaceTool surface, Vector3I p, byte block, int face, int x0, int z0)
    {
        int tile = block switch
        {
            VoxelWorld.Grass => face == 2 ? 0 : face == 3 ? 1 : 8,
            VoxelWorld.Dirt => 1,
            VoxelWorld.Stone => 2,
            VoxelWorld.Sand => 3,
            VoxelWorld.Snow => 4,
            VoxelWorld.Ore => 7,
            VoxelWorld.Log => face is 2 or 3 ? 1 : 5,
            VoxelWorld.Leaves => 6,
            _ => 2
        };
        float u0 = (tile + 0.08f) / VoxelWorld.AtlasTileCount;
        float u1 = (tile + 0.92f) / VoxelWorld.AtlasTileCount;
        Vector2[] uv = [new(u0,0.02f),new(u1,0.02f),new(u1,0.98f),new(u0,0.98f)];
        int[] order = [0,1,2,0,2,3];
        foreach (int index in order)
        {
            surface.SetNormal(Normals[face]);
            surface.SetUV(uv[index]);
            Vector3 corner = FaceCorners[face][index];
            surface.AddVertex(new Vector3(p.X - x0, p.Y, p.Z - z0) + corner);
        }
    }
}
