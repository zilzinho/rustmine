use bevy::input::mouse::MouseMotion;
use bevy::prelude::*;
use bevy::window::CursorGrabMode;
use noise::{NoiseFn, Perlin};
use std::time::{SystemTime, UNIX_EPOCH};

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

#[derive(Resource)]
struct GameSession {
    seed: u32,
    playing: bool,
}

#[derive(Resource)]
struct Materials {
    grass: Handle<StandardMaterial>,
    dirt: Handle<StandardMaterial>,
    stone: Handle<StandardMaterial>,
}

fn main() {
    let seed = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|time| time.subsec_nanos())
        .unwrap_or(42);

    App::new()
        .insert_resource(GameSession { seed, playing: false })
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
            (menu_controls, player_movement, mouse_look, block_interaction),
        )
        .run();
}

fn setup(
    mut commands: Commands,
    session: Res<GameSession>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut materials: ResMut<Assets<StandardMaterial>>,
) {
    let cube = meshes.add(Cuboid::new(BLOCK_SIZE, BLOCK_SIZE, BLOCK_SIZE));
    let grass = materials.add(Color::srgb(0.25, 0.65, 0.20));
    let dirt = materials.add(Color::srgb(0.45, 0.25, 0.12));
    let stone = materials.add(Color::srgb(0.40, 0.43, 0.46));
    commands.insert_resource(Materials {
        grass: grass.clone(),
        dirt: dirt.clone(),
        stone: stone.clone(),
    });

    let terrain = Perlin::new(session.seed);
    for x in -WORLD_RADIUS..=WORLD_RADIUS {
        for z in -WORLD_RADIUS..=WORLD_RADIUS {
            let height = (terrain.get([x as f64 * 0.08, z as f64 * 0.08]) * 5.0 + 7.0) as i32;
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
                Transform::from_xyz(0.0, 0.75, 0.0)
                    .looking_at(Vec3::new(0.0, 0.75, -1.0), Vec3::Y),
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
