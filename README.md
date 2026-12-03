# LumiCraft

LumiCraft é um sandbox voxel original em desenvolvimento. A nova versão usa Godot 4 .NET e C#. O protótipo Rust/Bevy foi preservado no mesmo repositório para consulta; o jogo novo inicia pelo `project.godot` na raiz.

## Executar no Windows

1. Instale a versão **.NET** do [Godot 4.7.2](https://godotengine.org/download/windows/) e o [.NET SDK 8 ou mais recente](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Abra `dist/LumiCraft.exe` para iniciar o jogo neste computador, ou abra `project.godot` no Godot .NET e pressione **F6/F5**.

Pela linha de comando, com o executável da edição .NET no `PATH`:

```powershell
dotnet build LumiCraft.sln
godot --path .
```

Para recriar o inicializador Windows, execute `dotnet publish Launcher/LumiCraftLauncher.csproj -c Release -o dist`. Ele procura o Godot .NET instalado em `%LOCALAPPDATA%\LumiCraftTools` ou no `PATH` e abre a pasta do projeto. O inicializador depende do Godot .NET e do projeto ao lado; não é um pacote autônomo para outro computador.

O executável Godot precisa ser a edição .NET, não a edição padrão. O diretório `target` contém saídas locais do antigo Cargo e fica oculto do importador do Godot.

## Controles

- **WASD**: andar
- **Espaço**: pular
- **Shift**: correr
- **Mouse**: olhar
- **Segurar clique esquerdo** ou tocar **F**: minerar o bloco na mira; o progresso é mantido enquanto a mira fica no mesmo bloco
- **Q**: atacar a criatura hostil mais próxima à sua frente
- **H**: usar gel curativo e recuperar até 25 pontos de vida
- **Clique direito** ou **R**: colocar o bloco selecionado
- **1–8**: escolher grama, terra, pedra, areia, neve, minério, tronco ou folhas
- **E**: abrir/fechar o inventário; clique em um slot para selecionar blocos e no botão da picareta para equipar/guardar
- **C**: abrir/fechar receitas básicas
- **Esc**: pausar/continuar e liberar/recapturar o mouse

## O que funciona nesta versão

- Menu com criação de mundo por seed aleatória ou texto informado e opção de continuar o último mundo salvo.
- Menu principal com arte original da Lumi e painel legível sobre o cenário.
- Terreno procedural com chunks, colinas, áreas de grama, areia e neve, cavernas, minério e árvores com distribuição menos regular.
- Criaturas voxel simples que caminham, mudam de direção e animam as pernas.
- Criaturas sombrias hostis perseguem e atacam de perto; podem ser derrotadas com o ataque corpo a corpo e deixam gel curativo.
- Vida do jogador visível no HUD, dano com breve intervalo de proteção e retorno ao ponto inicial ao ser derrubado; a vida é salva junto com o mundo.
- Carregamento e descarregamento gradual de chunks ao explorar.
- Ciclo visual de dia e noite com iluminação e cores do céu dinâmicas; cada dia dura 20 minutos reais e o horário é salvo por mundo.
- Personagem em primeira pessoa com gravidade, colisão, pulo e corrida.
- Mineração com tempo por tipo de bloco, progresso no HUD e colocação com seleção direta na grade voxel.
- Inventário inicial com oito pilhas de blocos, pilhas de até 64 e consumo ao colocar blocos.
- Blocos minerados viram itens visíveis no chão, são coletados ao chegar perto e continuam no mundo quando a pilha do inventário está cheia.
- Painel de inventário com contagem de cada pilha e seleção do bloco equipado.
- Receitas iniciais para transformar troncos em tábuas, tábuas em gravetos e criar uma picareta de pedra; equipada, ela aparece na mão e acelera pedra e minério, gastando durabilidade ao quebrá-los.
- Salvamento local das alterações de blocos, itens no chão, inventário, equipamento e vida ao voltar ao menu ou fechar o jogo.
- HUD com seed, posição, bloco selecionado, chunks e criaturas próximos.

## Ainda em desenvolvimento

O inventário ainda não tem divisão manual de pilhas ou atalhos para outros itens. A picareta de pedra tem durabilidade, mas ainda não há outros níveis ou tipos de ferramenta. O combate ainda tem apenas um tipo de inimigo; não há armaduras ou fome. Mais receitas e progressão; mais criaturas; ciclo dia/noite; efeitos sonoros; configurações; localização em inglês e espanhol; otimizações adicionais para geração de chunks também estão em desenvolvimento. Não há multiplayer nesta versão.

O mundo e as criaturas ainda usam formas voxel provisórias; a arte da Lumi está aplicada ao menu, não como personagem controlável em terceira pessoa.

## Tecnologia e preservação

- Jogo atual: Godot 4 .NET, C# 12 e .NET 8.
- Protótipo anterior: Rust, Bevy e Noise, mantido nos arquivos `Cargo.toml`, `Cargo.lock` e `src/main.rs`.
- Os mundos são guardados no diretório de dados de usuário do Godot (`user://worlds`).
- LumiCraft é um projeto independente. Não inclui código, texturas, sons, modelos ou outros assets proprietários de Minecraft e não é compatível com Minecraft, servidores Minecraft ou Realms.

## Próximos passos

1. Validar visualmente o ciclo dia/noite, combate e cura em uma sessão gráfica no Windows.
2. Dar efeitos de jogo ao horário, como comportamento diferente das criaturas durante a noite.
3. Ampliar a sobrevivência com mais criaturas, itens, receitas e progressão de ferramentas.
4. Fortalecer salvamento de mundos e adicionar configurações de jogo.
5. Melhorar modelos, animações, sons e direção visual original do projeto.
6. Medir a geração de chunks e otimizar os pontos que afetem computadores modestos.
7. Só depois avaliar multiplayer próprio.
