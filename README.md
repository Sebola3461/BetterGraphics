# BetterGraphics 3

Versão refeita do BetterGraphics, inspirada no visual do Assetto Corsa EVO e calibrada contra fotos reais de ruas de
São Paulo e Uberlândia. O desenho completo e o andamento estão em [docs/DESENHO-3.0.md](docs/DESENHO-3.0.md). A 2.0
fica na tag `BetterGraphics-v2.0.0`.

Estado atual: pilha completa do BetterGraphics 3.0 ativa — câmera deferred + HDR, pós-processamento (exposição por EV,
curva de tom LUT 3D, bloom, Scalable AO, SSR), atmosfera física com névoa aérea, shading deferred próprio, controle
de sombras (inclusive à noite), reflexos em tempo real (entorno e salão), iluminação e cavidades do interior, chuva
completa na GPU (atmosfera, poças/abrigo, gotas simuladas no para-brisa com limpadores e filetes na lataria),
neutralização de conflitos nativos via Harmony e suporte aos ônibus da Fase Extra.

## Qualidade

O controle principal é o preset: **Ultra**, **Alto** (padrão), **Médio**, **Baixo** ou **Muito Baixo**. Cada um diz
quais efeitos ligam e quanto custam. Ele fica no painel **Gráficos**, na página do BetterGraphics do menu **Mods**. A
seção **Avançado** do mesmo painel força um efeito para um nível fixo; o jogador comum não precisa dela.

## Perfis

A seção **Perfil** do painel **Gráficos** guarda a qualidade e tudo do **Avançado** com um nome. Cada perfil é um
arquivo em `UserData/BetterGraphics/Perfis/<nome>.cfg`; para passar um perfil a outro jogador, basta copiar o arquivo.

- **Original** é o ajuste do mod: não pode ser apagado nem sobrescrito.
- **Abrir com o jogo** escolhe o perfil carregado sempre que o jogo abre. Mudança não salva num perfil vale só até
  fechar o jogo.
- Quem já usava a 3.0 ganha, na primeira abertura, o perfil **Meu ajuste** com os valores que tinha, já como padrão.

## Lataria do ônibus

A seção **Lataria do ônibus** do painel **Gráficos** muda o reflexo da pintura durante o jogo, e os valores ficam no
perfil:

- **Verniz** e **Polimento** são o brilho normal da pintura e a nitidez dele. Valem para todo veículo que o BetterGraphics
  enverniza.
- **Espelhado** aumenta o reflexo além do de uma pintura de verdade, só no seu ônibus.

Não vale para os ônibus da Fase Extra, que trazem a pintura própria, nem com os materiais no nível baixo. O detalhe do reflexo
segue a qualidade escolhida.

## Teclas

| Tecla | Ação |
|---|---|
| Ctrl+Alt+F8 | Liga e desliga o mod, para comparar com o original |
| Ctrl+Alt+Shift+F8 | Grava `UserData/BetterGraphics_diagnostico.txt` |
| Ctrl+Alt+F12 | Abre e fecha o modo foto |

## Modo foto

Abre pelo botão da câmera, abaixo da seta do menu lateral, pelo atalho ou pelo botão **Modo foto** na página do
BetterGraphics do menu **Mods**. Precisa da PBSLoaderCommonUtils 2.7.0, e o botão da câmera, da PBSLoaderCommonInterface
0.17.0. Jogando sozinho, o jogo congela. Em sala multiplayer ele continua andando, e a foto só abre
com o ônibus parado. A câmera vai até 60 m do ônibus.

Tudo se ajusta no painel que abre à direita, em seis abas:

- **Câmera:** em volta do ônibus ou livre, giro, altura, distância, posição, campo de visão e inclinação. **Enquadrar de
  novo** volta ao enquadramento inicial.
- **Cor:** oito filtros com força ajustável, exposição, contraste, saturação, temperatura e matiz.
- **Efeitos:** desfoque do fundo, brilho das luzes, bordas escuras e granulado. O foco começa na parte mais próxima do
  ônibus.
- **Lataria:** verniz, polimento e espelhado, só no seu ônibus. Começa com a pintura que você usa no jogo.
  Pega as peças que o BetterGraphics enverniza; se o modelo marca a sanfona como lataria, ela espelha junto. Não vale para
  ônibus da Fase Extra nem com os materiais no nível baixo.
- **Céu:** hora do dia e clima. Só com o jogo congelado, porque em sala eles são os mesmos para todos.
- **Foto:** tamanho da imagem, grade de terços e esconder o painel. Para o painel voltar, clique na imagem ou aperte Esc.

**Tirar foto** grava um PNG na pasta de prints do jogo, com `-foto` no fim do nome, sem interface nem grade. O tamanho vai de
1x a 4x a resolução da janela. O jogo para enquanto a foto é desenhada (quase 2 s em 3x e uns 7 s em 4x numa placa de 4 GB), por isso em sala o
limite é 2x. O painel avisa quando a foto não cabe na memória da placa de vídeo: ela ainda sai, mas mais devagar e com
risco de o jogo ficar instável ou fechar.

Cor, efeitos, lataria e céu valem só durante a foto e não mexem nas suas configurações. Cor e efeitos dependem do pós-processamento
do BetterGraphics ligado.

O mouse também trabalha direto na imagem:

| Mouse | Ação |
|---|---|
| Arrastar com o botão esquerdo | Gira a câmera |
| Arrastar com o botão direito | Desloca o enquadramento |
| Roda | Aproxima e afasta |
| Clicar, com o desfoque ligado | Escolhe o que fica em foco |

A interface do jogo e a dos outros mods somem enquanto a foto está aberta.

Para sair, use o botão do painel, o X dele, Esc ou o atalho. O jogo volta como estava.

## Atualizando da 2.0

A configuração começa do zero, nas categorias novas `[BetterGraphics3]` e `[BetterGraphics3_Avancado]` do
`MelonPreferences.cfg`. Os ajustes da 2.0 (`[Realismo]`, `[Lighting]`, `[Sky]`, `[Rain_*]`) não são lidos. Pode
apagar essas categorias do `.cfg`.

## Incompatibilidades

Com o GraficosPlus instalado, o BetterGraphics não liga e avisa na tela: os dois mexem nos mesmos efeitos. O mesmo vale
para duas cópias do BetterGraphics na pasta `Mods`.

## Desenvolvimento

- Shaders: projeto Unity em `Shaders/` (Unity 2020.3.39f1, a mesma versão do jogo). Para gerar
  `Recursos/bettergraphics.shaders`, que vai embutido na DLL:
  `Unity.exe -quit -projectPath Shaders -executeMethod Construir.Pacote`.
- Código: `Core/` não usa a Unity (módulos, efeitos, presets, fila do laboratório); `Engine/` é a parte que roda no
  jogo.
- Laboratório: `--graficos-lab`, junto com `--pbsloadercommoninterface-partida`, entra numa partida e executa os
  comandos de `UserData/GraficosLab/cmd.txt`. A lista de comandos está em `Engine/LabCommands.cs`, e os scripts de
  medida ficam em `lab\` (`bench.py`, `ronda.py`, `medir.py`).
