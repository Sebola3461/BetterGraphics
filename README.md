# BetterGraphics 3.0 (em desenvolvimento)

Versão refeita do BetterGraphics, inspirada no visual do Assetto Corsa EVO e calibrada contra fotos reais de ruas de
São Paulo e Uberlândia. O desenho completo e o andamento estão em [docs/DESENHO-3.0.md](docs/DESENHO-3.0.md). A 2.0
continua no `main` e na tag `BetterGraphics-v2.0.0`.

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

## Teclas

| Tecla | Ação |
|---|---|
| Ctrl+Alt+F8 | Liga e desliga o mod, para comparar com o original |
| Ctrl+Alt+Shift+F8 | Grava `UserData/BetterGraphics_diagnostico.txt` |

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
