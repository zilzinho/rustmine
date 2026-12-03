use bevy::input::mouse::MouseMotion;
use bevy::prelude::*;
use bevy::render::render_asset::RenderAssetUsages;
use bevy::render::render_resource::{Extent3d, TextureDimension, TextureFormat};
use bevy::window::CursorGrabMode;
use noise::{NoiseFn, Perlin};
use std::{
    collections::HashMap,
    time::{SystemTime, UNIX_EPOCH},
};

const WORLD_RADIUS: i32 = 24;
const BLOCK_SIZE: f32 = 1.0;

#[derive(Component)]
struct Block;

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
struct Materials {
    dirt: Handle<StandardMaterial>,
}

#[derive(Resource)]
struct TerrainHeights(HashMap<(i32, i32), i32>);

#[derive(Resource)]
struct MobRandom(u32);

fn pixel_texture(seed: u32, base: [u8; 3], variation: i16) -> Image {
    let mut data = Vec::with_capacity(16 * 16 * 4);
    let mut state = seed.max(1);
    for _ in 0..(16 * 16) {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        let delta = ((state % (variation as u32 * 2 + 1)) as i16) - variation;
        for channel in base {
            data.push((channel as i16 + delta).clamp(0, 255) as u8);
        }
        data.push(255);
    }
    Image::new(
        Extent3d {
            width: 16,
            height: 16,
            depth_or_array_layers: 1,
        },
        TextureDimension::D2,
        data,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::default(),
    )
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
    let cube = meshes.add(Cuboid::new(BLOCK_SIZE, BLOCK_SIZE, BLOCK_SIZE));
    let grass_texture = images.add(pixel_texture(session.seed ^ 0x991, [72, 154, 55], 24));
    let dirt_texture = images.add(pixel_texture(session.seed ^ 0x272, [126, 82, 48], 22));
    let stone_texture = images.add(pixel_texture(session.seed ^ 0x812, [112, 119, 125], 25));
    let log_texture = images.add(pixel_texture(session.seed ^ 0x543, [119, 77, 39], 28));
    let leaf_texture = images.add(pixel_texture(session.seed ^ 0x884, [43, 125, 49], 33));
    let wool_texture = images.add(pixel_texture(session.seed ^ 0x193, [223, 218, 196], 20));
    let face_texture = images.add(pixel_texture(session.seed ^ 0x657, [151, 91, 74], 18));
    let grass = materials.add(StandardMaterial {
        base_color_texture: Some(grass_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let dirt = materials.add(StandardMaterial {
        base_color_texture: Some(dirt_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let stone = materials.add(StandardMaterial {
        base_color_texture: Some(stone_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let log = materials.add(StandardMaterial {
        base_color_texture: Some(log_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let leaves = materials.add(StandardMaterial {
        base_color_texture: Some(leaf_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let wool = materials.add(StandardMaterial {
        base_color_texture: Some(wool_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    let face = materials.add(StandardMaterial {
        base_color_texture: Some(face_texture),
        perceptual_roughness: 1.0,
        ..default()
    });
    commands.insert_resource(Materials { dirt: dirt.clone() });

    let terrain = Perlin::new(session.seed);
    let mut heights = HashMap::new();
    for x in -WORLD_RADIUS..=WORLD_RADIUS {
        for z in -WORLD_RADIUS..=WORLD_RADIUS {
            let height = (terrain.get([x as f64 * 0.08, z as f64 * 0.08]) * 5.0 + 7.0) as i32;
            heights.insert((x, z), height);
            for y in 0..=height {
                let material = if y == height {
                    grass.clone()
                } else if y > height - 3 {
                    dirt.clone()
                } else {
                    stone.clone()
                };
                commands.spawn((
                    Mesh3d(cube.clone()),
                    MeshMaterial3d(material),
                    Transform::from_xyz(x as f32, y as f32, z as f32),
                    Block,
                ));
            }
        }
    }

    // Trees are seeded with the same world seed, so each seed creates stable forests.
    for x in (-WORLD_RADIUS + 3..WORLD_RADIUS - 2).step_by(3) {
        for z in (-WORLD_RADIUS + 3..WORLD_RADIUS - 2).step_by(3) {
            if terrain.get([x as f64 * 0.37 + 51.0, z as f64 * 0.37 - 17.0]) < 0.24 {
                continue;
            }
            let height = heights.get(&(x, z)).copied().unwrap_or(6);
            let trunk_height = 3
                + ((x.wrapping_mul(13) ^ z.wrapping_mul(7) ^ session.seed as i32).unsigned_abs()
                    % 2) as i32;
            for y in 1..=trunk_height {
                commands.spawn((
                    Mesh3d(cube.clone()),
                    MeshMaterial3d(log.clone()),
                    Transform::from_xyz(x as f32, (height + y) as f32, z as f32),
                    Block,
                ));
            }
            let top = height + trunk_height;
            for dy in 0..=2 {
                let radius: i32 = if dy == 2 { 1 } else { 2 };
                for dx in -radius..=radius {
                    for dz in -radius..=radius {
                        if dx.abs() + dz.abs() > radius + 1 || (dx == 0 && dz == 0 && dy < 2) {
                            continue;
                        }
                        commands.spawn((
                            Mesh3d(cube.clone()),
                            MeshMaterial3d(leaves.clone()),
                            Transform::from_xyz(
                                (x + dx) as f32,
                                (top + dy) as f32,
                                (z + dz) as f32,
                            ),
                            Block,
                        ));
                    }
                }
            }
        }
    }
    commands.insert_resource(TerrainHeights(heights));
    commands.insert_resource(MobRandom(session.seed ^ 0xa73f_19d1));

    // Sheep-like original voxel creatures with a simple wandering behavior.
    let body_mesh = meshes.add(Cuboid::new(0.95, 0.72, 0.62));
    let head_mesh = meshes.add(Cuboid::new(0.42, 0.42, 0.42));
    let leg_mesh = meshes.add(Cuboid::new(0.16, 0.38, 0.16));
    for index in 0..10 {
        let x = ((index * 7) % 19) as i32 - 9;
        let z = ((index * 11) % 19) as i32 - 9;
        let ground_y = (terrain.get([x as f64 * 0.08, z as f64 * 0.08]) * 5.0 + 7.0) as f32 + 1.0;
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
        .spawn((Player, Transform::from_xyz(0.0, 16.0, 12.0)))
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

fn block_interaction(
    mouse: Res<ButtonInput<MouseButton>>,
    keyboard: Res<ButtonInput<KeyCode>>,
    session: Res<GameSession>,
    camera: Query<&GlobalTransform, With<LookCamera>>,
    blocks: Query<(Entity, &GlobalTransform), With<Block>>,
    mut commands: Commands,
    mats: Res<Materials>,
    mut meshes: ResMut<Assets<Mesh>>,
) {
    if !session.playing
        || (!mouse.just_pressed(MouseButton::Left) && !mouse.just_pressed(MouseButton::Right))
    {
        return;
    }
    let camera_transform = camera.single();
    let origin = camera_transform.translation();
    let direction = camera_transform.forward();
    let mut nearest: Option<(Entity, Vec3, f32)> = None;

    for (entity, transform) in &blocks {
        let center = transform.translation();
        let distance = origin.distance(center);
        if distance > 8.0 {
            continue;
        }
        let toward = (center - origin).normalize_or_zero();
        if toward.dot(*direction) > 0.94 && nearest.map(|item| distance < item.2).unwrap_or(true) {
            nearest = Some((entity, center, distance));
        }
    }

    let Some((entity, center, _)) = nearest else {
        return;
    };
    if mouse.just_pressed(MouseButton::Left) {
        commands.entity(entity).despawn();
    } else if mouse.just_pressed(MouseButton::Right) && keyboard.pressed(KeyCode::KeyB) {
        let cube = meshes.add(Cuboid::new(BLOCK_SIZE, BLOCK_SIZE, BLOCK_SIZE));
        commands.spawn((
            Mesh3d(cube),
            MeshMaterial3d(mats.dirt.clone()),
            Transform::from_translation(center + Vec3::Y),
            Block,
        ));
    }
}

fn mob_wander(
    time: Res<Time>,
    session: Res<GameSession>,
    mut rng: ResMut<MobRandom>,
    terrain: Res<TerrainHeights>,
    mut mobs: Query<(&mut WanderingMob, &mut Transform)>,
) {
    if !session.playing {
        return;
    }
    for (mut mob, mut transform) in &mut mobs {
        mob.timer.tick(time.delta());
        if mob.timer.just_finished() {
            rng.0 = rng.0.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            let angle = (rng.0 as f32 / u32::MAX as f32) * std::f32::consts::TAU;
            mob.direction = Vec3::new(angle.cos(), 0.0, angle.sin());
        }

        let step = mob.direction * 0.8 * time.delta_secs();
        let next_x = (transform.translation.x + step.x).round() as i32;
        let next_z = (transform.translation.z + step.z).round() as i32;
        if let Some(height) = terrain.0.get(&(next_x, next_z)) {
            transform.translation.x += step.x;
            transform.translation.z += step.z;
            transform.translation.y = *height as f32 + 1.0;
        } else {
            mob.direction = -mob.direction;
        }
        transform.rotation = Quat::from_rotation_y(mob.direction.x.atan2(mob.direction.z));
    }
}
