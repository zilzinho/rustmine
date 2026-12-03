use bevy::input::mouse::MouseMotion;
use bevy::prelude::*;
use bevy::render::render_asset::RenderAssetUsages;
use bevy::render::render_resource::{Extent3d, PrimitiveTopology, TextureDimension, TextureFormat};
use bevy::window::CursorGrabMode;
use noise::{NoiseFn, Perlin};
use std::{
    collections::{HashMap, HashSet, VecDeque},
    time::{SystemTime, UNIX_EPOCH},
};

const CHUNK_SIZE: i32 = 16;
const RENDER_RADIUS: i32 = 5;

#[derive(Component)]
struct Player;

#[derive(Component)]
struct LookCamera;

#[derive(Component)]
struct MenuOverlay;

#[derive(Component)]
struct Hud;

#[derive(Component)]
struct WanderingMob {
    direction: Vec3,
    timer: Timer,
}

#[derive(Resource)]
struct GameSession {
    seed: u32,
    playing: bool,
}

#[derive(Resource)]
struct VoxelWorld {
    seed: u32,
    material: Handle<StandardMaterial>,
    loaded: HashMap<IVec2, LoadedChunk>,
    queued: VecDeque<IVec2>,
    queued_set: HashSet<IVec2>,
    edits: HashMap<IVec3, Option<u8>>,
    dirty: HashSet<IVec2>,
    center: Option<IVec2>,
}

struct LoadedChunk {
    entity: Entity,
    mesh: Handle<Mesh>,
}

#[derive(Resource)]
struct MobRandom(u32);

fn texture_atlas(seed: u32) -> Image {
    const TILE: usize = 16;
    const COUNT: usize = 8;
    let palette = [
        [72, 154, 55],
        [126, 82, 48],
        [112, 119, 125],
        [214, 194, 126],
        [226, 237, 242],
        [119, 77, 39],
        [43, 125, 49],
        [121, 105, 91],
    ];
    let mut data = vec![0_u8; COUNT * TILE * TILE * 4];
    let mut state = seed.max(1);
    for tile in 0..COUNT {
        for y in 0..TILE {
            for x in 0..TILE {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                let mut shade = ((state % 49) as i16) - 24;
                if tile == 5 && (x + (state as usize % 3)) % 5 == 0 {
                    shade -= 24;
                }
                if tile == 6 && state % 7 == 0 {
                    shade -= 18;
                }
                if tile == 7 && (x + y) % 7 == 0 {
                    shade += 34;
                }
                let at = (y * COUNT * TILE + tile * TILE + x) * 4;
                for channel in 0..3 {
                    data[at + channel] =
                        (palette[tile][channel] as i16 + shade).clamp(0, 255) as u8;
                }
                data[at + 3] = 255;
            }
        }
    }
    Image::new(
        Extent3d {
            width: (COUNT * TILE) as u32,
            height: TILE as u32,
            depth_or_array_layers: 1,
        },
        TextureDimension::D2,
        data,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::default(),
    )
}

fn terrain_height(noise: &Perlin, x: i32, z: i32) -> i32 {
    let broad = noise.get([x as f64 * 0.004, z as f64 * 0.004]);
    let detail = noise.get([x as f64 * 0.025 + 71.0, z as f64 * 0.025 - 31.0]);
    (28.0 + broad * 17.0 + detail * 3.5) as i32
}

fn biome_tile(noise: &Perlin, x: i32, z: i32) -> u8 {
    let climate = noise.get([x as f64 * 0.0017 + 120.0, z as f64 * 0.0017 - 45.0]);
    if climate < -0.34 {
        4
    } else if climate > 0.42 {
        3
    } else {
        0
    }
}

fn natural_voxel(
    seed: u32,
    pos: IVec3,
    surface: &Perlin,
    caves: &Perlin,
    forest: &Perlin,
) -> Option<u8> {
    if pos.y < 0 {
        return None;
    }
    let height = terrain_height(surface, pos.x, pos.z);
    if pos.y <= height {
        if pos.y > 5
            && pos.y < height - 4
            && caves.get([
                pos.x as f64 * 0.055,
                pos.y as f64 * 0.075,
                pos.z as f64 * 0.055,
            ]) > 0.48
        {
            return None;
        }
        if pos.y == height {
            return Some(biome_tile(surface, pos.x, pos.z));
        }
        if pos.y > height - 4 {
            return Some(1);
        }
        let ore = caves.get([
            pos.x as f64 * 0.21 + 14.0,
            pos.y as f64 * 0.19,
            pos.z as f64 * 0.21,
        ]);
        return if pos.y < 18 && ore > 0.72 {
            Some(7)
        } else {
            Some(2)
        };
    }
    if biome_tile(surface, pos.x, pos.z) != 0 {
        return None;
    }
    for tx in pos.x - 2..=pos.x + 2 {
        if tx.rem_euclid(9) != 0 {
            continue;
        }
        for tz in pos.z - 2..=pos.z + 2 {
            if tz.rem_euclid(9) != 0
                || forest.get([tx as f64 * 0.035 + 301.0, tz as f64 * 0.035 - 88.0]) <= 0.02
            {
                continue;
            }
            let ground = terrain_height(surface, tx, tz);
            let trunk = 4
                + ((tx.wrapping_mul(7) ^ tz.wrapping_mul(11) ^ seed as i32).unsigned_abs() % 3)
                    as i32;
            if pos.x == tx && pos.z == tz && pos.y > ground && pos.y <= ground + trunk {
                return Some(5);
            }
            for dy in 0..=3 {
                let radius: i32 = if dy == 3 { 1 } else { 2 };
                if pos.y == ground + trunk + dy
                    && (pos.x - tx).abs() + (pos.z - tz).abs() <= radius + 1
                    && !(pos.x == tx && pos.z == tz && dy < 2)
                {
                    return Some(6);
                }
            }
        }
    }
    None
}

fn push_face(
    vertices: &mut Vec<[f32; 3]>,
    normals: &mut Vec<[f32; 3]>,
    uvs: &mut Vec<[f32; 2]>,
    indices: &mut Vec<u32>,
    origin: Vec3,
    tile: u8,
    corners: [[f32; 3]; 4],
    normal: [f32; 3],
) {
    let start = vertices.len() as u32;
    let u0 = tile as f32 / 8.0 + 0.002;
    let u1 = (tile as f32 + 0.995) / 8.0;
    let vv = [[u0, 0.002], [u1, 0.002], [u1, 0.998], [u0, 0.998]];
    for i in 0..4 {
        vertices.push([
            corners[i][0] + origin.x,
            corners[i][1] + origin.y,
            corners[i][2] + origin.z,
        ]);
        normals.push(normal);
        uvs.push(vv[i]);
    }
    indices.extend_from_slice(&[start, start + 1, start + 2, start, start + 2, start + 3]);
}

fn build_chunk_mesh(seed: u32, chunk: IVec2, edits: &HashMap<IVec3, Option<u8>>) -> Option<Mesh> {
    let x0 = chunk.x * CHUNK_SIZE;
    let z0 = chunk.y * CHUNK_SIZE;
    let surface_noise = Perlin::new(seed);
    let cave_noise = Perlin::new(seed ^ 0x4c31_92a7);
    let forest_noise = Perlin::new(seed ^ 0x1b31_0001);
    let mut blocks: HashMap<IVec3, u8> = HashMap::new();
    let mut heights = HashMap::new();

    for x in (x0 - 1)..=(x0 + CHUNK_SIZE) {
        for z in (z0 - 1)..=(z0 + CHUNK_SIZE) {
            let h = terrain_height(&surface_noise, x, z);
            heights.insert((x, z), h);
            for y in 0..=h {
                let p = IVec3::new(x, y, z);
                let tile = if y == h {
                    biome_tile(&surface_noise, x, z)
                } else if y > h - 4 {
                    1
                } else if y < 18
                    && cave_noise.get([x as f64 * 0.21 + 14.0, y as f64 * 0.19, z as f64 * 0.21])
                        > 0.72
                {
                    7
                } else {
                    2
                };
                if y > 5
                    && y < h - 4
                    && cave_noise.get([x as f64 * 0.055, y as f64 * 0.075, z as f64 * 0.055]) > 0.48
                {
                    continue;
                }
                blocks.insert(p, tile);
            }
        }
    }

    let mut tx = (x0 - 3).div_euclid(9) * 9;
    while tx <= x0 + CHUNK_SIZE + 2 {
        let mut tz = (z0 - 3).div_euclid(9) * 9;
        while tz <= z0 + CHUNK_SIZE + 2 {
            let forest = forest_noise.get([tx as f64 * 0.035 + 301.0, tz as f64 * 0.035 - 88.0]);
            let climate = biome_tile(&surface_noise, tx, tz);
            if forest > 0.02 && climate == 0 {
                let ground = heights
                    .get(&(tx, tz))
                    .copied()
                    .unwrap_or_else(|| terrain_height(&surface_noise, tx, tz));
                let trunk = 4
                    + ((tx.wrapping_mul(7) ^ tz.wrapping_mul(11) ^ seed as i32).unsigned_abs() % 3)
                        as i32;
                for y in 1..=trunk {
                    blocks.insert(IVec3::new(tx, ground + y, tz), 5);
                }
                for dy in 0..=3 {
                    let radius: i32 = if dy == 3 { 1 } else { 2 };
                    for dx in -radius..=radius {
                        for dz in -radius..=radius {
                            if dx.abs() + dz.abs() <= radius + 1 && !(dx == 0 && dz == 0 && dy < 2)
                            {
                                blocks.insert(IVec3::new(tx + dx, ground + trunk + dy, tz + dz), 6);
                            }
                        }
                    }
                }
            }
            tz += 9;
        }
        tx += 9;
    }

    for (pos, value) in edits {
        if pos.x >= x0 - 1
            && pos.x <= x0 + CHUNK_SIZE
            && pos.z >= z0 - 1
            && pos.z <= z0 + CHUNK_SIZE
        {
            if let Some(tile) = value {
                blocks.insert(*pos, *tile);
            } else {
                blocks.remove(pos);
            }
        }
    }

    let faces: [(IVec3, [[f32; 3]; 4], [f32; 3]); 6] = [
        (
            IVec3::X,
            [[1., 0., 0.], [1., 1., 0.], [1., 1., 1.], [1., 0., 1.]],
            [1., 0., 0.],
        ),
        (
            -IVec3::X,
            [[0., 0., 1.], [0., 1., 1.], [0., 1., 0.], [0., 0., 0.]],
            [-1., 0., 0.],
        ),
        (
            IVec3::Y,
            [[0., 1., 1.], [1., 1., 1.], [1., 1., 0.], [0., 1., 0.]],
            [0., 1., 0.],
        ),
        (
            -IVec3::Y,
            [[0., 0., 0.], [1., 0., 0.], [1., 0., 1.], [0., 0., 1.]],
            [0., -1., 0.],
        ),
        (
            IVec3::Z,
            [[1., 0., 1.], [1., 1., 1.], [0., 1., 1.], [0., 0., 1.]],
            [0., 0., 1.],
        ),
        (
            -IVec3::Z,
            [[0., 0., 0.], [0., 1., 0.], [1., 1., 0.], [1., 0., 0.]],
            [0., 0., -1.],
        ),
    ];
    let mut vertices = Vec::new();
    let mut normals = Vec::new();
    let mut uvs = Vec::new();
    let mut indices = Vec::new();
    for (pos, tile) in &blocks {
        if pos.x < x0 || pos.x >= x0 + CHUNK_SIZE || pos.z < z0 || pos.z >= z0 + CHUNK_SIZE {
            continue;
        }
        let local = Vec3::new((pos.x - x0) as f32, pos.y as f32, (pos.z - z0) as f32);
        for (direction, corners, normal) in &faces {
            if !blocks.contains_key(&(*pos + *direction)) {
                push_face(
                    &mut vertices,
                    &mut normals,
                    &mut uvs,
                    &mut indices,
                    local,
                    *tile,
                    *corners,
                    *normal,
                );
            }
        }
    }
    if indices.is_empty() {
        return None;
    }
    let mut mesh = Mesh::new(
        PrimitiveTopology::TriangleList,
        RenderAssetUsages::default(),
    );
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, vertices);
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, normals);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_indices(bevy::render::mesh::Indices::U32(indices));
    Some(mesh)
}

fn main() {
    let seed = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|time| time.subsec_nanos())
        .unwrap_or(42);

    App::new()
        .insert_resource(GameSession {
            seed,
            playing: false,
        })
        .add_plugins(DefaultPlugins.set(WindowPlugin {
            primary_window: Some(Window {
                title: "Voxel Frontier — Rust Edition".into(),
                resolution: (1280_f32, 720_f32).into(),
                ..default()
            }),
            ..default()
        }))
        .add_systems(Startup, setup)
        .add_systems(
            Update,
            (
                menu_controls,
                player_movement,
                mouse_look,
                stream_chunks,
                block_interaction,
                mob_wander,
            ),
        )
        .run();
}

fn setup(
    mut commands: Commands,
    session: Res<GameSession>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut materials: ResMut<Assets<StandardMaterial>>,
    mut images: ResMut<Assets<Image>>,
) {
    let atlas = materials.add(StandardMaterial {
        base_color_texture: Some(images.add(texture_atlas(session.seed))),
        perceptual_roughness: 1.0,
        ..default()
    });
    commands.insert_resource(VoxelWorld {
        seed: session.seed,
        material: atlas,
        loaded: HashMap::new(),
        queued: VecDeque::new(),
        queued_set: HashSet::new(),
        edits: HashMap::new(),
        dirty: HashSet::new(),
        center: None,
    });
    commands.insert_resource(MobRandom(session.seed ^ 0xa73f_19d1));

    // Sheep-like original voxel creatures with a simple wandering behavior.
    let body_mesh = meshes.add(Cuboid::new(0.95, 0.72, 0.62));
    let head_mesh = meshes.add(Cuboid::new(0.42, 0.42, 0.42));
    let leg_mesh = meshes.add(Cuboid::new(0.16, 0.38, 0.16));
    let wool = materials.add(Color::srgb(0.88, 0.86, 0.78));
    let face = materials.add(Color::srgb(0.58, 0.34, 0.28));
    let terrain = Perlin::new(session.seed);
    for index in 0..10 {
        let x = ((index * 7) % 19) as i32 - 9;
        let z = ((index * 11) % 19) as i32 - 9;
        let ground_y = terrain_height(&terrain, x, z) as f32 + 1.0;
        commands
            .spawn((
                WanderingMob {
                    direction: Vec3::X,
                    timer: Timer::from_seconds(1.0, TimerMode::Repeating),
                },
                Transform::from_xyz(x as f32, ground_y, z as f32),
            ))
            .with_children(|mob| {
                mob.spawn((
                    Mesh3d(body_mesh.clone()),
                    MeshMaterial3d(wool.clone()),
                    Transform::default(),
                ));
                mob.spawn((
                    Mesh3d(head_mesh.clone()),
                    MeshMaterial3d(face.clone()),
                    Transform::from_xyz(0.0, 0.12, -0.48),
                ));
                for (lx, lz) in [(-0.28, -0.2), (0.28, -0.2), (-0.28, 0.2), (0.28, 0.2)] {
                    mob.spawn((
                        Mesh3d(leg_mesh.clone()),
                        MeshMaterial3d(face.clone()),
                        Transform::from_xyz(lx, -0.48, lz),
                    ));
                }
            });
    }

    commands.spawn((
        PointLight {
            intensity: 1800.0,
            shadows_enabled: true,
            range: 100.0,
            ..default()
        },
        Transform::from_xyz(4.0, 25.0, 4.0),
    ));
    commands.spawn((
        DirectionalLight {
            illuminance: 12_000.0,
            shadows_enabled: true,
            ..default()
        },
        Transform::from_rotation(Quat::from_euler(EulerRot::XYZ, -1.0, -0.7, 0.0)),
    ));

    commands
        .spawn((Player, Transform::from_xyz(0.0, 55.0, 12.0)))
        .with_children(|parent| {
            parent.spawn((
                Camera3d::default(),
                Transform::from_xyz(0.0, 0.75, 0.0).looking_at(Vec3::new(0.0, 0.75, -1.0), Vec3::Y),
                LookCamera,
            ));
        });

    commands
        .spawn((
            Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                align_items: AlignItems::Center,
                justify_content: JustifyContent::Center,
                ..default()
            },
            BackgroundColor(Color::srgba(0.015, 0.02, 0.035, 0.92)),
            MenuOverlay,
        ))
        .with_children(|menu| {
            menu.spawn((
                Text::new("VOXEL FRONTIER"),
                TextFont {
                    font_size: 56.0,
                    ..default()
                },
                TextColor(Color::srgb(0.45, 0.95, 0.55)),
            ));
            menu.spawn((
                Text::new("um mundo de blocos feito em Rust"),
                TextFont {
                    font_size: 22.0,
                    ..default()
                },
                TextColor(Color::srgb(0.75, 0.80, 0.88)),
                Node {
                    margin: UiRect::all(Val::Px(12.0)),
                    ..default()
                },
            ));
            menu.spawn((
                Text::new("NOVO: florestas, texturas pixeladas e animais errantes"),
                TextFont {
                    font_size: 17.0,
                    ..default()
                },
                TextColor(Color::srgb(0.62, 0.84, 0.65)),
                Node {
                    margin: UiRect::all(Val::Px(6.0)),
                    ..default()
                },
            ));
            menu.spawn((
                Text::new("PRESSIONE ENTER PARA JOGAR"),
                TextFont {
                    font_size: 28.0,
                    ..default()
                },
                TextColor(Color::WHITE),
                Node {
                    margin: UiRect::all(Val::Px(30.0)),
                    ..default()
                },
            ));
            menu.spawn((
                Text::new(format!("Seed deste mundo: {}", session.seed)),
                TextFont {
                    font_size: 18.0,
                    ..default()
                },
                TextColor(Color::srgb(0.70, 0.72, 0.78)),
            ));
        });

    commands
        .spawn((
            Node {
                position_type: PositionType::Absolute,
                left: Val::Px(18.0),
                top: Val::Px(18.0),
                flex_direction: FlexDirection::Column,
                ..default()
            },
            Hud,
            Visibility::Hidden,
        ))
        .with_children(|hud| {
            hud.spawn((
                Text::new(format!("SEED {}", session.seed)),
                TextFont {
                    font_size: 18.0,
                    ..default()
                },
                TextColor(Color::WHITE),
            ));
            hud.spawn((
                Text::new("WASD mover | mouse olhar | clique quebrar | B + clique direito colocar | ESC pausar"),
                TextFont {
                    font_size: 15.0,
                    ..default()
                },
                TextColor(Color::srgb(0.85, 0.88, 0.92)),
                Node {
                    margin: UiRect::top(Val::Px(8.0)),
                    ..default()
                },
            ));
        });
}

fn menu_controls(
    keyboard: Res<ButtonInput<KeyCode>>,
    mut session: ResMut<GameSession>,
    mut menu: Query<&mut Visibility, With<MenuOverlay>>,
    mut hud: Query<&mut Visibility, (With<Hud>, Without<MenuOverlay>)>,
    mut windows: Query<&mut Window>,
) {
    if keyboard.just_pressed(KeyCode::Enter) && !session.playing {
        session.playing = true;
        *menu.single_mut() = Visibility::Hidden;
        *hud.single_mut() = Visibility::Visible;
        let mut window = windows.single_mut();
        window.cursor_options.visible = false;
        window.cursor_options.grab_mode = CursorGrabMode::Locked;
    }

    if keyboard.just_pressed(KeyCode::Escape) && session.playing {
        session.playing = false;
        *menu.single_mut() = Visibility::Visible;
        *hud.single_mut() = Visibility::Hidden;
        let mut window = windows.single_mut();
        window.cursor_options.visible = true;
        window.cursor_options.grab_mode = CursorGrabMode::None;
    }
}

fn player_movement(
    time: Res<Time>,
    keyboard: Res<ButtonInput<KeyCode>>,
    session: Res<GameSession>,
    mut query: Query<&mut Transform, With<Player>>,
) {
    if !session.playing {
        return;
    }
    let mut transform = query.single_mut();
    let mut direction = Vec3::ZERO;
    if keyboard.pressed(KeyCode::KeyW) {
        direction.z -= 1.0;
    }
    if keyboard.pressed(KeyCode::KeyS) {
        direction.z += 1.0;
    }
    if keyboard.pressed(KeyCode::KeyA) {
        direction.x -= 1.0;
    }
    if keyboard.pressed(KeyCode::KeyD) {
        direction.x += 1.0;
    }
    if keyboard.pressed(KeyCode::Space) {
        direction.y += 1.0;
    }
    if keyboard.pressed(KeyCode::ShiftLeft) {
        direction.y -= 1.0;
    }
    if direction.length_squared() > 0.0 {
        let speed = if keyboard.pressed(KeyCode::ControlLeft) {
            12.0
        } else {
            6.0
        };
        transform.translation += direction.normalize() * speed * time.delta_secs();
    }
}

fn mouse_look(
    mut motion: EventReader<MouseMotion>,
    session: Res<GameSession>,
    mut player: Query<&mut Transform, With<Player>>,
    mut camera: Query<&mut Transform, (With<LookCamera>, Without<Player>)>,
) {
    if !session.playing {
        return;
    }
    let delta: Vec2 = motion.read().map(|event| event.delta).sum();
    if delta == Vec2::ZERO {
        return;
    }
    let mut player_transform = player.single_mut();
    let mut camera_transform = camera.single_mut();
    player_transform.rotate_y(-delta.x * 0.002);
    camera_transform.rotation = (Quat::from_rotation_x((-delta.y * 0.002).clamp(-1.45, 1.45))
        * camera_transform.rotation)
        .normalize();
}

fn stream_chunks(
    mut commands: Commands,
    player: Query<&Transform, With<Player>>,
    mut world: ResMut<VoxelWorld>,
    mut meshes: ResMut<Assets<Mesh>>,
) {
    let position = player.single().translation;
    let center = IVec2::new(
        (position.x.floor() as i32).div_euclid(CHUNK_SIZE),
        (position.z.floor() as i32).div_euclid(CHUNK_SIZE),
    );
    if world.center != Some(center) {
        world.center = Some(center);
        let mut desired = Vec::new();
        for dx in -RENDER_RADIUS..=RENDER_RADIUS {
            for dz in -RENDER_RADIUS..=RENDER_RADIUS {
                if dx * dx + dz * dz <= RENDER_RADIUS * RENDER_RADIUS {
                    let coord = center + IVec2::new(dx, dz);
                    if !world.loaded.contains_key(&coord) && world.queued_set.insert(coord) {
                        desired.push(coord);
                    }
                }
            }
        }
        desired.sort_by_key(|coord| coord.distance_squared(center));
        world.queued.extend(desired);
    }

    let stale: Vec<_> = world
        .loaded
        .keys()
        .copied()
        .filter(|coord| coord.distance_squared(center) > (RENDER_RADIUS + 1).pow(2))
        .collect();
    for coord in stale {
        if let Some(chunk) = world.loaded.remove(&coord) {
            commands.entity(chunk.entity).despawn();
            meshes.remove(chunk.mesh.id());
        }
    }

    if let Some(coord) = world.dirty.iter().next().copied() {
        world.dirty.remove(&coord);
        if let Some(chunk) = world.loaded.remove(&coord) {
            commands.entity(chunk.entity).despawn();
            meshes.remove(chunk.mesh.id());
        }
        if let Some(mesh) = build_chunk_mesh(world.seed, coord, &world.edits) {
            let mesh = meshes.add(mesh);
            let entity = commands
                .spawn((
                    Mesh3d(mesh.clone()),
                    MeshMaterial3d(world.material.clone()),
                    Transform::from_xyz(
                        (coord.x * CHUNK_SIZE) as f32,
                        0.0,
                        (coord.y * CHUNK_SIZE) as f32,
                    ),
                ))
                .id();
            world.loaded.insert(coord, LoadedChunk { entity, mesh });
        }
        return;
    }

    while let Some(coord) = world.queued.pop_front() {
        world.queued_set.remove(&coord);
        if coord.distance_squared(center) > (RENDER_RADIUS + 1).pow(2)
            || world.loaded.contains_key(&coord)
        {
            continue;
        }
        if let Some(mesh) = build_chunk_mesh(world.seed, coord, &world.edits) {
            let mesh = meshes.add(mesh);
            let entity = commands
                .spawn((
                    Mesh3d(mesh.clone()),
                    MeshMaterial3d(world.material.clone()),
                    Transform::from_xyz(
                        (coord.x * CHUNK_SIZE) as f32,
                        0.0,
                        (coord.y * CHUNK_SIZE) as f32,
                    ),
                ))
                .id();
            world.loaded.insert(coord, LoadedChunk { entity, mesh });
        }
        break;
    }
}

fn block_interaction(
    mouse: Res<ButtonInput<MouseButton>>,
    keyboard: Res<ButtonInput<KeyCode>>,
    session: Res<GameSession>,
    camera: Query<&GlobalTransform, With<LookCamera>>,
    mut world: ResMut<VoxelWorld>,
) {
    let breaking = mouse.just_pressed(MouseButton::Left);
    let placing = mouse.just_pressed(MouseButton::Right) && keyboard.pressed(KeyCode::KeyB);
    if !session.playing || (!breaking && !placing) {
        return;
    }
    let transform = camera.single();
    let origin = transform.translation();
    let direction = transform.forward();
    let surface = Perlin::new(world.seed);
    let caves = Perlin::new(world.seed ^ 0x4c31_92a7);
    let forests = Perlin::new(world.seed ^ 0x1b31_0001);
    let mut previous = None;
    let mut hit = None;
    for step in 1..=160 {
        let point = origin + *direction * (step as f32 * 0.05);
        let pos = IVec3::new(
            point.x.floor() as i32,
            point.y.floor() as i32,
            point.z.floor() as i32,
        );
        let voxel = world
            .edits
            .get(&pos)
            .copied()
            .unwrap_or_else(|| natural_voxel(world.seed, pos, &surface, &caves, &forests));
        if voxel.is_some() {
            hit = Some(pos);
            break;
        }
        previous = Some(pos);
    }
    let edit = if breaking {
        hit.map(|pos| (pos, None))
    } else {
        previous.map(|pos| (pos, Some(1)))
    };
    if let Some((pos, value)) = edit {
        world.edits.insert(pos, value);
        let coord = IVec2::new(pos.x.div_euclid(CHUNK_SIZE), pos.z.div_euclid(CHUNK_SIZE));
        world.dirty.insert(coord);
        let lx = pos.x.rem_euclid(CHUNK_SIZE);
        let lz = pos.z.rem_euclid(CHUNK_SIZE);
        if lx == 0 {
            world.dirty.insert(coord - IVec2::X);
        }
        if lx == CHUNK_SIZE - 1 {
            world.dirty.insert(coord + IVec2::X);
        }
        if lz == 0 {
            world.dirty.insert(coord - IVec2::Y);
        }
        if lz == CHUNK_SIZE - 1 {
            world.dirty.insert(coord + IVec2::Y);
        }
    }
}

fn mob_wander(
    time: Res<Time>,
    session: Res<GameSession>,
    mut rng: ResMut<MobRandom>,
    mut mobs: Query<(&mut WanderingMob, &mut Transform)>,
) {
    if !session.playing {
        return;
    }
    let terrain = Perlin::new(session.seed);
    for (mut mob, mut transform) in &mut mobs {
        mob.timer.tick(time.delta());
        if mob.timer.just_finished() {
            rng.0 = rng.0.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            let angle = (rng.0 as f32 / u32::MAX as f32) * std::f32::consts::TAU;
            mob.direction = Vec3::new(angle.cos(), 0.0, angle.sin());
        }

        let step = mob.direction * 0.8 * time.delta_secs();
        transform.translation.x += step.x;
        transform.translation.z += step.z;
        transform.translation.y = terrain_height(
            &terrain,
            transform.translation.x.round() as i32,
            transform.translation.z.round() as i32,
        ) as f32
            + 1.0;
        transform.rotation = Quat::from_rotation_y(mob.direction.x.atan2(mob.direction.z));
    }
}
