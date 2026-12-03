# Voxel Frontier

Um protótipo original de jogo voxel feito em Rust com Bevy.

## O que já existe

- mundo procedural de extensão horizontal praticamente ilimitada, dividido em chunks de 16×16;
- carregamento gradual dos chunks próximos e descarte dos distantes;
- uma malha por chunk, com faces internas removidas para reduzir objetos e triângulos;
- relevo procedural, biomas de planície, areia e neve, cavernas e veios minerais;
- florestas de árvores que variam conforme a seed;
- atlas de texturas pixeladas gerado pela seed;
- dez criaturas voxel que passeiam pelo terreno;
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

## Próximos módulos planejados

1. Inventário e hotbar com tipos e quantidades de blocos.
2. Colisão, gravidade, pulo e mineração com tempo/ferramentas.
3. Salvamento de alterações por chunk e opção de reutilizar uma seed.
4. Mais biomas, água, iluminação e criaturas com comportamentos diferentes.
5. Servidor autoritativo para multiplayer depois que o formato do mundo estabilizar.

O código fica em Rust. Um shader WGSL pode ser adicionado mais tarde se surgir
uma necessidade gráfica específica; nesta etapa, outra linguagem não reduziria
o custo de renderização.

## Desempenho

O mundo gera no máximo um chunk novo por atualização, usa uma única malha por
chunk e mantém apenas a vizinhança próxima carregada. Isso limita picos de
geração e o número de entidades renderizadas. O raio de renderização está
definido em `RENDER_RADIUS` em `src/main.rs`.

Este é um projeto independente inspirado no gênero voxel. Ele não contém código,
texturas, sons, marcas ou outros assets proprietários do Minecraft.

