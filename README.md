# Voxel Frontier

Um protótipo original de jogo voxel feito em Rust com Bevy.

## O que já existe

- mundo 3D procedural com seed aleatória;
- blocos de grama, terra e pedra;
- câmera em primeira pessoa;
- menu inicial e pausa com `Esc`;
- HUD com seed e controles;
- quebrar blocos;
- colocar blocos segurando `B` e clicando com o botão direito;
- build otimizado para Windows.

## Executar em desenvolvimento

```powershell
cargo run
```

## Gerar o executável

```powershell
cargo build --release
```

O executável será criado em:

```text
target/release/voxel_frontier.exe
```

## Controles

- `Enter`: iniciar o mundo;
- `WASD`: mover;
- mouse: olhar;
- `Space`: subir;
- `Shift`: descer;
- `Ctrl`: mover mais rápido;
- clique esquerdo: quebrar bloco;
- `B` + clique direito: colocar bloco;
- `Esc`: pausar.

Este é um projeto independente inspirado no gênero voxel. Ele não contém código,
texturas, sons, marcas ou outros assets proprietários do Minecraft.

