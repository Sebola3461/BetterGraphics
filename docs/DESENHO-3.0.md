# BetterGraphics 3.0: desenho (etapa 1)

Branch `remake-3.0` do repositório `L:\pbs_dump\mods\BetterGraphics`. Só desenho: nenhum código foi escrito, nenhum
arquivo da 2.0.0 foi mexido. Data: 2026-11-17. Autora: Aquarela.

Marcas: **[Certo]** evidência no código, nos dumps ou em medida; **[Provável]** inferência forte; **[Suposição]**
lacuna preenchida, a confirmar.

## 0. O que precisa ser dito antes

1. **"Do zero" no código inteiro joga fora calibração que custou 39 commits.** [Certo] A 2.0.0 já tem céu físico,
   deferred próprio com queda física, postes LED calibrados contra `sp_noite_*`, chuva na GPU com abrigo e simulação
   de gotas no para-brisa com teste. O que está ruim na 2.0.0 é a **orquestração** (ver 3.1), não a física dos
   shaders. Proposta: refazer o núcleo, o ciclo de vida, a configuração e o pós; trazer os shaders e os algoritmos
   validados um a um, cada um reentrando só depois de medido contra `metas.md`. Isso continua sendo um remake: nada
   entra por herança, entra por medida.
2. **O que faz o FH6 parecer FH6 quase não depende das peças caras dele.** [Provável] RTGI e reflexos por ray tracing
   não cabem num jogo built-in, DX11 e limitado pelo processador a ~42 fps. O que dá para trazer é a resposta de câmera
   (exposição, curva de tom, saturação, bloom contido), a cor do céu e da sombra, e a resposta de material. É barato em
   GPU, e é onde o estilo mora de verdade. (Referência trocada do AC EVO para o FH6 em 2026-11-18, ver 1.)
3. **O jogo é limitado pelo processador.** [Certo] README da 2.0.0: sem mod ~42 fps, com a 2.0.0 ~36 fps de dia e
   ~31 de noite, chuva forte ~23 (aí a GPU limita), Xeon 2,2 GHz + RX 5500 XT. Custo de efeito aqui é medido em
   **chamadas de desenho e passes de câmera** (faces de sonda, luzes com sombra, material extra), não em ALU de shader.
   Upscaling (FSR, TAA com resolução menor) não ganha fps de dia.
4. **GraficosPlus e BetterGraphics brigam hoje.** [Certo] Os dois usam `Ctrl+Alt+F9`, a mesma categoria
   `[Realismo]` no `MelonPreferences.cfg`, desligam o pós nativo e criam volume PPv2 próprio. O 3.0 não pode rodar
   com o GraficosPlus carregado (ver 3.4).
5. **Há ReShade na pasta do jogo usada nos testes** (`ReShade.ini`, SMAA, SuperDepth3D, ShaderToggler). [Certo]
   Qualquer medida de luminância ou fps tem de ser feita com ele desligado, senão soma pós por cima do mod.

## 1. O que define o visual do Forza Horizon 6

**Troca de referência (usuário, 2026-11-18):** a referência visual passou do Assetto Corsa EVO para o Forza Horizon 6.
As capturas do EVO ficam em `lab\referencias\acevo` só como arquivo. Os números do FH6 estão na seção "Estilo Forza
Horizon 6" de `lab\referencias\metas.md`, medidos em 15 capturas (`lab\referencias\fh6`, origem em `fontes.txt`).

O que a Playground declara (forza.net, artigo "Experience Japan with Ray Tracing", 2026-03-25) [Certo]: ForzaTech em
DX12, saída 4K HDR, reflexos e iluminação global por ray tracing no PC (RTGI "para luz indireta e oclusão do mundo e
dos carros"), DLSS 4/FSR 4/XeSS 2, estações do ano com clima próprio, ciclo dia/noite e Tóquio como cidade grande.
O resto é leitura das capturas: [Certo] para o número medido, [Provável] para o que ele indica do motor.

| # | Elemento do FH6 | O que é (medido ou inferido) | Dá no Unity 2020.3 built-in do jogo? | Custo estimado | Confiança |
|---|---|---|---|---|---|
| 1 | Exposição | de dia o meio-tom fica em p50 84–122 e o estourado em 0,6–1%; nublado e chuva ficam mais escuros que o dia (não são levados ao cinza médio) | Sim: `AutoExposure` do PPv2 + compensação por contexto em EV (dia, noite, nublado, cabine), já no código da E1 | GPU 0,1–0,2 ms | [Certo] o número; [Provável] o método |
| 2 | Curva de tom | contraste alto (p95−p5 203–219 de dia), preto que quase não esmaga (0,5–4,5%), ombro que segura o céu (p99 246–250), branco neutro | Sim: LUT 3D externa (`ToneCurve`, curva GT com pé e ombro) | GPU 0,1–0,2 ms | [Certo] número; [Provável] curva |
| 3 | Cor e saturação | saturada (0,23–0,34 de dia, 0,35–0,38 de noite urbana), céu azul forte (sat até 0,43), sombra azulada B/R 1,26, fim de tarde rosado e quente | Sim: na mesma LUT (saturação, balanço) + céu do módulo Atmosfera (E2) | ~0 (dentro da LUT) | [Certo] |
| 4 | Bloom / glare | contido: halo 1,2–1,7× a média em volta do estourado; forte só em neon, sol e farol | Sim: `Bloom` do PPv2 com limiar alto e intensidade baixa | GPU 0,3–0,6 ms | [Certo] número |
| 5 | Vinheta, grão, aberração | não aparecem nas capturas com HUD; borrão de movimento só em corrida | Desligar os do jogo (MotionBlur, Grain, ChromaticAberration) — já no `GamePostSuppressor` | ganho | [Provável] |
| 6 | Céu e hora do dia | céu de dia azul saturado, fim de tarde rosa/laranja, noite urbana azul-violeta lum ~27 (não preta) | Sim: céu físico da 2.0 (`Atmosphere.cginc`, `PhysicalSky`), recalibrado na E2 | GPU ~0,2 ms | [Certo] (2.0 medida) |
| 7 | GI e oclusão | RTGI: sombra de contato funda (lum 27 sob o carro, 27:1 contra o asfalto ao sol) e luz indireta colorida | Não como no FH6. Alternativas: Radiant GI (já no jogo), luz ambiente do céu com visibilidade, AO em tela do PPv2 (MSVO) | AO 0,5–1 ms GPU | [Provável] |
| 8 | Reflexos | RT nos carros e no ambiente; asfalto molhado reflete forte | Cubemap em tempo real sobre o ônibus + SSR do PPv2. **Sem RT** | sonda: CPU; SSR 0,8–1,5 ms GPU | [Certo] sem RT no built-in |
| 9 | Noite urbana | letreiros estouram (3,7–5,8% da imagem), rua tingida pela cor do neon (lum ~49), céu violeta | Parcial: o mapa do jogo não tem o neon de Tóquio. Exposição e curva de noite, postes LED (E4), bloom só nas fontes | do módulo de luzes | [Provável] |
| 10 | Chuva | sat média cai para 0,12–0,20, céu quase branco, asfalto molhado lum ~83 com reflexo | Sim, peças da 2.0 (molhado, chuva na GPU, gotas no para-brisa) recalibradas na E7 | da 2.0 | [Provável] |
| 11 | Anti-aliasing / upscaling | TAA/DLAA, DLSS/FSR | TAA ou SMAA do PPv2; FSR 1 como passe próprio. Não ganha fps de dia (CPU) | TAA ~0,5 ms | [Certo] dá; [Provável] sem ganho |
| 12 | Ray tracing | reflexos e GI | **Não.** Unity 2020.3 built-in em DX11 não tem DXR | — | [Certo] |

Leitura: os itens 1 a 6 são baratos e carregam quase todo o estilo; é o que a E1 e a E2 entregam. O 7 e o 8 são
onde o FH6 fica fora de alcance (RT); entram como aproximação com custo medido no menu.

## 2. O que o Forza Horizon 6 não cobre

O FH6 cobre rua de cidade de dia e de noite, nublado e chuva (todos com número em `metas.md`). Não cobre o
**interior do ônibus** (o jogo tem cockpit de carro, não salão de passageiros), nem a luz de poste LED brasileira (Tóquio
tem neon e luz amarelada). Para esses, a referência continua sendo foto real, que também serve de limite físico
(preto puro, nuvem de dia limpo sem estourar):

| Cenário | Referência | Situação |
|---|---|---|
| Rua de cidade de dia, nublado, chuva | FH6 (`metas.md`, Estilo Forza Horizon 6) | **Tem número** |
| Noite urbana (céu, rua, letreiros) | FH6; cor dos postes LED pelas fotos `sp_noite_*` | **Tem número** |
| Interior do ônibus (dia e noite) | nenhuma | **Falta referência** (P6) |
| Limites físicos | fotos `sp_*`, `udi_*` | preto puro, nuvem, razão sol/sombra |

## 3. Arquitetura do 3.0

### 3.1 O que está errado na 2.0.0 (o motivo do remake)

[Certo], lido no código:

- `BetterGraphics.cs` chama à mão 18 módulos estáticos em quatro listas (`CenaMudou`, `Manter`, `Quadro`,
  `Restaurar`). Esquecer um módulo numa lista não dá erro, dá estado vazado ao desligar.
- Os módulos se leem por estático (`Pos.Volume`, `Luz.Sky`, `Varredura` chama `Reflexos`), sem dono declarado de
  cada efeito. Quem desliga o pós nativo (`Nativo`) precisa saber do volume do `Pos`.
- Quase tudo é "a cada 1 s, reaplica" (`Manter`), porque o jogo religa coisas. Funciona, mas custa e esconde quem
  religou.
- Patch Harmony próprio em `EnviroSky.Update`/`LateUpdate` (`Luz.cs`), sem passar pelo SDK.
- Configuração em categorias com nomes genéricos (`[Realismo]`, `[Lighting]`, `[Sky]`), uma delas igual à do
  GraficosPlus; e o MelonPreferences guarda o primeiro valor salvo, então padrão novo não chega a quem atualiza.
- Não usa as fachadas do SDK que já existem para hora, clima, vista e veículo.

### 3.2 Módulos

```
BetterGraphicsMod (MelonMod)
 └─ Core
     ├─ ModuleHost        registra módulos, ciclo de vida único: Attach / OnSceneReady / Tick / Detach
     ├─ EffectRegistry    cada efeito tem UM dono (PostStack, Sky, AmbientLight, SunLight, LocalLights,
     │                    Reflections, Wetness, RainFall, VehicleGlass, ...); segundo pedido = erro no log
     ├─ GameStateWatcher  eventos do SDK (fase, cena, mapa, veículo, vista, clima, hora) -> módulos
     ├─ FrameBudget       tempo de CPU por módulo (o Seguro da 2.0), exposto no Lab e num painel
     ├─ Settings          categorias BetterGraphics3_<Módulo>, versão do esquema, ação "Restaurar padrões"
     └─ ShaderPackage     Pacote.cs da 2.0, sem mudança de comportamento
 ├─ Camera      câmera principal: caminho deferred, HDR, AA; pós próprio (exposição EV, LUT, bloom, AO, SSR)
 ├─ Atmosphere  céu físico, sol, luz ambiente do céu, visibilidade do céu, perspectiva aérea
 ├─ Lighting    shading deferred próprio, postes LED, sombras de postes, sombra de contato
 ├─ Materials   regras de material do mapa (fosco/metal), asfalto, verniz, vidros
 ├─ Reflections sonda sobre o ônibus, sonda do salão, SSR
 ├─ Interior    luz das janelas por pixel, exposição de cabine
 ├─ Rain        molhado + abrigo, chuva na GPU, respingos, gotas no para-brisa, limpador
 ├─ NativeStack desliga o pós e os filtros do jogo (dono de "PostStack" junto com Camera)
 └─ Lab/Diag    comandos por arquivo e diagnóstico (mesmo protocolo da 2.0, para os scripts de lab\*.py)
```

Fluxo por quadro: SDK atualiza (prioridade -1000) → `GameStateWatcher` dispara mudanças → módulos com cadência
própria (`Tick` por quadro só onde precisa: sonda, chuva, limpador; o resto por evento + vigia barata) → depois do
Enviro, `Atmosphere` reescreve sol, ambiente e céu → câmera renderiza com os passes dos módulos.

### 3.3 Reaproveitado e refeito

| Peça da 2.0.0 | Destino | Por quê |
|---|---|---|
| `Pacote.cs` (bundle por funções nativas) | **Reaproveitado como está** | Caminho fixado pelo papel; funciona e é pequeno |
| Projeto `Shaders/` + `Construir.Pacote` | **Reaproveitado** (mesmo projeto, mesmo comando) | Mesma versão da Unity do jogo; pipeline já provado |
| `Atmosphere.cginc`, `AtmosphereLut`, `PhysicalSky`, `AerialFog` | Reaproveitado, **recalibrado** | Física certa; os números passam de novo por `metas.md` |
| `DeferredShading`, `DeferredReflections` | Reaproveitado, revisado | É o que dá queda física e energia certa aos postes |
| `RainDropSim`, `GlassMap`, `WiperTracker` + `RainDrops`, `RainGlass` | Reaproveitado | Isolado da Unity, roda em thread e tem teste |
| `RainFall`, `RainSplash`, `Molhado`, `Altura` | Reaproveitado | GPU, CPU só passa parâmetros |
| `Interior.shader` + mapa 3D de janelas | Reaproveitado, recalibrado quando houver referência | Algoritmo bom; falta número |
| `Varredura` (varredura incremental com orçamento) | Reaproveitado como serviço do Core | Resolveu o stutter de 1,3 s |
| `Particulas` (ParticleSystem por funções nativas) | Reaproveitado | Contorno do IL2CPP já resolvido |
| `Lab`, `Diag` e `lab\*.py` | Reaproveitado (mesmo protocolo de comandos) | É o instrumento de medida dos critérios de pronto |
| `BetterGraphics.cs` (loop, listas à mão) | **Refeito** (`ModuleHost`) | Ver 3.1 |
| `Pos`, `Nativo` | **Refeito** (`Camera`, `NativeStack`) | Pós novo (LUT externa, exposição por EV); dono declarado |
| `Luz`, `Ceu` | **Refeito** dentro de `Atmosphere` | Tirar o patch Harmony do Enviro se o SDK ganhar o gancho; usar `Tempo`/`Clima` do SDK |
| `Materiais`, `Chao` | **Refeito** como tabela de regras | Hoje são regras soltas por nome de textura |
| `ClearCoat` | **Refeito** | Material extra só redesenha o último submesh; limitar a lataria e a raio, medir chamadas |
| `Reflexos`, `Vidros`, `GI` | Refeito em cima das mesmas ideias | Custo de sonda é o maior da 2.0; precisa de orçamento explícito |
| `Cfg` (categorias genéricas) | **Refeito** (`Settings`) | Ver 3.1 |

### 3.4 Convivência com o GraficosPlus e com o jogo

- No `OnInitializeMelon`, se o `GraficosPlus` estiver em `MelonBase.RegisteredMelons`, o 3.0 não liga, mostra aviso
  e registra no log. (Também protege da 2.0 duplicada na pasta, pelo mesmo teste.)
- O 3.0 publica em `Dados.Publicar("BetterGraphics", "donoDoPos", true, porVeiculo: false)` quais efeitos ele
  controla, para qualquer outro mod de imagem conferir antes de mexer.
- `Sdk.ModoSeguro` true: o 3.0 fica parado (ele mexe em campos do jogo e no Enviro).
- Atalho próprio sem colisão: `Ctrl+Alt+F8` liga e desliga, `Ctrl+Alt+Shift+F8` grava o diagnóstico (F9 era da 2.0
  e do GraficosPlus; F10 a F12 são de outros mods). Registrado pelo SDK, trocável na página Atalhos.

### 3.5 Pipeline real do jogo

**Medido no jogo na E0 (vale mais que a tabela abaixo):** com o mod desligado desde a abertura, na qualidade 6, a
`MEPCAMERA` roda em `DeferredShading` (valor cru, não `-1`), com HDR ligado, MSAA desligado, PPv2 desligado e alvo de
90 fps (`L:\pbsu\UserData\GraficosLab\inicio_off.txt`). O serializado diz forward/LDR: algo do jogo troca isso em
execução. Segundo o Escafandro, o HDR vem do Enviro (`EnviroSky.SetCameraHDR`) [Provável]; quem grava o caminho
continua em aberto. A câmera da partida nasce como cópia da câmera do menu, por isso o mod só toca a câmera durante a
direção.

Confirmado pelo Escafandro no estado serializado (`data.unity3d` lido com UnityPy, `saida\DummyDll`). O runtime pode
mudar o que está serializado; o dump não tem corpo de método.

| Item | Original do jogo | Fonte | Confiança |
|---|---|---|---|
| Pipeline | Built-in; `GraphicsSettings.m_CustomRenderPipeline` nulo, sem DLL de SRP | globalgamemanagers, DummyDll | [Certo] |
| Caminho | **Forward** (`MEPCAMERA` `m_RenderingPath=1`; tiers em Forward). Deferred é a 2.0 que força (`Pos.cs:41`, `DeferredLighting.cs:38`) | level43, tiers | [Certo] serializado |
| HDR | **Desligado** na câmera (`m_HDR=false`): buffer LDR ARGB32. Tier com FP16 disponível. HDR é a 2.0 que liga (`Pos.cs:43`) | level0/10/43/184 | [Certo] |
| MSAA | 2x só em Very High/Ultra; some em deferred | QualitySettings | [Certo] |
| Espaço de cor | Linear | PlayerSettings | [Certo] |
| Pós | PPv2 (`PostProcessLayer` por `MEPCAMERA`, 5 volumes por cena, 138 perfis com Bloom, ColorGrading, SSR, AO, AutoExposure, DoF, Vignette, ChromaticAberration, MotionBlur, Grain), trocados por qualidade (`TrocaPostProcessingRuntime`). Extras: SleekRender, SunShafts, `AtivaPostProcessSoComChuva` | assets | [Certo] presença; [Suposição] o que está ligado em cada perfil |
| Sombras (Ultra, padrão) | Soft, 4 cascatas (0,067/0,2/0,467), 150 m, DistanceShadowmask, `pixelLightCount` 4; Very High 2 cascatas/70 m; Medium 20 m; Low sem sombra | QualitySettings | [Certo] |
| Luzes | Quase tudo realtime: ~6509 point com sombra soft serializada, 41 directional; praticamente sem lightmap | cenas | [Provável] (mapeamento do enum) |
| Sondas de reflexo | Só 2: uma realtime 256 HDR por script, uma cubemap 512 | cenas | [Certo] |
| Shaders | Standard 2151 materiais, Legacy Diffuse 1684, Standard Specular 141; customs: Car Shader, VIS/Enamel, Glass Reflective, OneClick Glass, RainShader, MirrorReflection, Water, Triplanar, vertex_anim | assets | [Certo] |
| Céu | Enviro (provável v2): Skybox, RaymarchClouds, FlatClouds, EnviroFogRendering, LightShafts, VolumeLight | assets | [Certo] Enviro; [Provável] v2 |
| Terceiros | Radiant GI (por câmera), Sleek Render, Amplify Impostors, Dreamteck Splines | assets | [Certo] |
| Câmeras | 237 componentes, 188 com RenderTexture: GPS (`camGPSsemFog`), espelho (`MirrorReflection`, liga por visibilidade). Por quadro em runtime: medir com `Camera.allCameras` (o Lab já lista) | assets | [Suposição] contagem por quadro |

Consequências para o desenho:

- **Deferred + HDR continua decisão do mod, e é a base do 3.0.** [Provável] Em forward, cada poste além das 4 luzes
  por pixel vira passe extra por objeto (chamadas de desenho, o gargalo); em deferred, cada luz é um volume na tela.
  Molhado, Interior e o shading próprio também dependem do G-buffer. Sem HDR não há exposição nem curva de tom.
  Preço: MSAA some (fica TAA ou SMAA do PPv2), e todo shader sem passe deferred (customs do Car Shader, vidros,
  água, Legacy transparente) cai no forward depois: não recebe Molhado nem o shading próprio. A lista de shaders
  forward-only entra na E0 como medida.
- **Com o mod desligado, o jogo tem de voltar a forward/LDR** (o `Camera` guarda o original, como a 2.0 faz).
- **6509 luzes com sombra serializada**: limitar sombra e alcance por distância (a 2.0 já faz em `DeferredLighting`)
  é requisito, não ajuste.
- **Qualidade do jogo muda cascatas e distância de sombra**: o 3.0 lê `Opcoes`/QualitySettings e não força Ultra;
  os critérios de pronto são medidos em Ultra (padrão do build).
- **Pós do jogo**: MotionBlur, Grain e ChromaticAberration estão em quase todos os perfis; o `NativeStack` os
  desliga junto com SleekRender e SunShafts.

## 4. Uso do SDK

| Fachada | Uso no 3.0 |
|---|---|
| `Sdk.Fase`, `FaseMudou`, `CenaCarregou`, `MapaCarregou`, `VeiculoTrocou`, `Quadro`, `QuadroTardio` | ciclo de vida do `ModuleHost`, no lugar do `OnSceneWasInitialized` + "Manter a cada 1 s" |
| `Sdk.ModoSeguro` | 3.0 parado |
| Mundo: `Tempo.HoraDecimal`, `Noite`, `HoraPassou` | exposição por hora, postes, céu noturno |
| Mundo: `Clima.Chovendo`, `Chuva`, `Molhado`, `Nome`, `Mudou` | molhado (`Molhado` sobe aos poucos), chuva na GPU, exposição do nublado |
| Mundo: `Tempo.Definir/Pausar`, `Clima.Definir/Chover` | Lab (hoje o Lab mexe direto no Enviro) |
| `Vista.Modo`, `Interna`, `Camera`, `Mudou` | exposição de cabine/salão/externa, interior, sonda |
| `Veiculo.Raiz`, `Geracao` | caixa da carroceria, mapa de janelas, para-brisa (reconstruir ao mudar `Geracao`) |
| `Opcoes` (Gráficos) | ler sombras/qualidade do jogo e não brigar com o menu dele |
| `Dados` | publicar os efeitos que o 3.0 controla (3.4) |
| `Salvos.Global` | só se for preciso guardar calibração por mapa; padrão: não usar |
| `PainelMods` (`Nome`, `Faixa`, `Acao`) | menu do mod, sliders, "Restaurar padrões", "Comparar com original" |
| `Paineis` | painel de medida (EV, luminância média, custo por módulo, fps) |
| `Hud` | opcional: custo do mod na tela durante o teste |

**Pedidos ao Ferrolho (PBSLoaderCommonUtils)** — a confirmar com ele, entram na nota `contrato-api`:

1. Gancho `Ganchos.DepoisDoCeu` (depois de `EnviroSky.Update` e `LateUpdate`): é o único patch Harmony da 2.0 e
   todo mod de iluminação precisa dele.
2. Leituras do céu em `Clima`/`Tempo`: direção do sol, cobertura de nuvens, densidade de névoa do preset, zona
   interna do Enviro (túnel). Hoje o mod lê o `EnviroSky` direto.
3. Evento `Vista.CameraMudou` (a câmera principal trocou de objeto, não só de modo), para reaplicar caminho, HDR e
   pós sem vigia.
4. Lista de luzes do mapa (postes) com posição e tipo, se o SDK já as enxerga ao carregar tiles; senão o 3.0 mantém
   a própria varredura.

**Pedidos ao Vitral (PBSLoaderCommonInterface)** — nenhum bloqueia; facilitam:

1. Seções dentro da página do mod (o 3.0 terá várias categorias).
2. "Restaurar padrões" genérico por categoria, já que o problema do MelonPreferences é de todo mod.

## 5. Etapas

Toda medida: máquina de teste, ReShade desligado, `bench.py` (CCS, 10h, céu limpo, cabine, 3 janelas de 6 s) para
fps e `ronda.py` + `regioes.py` para imagem. Referência de fps sem mod: medir de novo na etapa 0 (README diz ~42).
Cada etapa termina com revisão do Crivo e parada para o usuário commitar.

| Etapa | Entrega | Pronto quando (medido) | Riscos |
|---|---|---|---|
| E0 Núcleo | `ModuleHost`, `EffectRegistry`, `GameStateWatcher`, `FrameBudget`, `Settings` com presets, `ShaderPackage`, guarda do GraficosPlus, Lab/Diag; medir câmeras e listar shaders sem passe deferred | compila; fps com o mod = sem mod ±0,5; desligar volta ao original (diag igual); revisão do Crivo sem achado aberto. Sem testes unitários nem cobertura (decisão do usuário) | ciclo de vida do Enviro e da troca de câmera |
| E1 Câmera e pós | exposição por EV (dia/noite/nublado/cabine), LUT externa, bloom | metas do FH6 (`metas.md`, 2026-11-18): asfalto ao sol 12h lum 145–165, sat ≤0,12; saturação média 0,24–0,34; contraste p95−p5 200–220; preto puro ≤4% (jogo: 10–13%); estourado ≤1,5%; nuvem de dia limpo sem estourar; nublado sat 0,13–0,24; céu de noite lum 25–30; capturas do mod lado a lado com as do FH6 (12h, 18h30, 21h, nublado); fps no orçamento relativo (Alto ≤12% dia / 20% noite, Muito Baixo ≤3%) | PPv2 do jogo religado por troca de perfil; LUT externa HDR no PPv2 do jogo (confirmar versão) |
| E2 Atmosfera | céu físico, sol, ambiente do céu, visibilidade, névoa aérea; noite e hora dourada pela altura do sol | metas do FH6 (`metas.md`, 2026-11-18): **18h30 primeiro**: fachada no sol dourada/quente e céu com cor (FH6 tarde ~(227,173,162)), e um olho leigo prefere o mod ao original lado a lado; céu 12h ~(119–184,156–214,208–249); sombra de dia lum ~93, B/R ~1,26 (1,25–1,35); sol/sombra ~7,8:1 linear (6–8); asfalto ao sol 145–165 (pendência da E1: 124); noite céu lum 25–30, B/R ≥1,4 (pendência da E1: lum 13); fotos reais só como limite físico (nuvem de dia limpo não estoura, preto ≤4%); E1 sem regressão (cabine, saturação); desligar volta ao original; fps no ajuste final | Enviro reescreve tudo a cada quadro (sem gancho no SDK: Harmony temporário); Cloudy 1–4 e Foggy renderizam sol |
| E3 Materiais | regras de material do mapa, asfalto, verniz/lataria, vidros | FH6 manda no visual (reflexo e brilho do verniz, asfalto, vidro); cor do ônibus pelas fotos reais (o FH6 não tem ônibus): prata (143,144,139) sat 0,04; laranja (212,109,79) ±10; janela lateral lum ~45; chamadas de desenho +≤5% (medido); folhagem: pendência da E1 (sat 0,60 contra o jogo 0,76 e o FH6), dizer se é material/textura e o que dá sem trocar textura; ao menos 2 ônibus além do Millennium III; sem regressão em 12h/18h30/21h/cabine; desligar volta ao original; fps no ajuste final | mods de ônibus com materiais fora do padrão; shaders só-forward (folhas Tree Creator, água, marcas de pneu); 59 transparentes do ônibus |
| E4 Noite | shading deferred, postes LED, sombras de poste; faróis do ônibus e do tráfego; painel, letreiro e cabine à noite | FH6 manda na noite urbana (céu lum ~27 azulado, rua ~49); fotos `sp_noite_*` dão os limites: chão sob poste lum 60–90 sat ~0,05; entre postes 30–50; razão 2:1–3:1; poste LED branco neutro/frio; vitrine estoura; sombra de poste nítida e longa; cabine à noite com preto ≤ jogo; fps no ajuste final | contagem de luzes por pixel (medida de risco) |
| E5 Reflexos e GI | inventário do que reflete o quê; sondas com orçamento; SSR só se o deferred permitir sem artefato na borda; Radiant GI medido e mantido, ajustado ou trocado | FH6 manda no visual (reflexo do verniz, do vidro e das fachadas; sem vazamento de luz em interiores); dentro do ônibus o reflexo não mostra o céu nem clareia o salão à noite; custo de CPU da sonda ≤1,5 ms por quadro (FrameBudget); fps de tela no ajuste final | sonda é o maior custo; Radiant GI de terceiro |
| E6 Interior | luz das janelas, exposição de cabine | **sem critério até haver fotos** de interior | sem referência |
| E7 Chuva | molhado, chuva GPU, para-brisa | fps chuva forte ≥25 (2.0: 23); metas de chuva **sem foto** | GPU limita; Enviro custa ~20 ms na chuva (README GraficosPlus) |

## 6. Tabela de consenso

Revisão com `engineering:architecture` (decisão e alternativas) e `engineering:system-design` (requisitos, fluxo,
orçamento).

| Decisão | architecture | system-design | Consenso |
|---|---|---|---|
| Remake do código inteiro vs núcleo novo + shaders validados | alternativa B (núcleo novo, shaders por medida) tem menos risco e mesmo ganho de manutenção | requisito não funcional é fps e metas; shaders atuais já cumprem parte | **B**, com a regra "entra por medida" — confirmar com o usuário (P1) |
| Forward/LDR do jogo vs deferred/HDR do mod | deferred é pré-requisito de Molhado, Interior e shading próprio | com milhares de luzes, deferred custa menos CPU que passes extras de forward; HDR exigido pela exposição | Fechado: deferred + HDR, AA por TAA/SMAA, original restaurado ao desligar |
| Dono único por efeito | resolve o acoplamento por estático | evita dupla aplicação (pós do jogo, GraficosPlus, ReShade) | Fechado |
| Evento do SDK vs vigia de 1 s | evento é o contrato; vigia só onde o jogo religa sem avisar | vigia custa CPU num jogo limitado por CPU | Fechado: evento + vigia mínima medida |
| Patch Harmony no Enviro | proposta ao dono da base | ponto único de falha por versão do jogo | Pedir gancho ao Ferrolho; Harmony temporário até lá |
| Orçamento de fps | precisa de número aceito pelo usuário | 2.0: 36 dia / 31 noite / 23 chuva | Proposta: ≥37 / ≥33 / ≥25 — **aberto (P2)** |
| GraficosPlus | conflito de atalho, categoria e efeitos | dois donos do pós | 3.0 recusa ligar com ele; aposentar? **aberto (P3)** |
| Radiant GI | dependência de terceiro dentro do jogo | custo a medir | Medir na E5; manter/trocar **aberto (P4)** |
| Migração de configuração da 2.0 | categorias novas, sem herdar | evita padrão velho preso | Fechado, avisar no README; perder ajustes do jogador **aberto (P5)** |
| Nuvens e neblina volumétricas próprias | opcional | 2–4 ms GPU; só pesa na chuva | Fora do escopo do 3.0; Enviro reiluminado |

## 7. Decisões (usuário e Maestro, 2026-11-17)

O usuário delegou o projeto inteiro e não responde no meio. O que não estiver aqui é decidido dentro destas regras e
registrado neste documento.

- **Renderização:** deferred + HDR é o caminho do mod (mobile não importa). Ao desligar, volta forward/LDR.
- **Presets** são o controle principal: `Ultra`, `Alto`, `Médio`, `Baixo`, `Muito Baixo` (nomes exatos no menu).
  Cada preset diz quais módulos ligam e em que nível. Padrão: `Alto`. Ajustes finos ficam numa seção "Avançado";
  o jogador comum só escolhe o preset.
- **Orçamento de fps** (`bench.py`, ReShade desligado, máquina de teste): `Alto` ≥37 dia / ≥33 noite / ≥25 chuva
  forte; `Ultra` pode custar mais; `Muito Baixo` fica a no máximo 2 fps do jogo sem mod. Substitui a P2.
- **P1:** núcleo novo (ModuleHost, dono único por efeito, eventos do SDK, Settings novas); shaders validados da 2.0
  reentram um a um, só depois de medidos.
- **P3:** o 3.0 recusa ligar com o GraficosPlus carregado (aviso + log). README e catálogo do GraficosPlus não mudam.
- **P4:** o Radiant GI pode sair se a luz própria cumprir as metas com menos custo; decide-se pela medida na E5.
- **P5:** configuração começa do zero, em categorias novas; o README do 3.0 avisa.
- **P6:** não há fotos de interior nem de chuva urbana. Critério **provisório** de E6 e E7: não piorar a calibração
  aceita da 2.0 (mesmas medidas, mesmos ângulos do Lab) e seguir a direção de estilo do FH6 (na E7, a chuva passa a ter número do FH6).
- **P7:** curva de tom puxada para o estilo do FH6 (contraste alto, preto que não esmaga, saturação viva, branco
  neutro), medido em `lab\referencias\fh6` (troca do usuário em 2026-11-18; antes era o preset Natural do AC EVO).
- **Bases:** a PBSLoaderCommonUtils e a PBSLoaderCommonInterface não mudam. Onde o desenho pedia gancho novo (4,
  pedidos ao Ferrolho), o mod usa Harmony temporário e o pedido futuro fica anotado na nota `contrato-api`. O menu de
  presets usa só a API atual da Interface (ver 8).
- **Qualidade:** neste projeto não há testes unitários nem cobertura estilo Sonar (decisão do usuário, vale sobre o
  ARQ Vale). A verificação é compilar e medir no jogo.
- **Testes no jogo:** `L:\pbsu` (sem ReShade: confirmado, sem `dxgi.dll`/`ReShade.ini`), automação de
  `L:\pbs_dump\lab` com `python -I`. O protocolo de comandos do Lab existe no 3.0 desde a E0. O jogo é fechado ao fim
  de cada medida.
- **Git:** sem commit, push, reset ou troca de branch; trabalho no `remake-3.0`. Arquivos da 2.0 substituídos podem
  sair do working tree (estão na tag `BetterGraphics-v2.0.0`).

## 8. Menu de presets com a API atual da Interface

O seletor de enum do menu Mods mostra o identificador do valor (`MuitoBaixo`), e uma Ação fecha o menu a cada clique.
Por isso a qualidade fica num painel (`Paineis.Criar`), com uma chave por preset com o nome exato (`Ultra`, `Alto`,
`Médio`, `Baixo`, `Muito Baixo`), que funciona como botão de opção. O Avançado fica numa seção recolhível do mesmo
painel. A entrada crua `Preset` fica oculta no menu, e a categoria `BetterGraphics3_Avancado` também. O painel aparece
como botão na página do mod. A pergunta foi feita ao Vitral, mas ficou sem resposta (a sessão dele reiniciou); a
decisão saiu da leitura de `TelaMods.cs` e `Paineis.cs`.

## 9. Resultado da E0 (2026-11-17)

- **Custo do mod (FrameBudget, 16 janelas de 10 s, preset Alto):** o passo do mod custa ≈0,001–0,005 ms por quadro e
  a câmera ≈0,001 ms; o Lab custa ≈0,02 ms (só com `--graficos-lab`). Num quadro de ~23,5 ms, isso é menos de 0,05 fps.
- **bench.py (CCS, 10h, céu limpo, cabine), 6 pares alternados na mesma sessão:** sem mod 38,1 / 39,0 / 42,3 / 37,0 /
  41,3 / 35,3 fps; com mod 40,1 / 41,4 / 41,5 / 34,6 / 40,6 / 42,4 fps. As médias são 38,8 e 40,1. O ruído entre
  rodadas (±3 fps, por trânsito e aquecimento) é maior que a tolerância de ±0,5, e o bench não resolve essa diferença.
  O custo vem da medida direta acima; na qualidade 6 a câmera já está em deferred+HDR, então o mod não muda o trabalho
  da GPU.
- **Cena fixa (pedido do Crivo):** parada 2 do CCS, 10h, céu limpo, cabine, física congelada, janelas de 25 s
  alternadas, original forward/LDR (`camcru forward 0`, mod desligado) contra o mod ligado (deferred+HDR). Na
  qualidade 6: forward 74,1 / 78,1 fps, mod 77,3 / 78,2 fps, mediana do quadro 12,0–12,3 ms nos dois; no par já
  aquecido a diferença é +0,1 fps, dentro de ±0,5. O deferred próprio do jogo dá 77,6 fps. Na qualidade 3: forward
  68,4 / 69,1 fps, mod 69,9 / 70,8 fps, mediana 12,1 ms nos dois. O nível 3 liga vsync (`vSyncCount` 1), então esse
  número mistura a espera do monitor: o mod não perde, mas a medida não é limpa. Nesta cena as 348 folhas
  só-forward da CCS estão no quadro e não aparecem como custo.
- **Troca de qualidade com o mod ligado (Crivo, achado 1):** no Lab, com a câmera em forward/LDR e o mod desligado,
  `qualidade 3`, `6` e `4` não mudaram o caminho nem o HDR da `MEPCAMERA` [Certo]. A troca de nível da Unity não
  regrava a câmera, e as opções gráficas do menu do jogo só valem ao recomeçar a viagem (SDK, `Opcoes`), quando a
  troca de cena já recaptura o original. Recapturar o original na troca de qualidade gravaria o valor do próprio mod
  como original. Por isso o `CameraModule` só adota como original o que o jogo grava diferente do que o mod aplicou.
- **Registro (Crivo, achado 10):** o `CameraId` do retrato do jogo é o ponteiro nativo, que a Unity pode reaproveitar
  depois de um Destroy. Hoje a troca de fase e de cena cobre a recarga da câmera; se um módulo depender só de
  `Camera`, trocar por um identificador próprio.
- **Restauração:** a câmera foi posta em forward/LDR pelo Lab (`camcru forward 0`), o mod foi ligado (gravou
  deferred/HDR e guardou o original) e depois desligado. O diagnóstico ficou idêntico, linha a linha, ao de antes de
  ligar.
- **Passes no ônibus (Millennium III):** 633 materiais opacos com passe deferred, nenhum opaco só-forward, 59
  transparentes (Glass Reflective 22, OneClick Glass/Steamy Refract 22, Legacy Transparent/Diffuse 14, partícula 1).
  Entre os Legacy transparentes há uma peça de lataria `matvazio` (`_skin003_transparent_vidro`), que fica fora do
  G-buffer.
- **Passes na cena CCS:** 6438 deferred, 348 opacos só-forward (folhas Tree Creator 344, água FX/Water, marcas de
  pneu) e 299 transparentes. As folhas não vão receber o que for feito no G-buffer (molhado, shading próprio).

## 10b. Correção da E1 (E1b, 2026-11-18)

Pedido do Maestro depois da E1. Capturas e medidas em `L:\pbs_dump\lab\bg3\E1b`, no mesmo formato. O `medidas.txt`
agora traz também saturação, p50 e contraste por região (céu, folhagem, asfalto, outros), com máscaras tiradas da
imagem sem mod.

**Causa do preto na cabine** [Certo, medido]: não era exposição. Ao meio-dia, com a curva antiga, o teto clareava
(67→78) enquanto o painel escurecia (37→18). A curva em S (pé 1,2 e contraste 15 por canal, em volta de 0,18) afundava
as sombras e abria os médios. O jogo sem mod é um corte linear (mais o SleekRender) que, na cabine, cabe inteiro na
faixa (p5 11, p95 229). Qualquer contraste que alargue a faixa corta as duas pontas ao mesmo tempo, e nenhuma
exposição resolve. Correções:

- `ToneCurve`: o contraste vai para a luminância e chega aos canais pela mesma razão, sem mexer na cor. A trava
  `LimitSaturation` garante que a curva por canal não devolva mais saturação do que entrou; o fator sai da equação
  exata, conferida com erro máximo de 3e−16 em 20 mil casos.
- Contraste de cabine próprio (`ContrastCabin`, 0), misturado pelo fator de cabine. A LUT é refeita na thread de
  trabalho em passos de 0,25 e sempre ao chegar dentro ou fora; alternando as câmeras, o pós custa 0,1–0,7 ms por
  janela, fora o pico já conhecido da varredura do supressor.
- Pé de dia em 1,0 (linear). O contraste de fora sobe para 40 e a exposição de dia desce para −2,0 EV, para o meio da
  cena cair perto do pivô 0,18 (antes o pivô ficava abaixo do meio e o contraste só estourava os claros).
- **Noite** (achado 1 da segunda revisão do Crivo): com a adaptação automática, as 21h iam ao cinza médio (asfalto 101,
  contra 45 do jogo). Agora ExposureNightEv é −2,8 e o pé de noite é 0,8, que levanta o céu e as sombras como a
  poluição luminosa das fotos de referência.

**Padrões (PostTuning):** ExposureDayEv −2,0; ExposureNightEv −2,8; ExposureCabinEv +0,15; ExposureCabinNightEv +0,4;
CabinMeteringPercent 45; Contrast 40; ContrastCabin 0; CurveToe 1,0; CurveToeNight 0,8 (faixa do controle passou a
começar em 0,5); Saturation −12; SaturationNight −45; SaturationOvercast −40; Temperature −12; TemperatureNight −25;
Bloom 0,2 com limiar 1,8.

| Medida (mod / jogo) | 12h | 18h30 | 21h | chuva (Light Rain) |
|---|---|---|---|---|
| cabine: preto (meta ≤ jogo e ≤4,5% de dia) | 0,4% / 1,9% | 0,1% / 13,5% | 0,5% / 25,9% | 0,0% / 8,8% |
| cabine: estourado (meta ≤2%) | 0,5% | 0,1% | 0,0% | 0,9% |
| fora: sat média (FH6 dia 0,23–0,34, tarde ≤0,40, chuva ≤0,20 [Suposição]) | 0,32 / 0,40 | 0,37 / 0,76 | 0,19 / 0,52 | 0,13 / 0,36 |
| fora: contraste p95−p5 (FH6 dia 200–220) | 195 / 172 | 170 / 154 | 76 / 96 | 205 / 181 |
| fora: p50 (FH6 dia 84–122, tarde 67–104, noite 58–108) | 113 / 138 | 65 / 59 | 40 / 32 | 79 / 90 |
| fora: estourado / preto | 0,4% / 0,6% | 0,9% / 0,5% | 0,0% / 1,0% | 0,1% / 0,3% |
| 21h: asfalto (meta 40–60) | | | 50 / 44 | |
| 21h: céu de noite (meta 25–30, B/R ≥1,4) | | | 13, B/R 1,47 (vista para o alto) | |

Por região (mod / jogo):

| Região | 12h área | 12h sat | 12h p50 | 12h p95−p5 | 21h sat | 21h p50 |
|---|---|---|---|---|---|---|
| céu | 6% | 0,21 / 0,23 | 211 / 203 | 128 / 78 | — | — |
| folhagem | 29% | 0,60 / 0,76 | 95 / 117 | 117 / 124 | 0,29 / 0,89 | 41 / 33 |
| asfalto | 24% | 0,07 / 0,08 | 138 / 163 | 195 / 169 | 0,04 / 0,10 | 50 / 44 |
| outros (ônibus, muros) | 41% | 0,28 / 0,34 | 90 / 116 | 183 / 172 | 0,16 / 0,39 | 36 / 27 |

Leitura:

- A curva não aumenta a saturação em nenhuma região nem horário. O que ficava acima do FH6 vinha do conteúdo (a
  folhagem do jogo sai com 0,76 sem o mod) e foi trazido para a faixa pela Saturação −12, sem a curva somar cor.
- Contraste das 12h: 195, a 5 da faixa do FH6. A folhagem, que não ganha contraste, é quem segura o número; o asfalto e
  "outros" ganham.
- **Pendências para a E2:** (a) às 18h30 o número passa (sat 0,37), mas a imagem fica acinzentada perto do dourado do
  jogo e do rosa do FH6 (`lado_18h30_fora.jpg`); a cor da hora tem de vir do céu e do sol, não da LUT. (b) Céu de
  noite em lum 13 contra 25–30: subir só o céu sem clarear a rua é trabalho do céu noturno. (c) A noite de fora fica com
  pouco contraste (p95−p5 76), porque a iluminação dos postes é da E4.
- Desligar volta ao original: diagnóstico igual com a vista parada, e igual entre duas leituras sem mexer no mod
  (`E1b\diag_*.txt`). As câmeras dos espelhos entram e saem pela visibilidade quando a câmera acabou de sair da cabine.
- fps: continua adiado por decisão do usuário (2026-11-18, mensagem dele: "nem precisa, vamos ajustar performance no
  final. Manda bala no que precisamos de verdade."). A cena fixa inválida (câmera `interno` em 0,0,0 e picos de
  100–500 ms com e sem o mod) fica para essa fase.
- Referências: das 8 capturas da comunidade, 4 descartadas por sinal de modo foto. Cockpit, nublado e chuva ficam com
  1 captura cada e viram [Suposição] no `metas.md`. **Mexer na régua é decisão do usuário** (achado 4 da segunda
  revisão do Crivo): falta a aprovação dele, a registrar na nota `decisoes-bg3`.

## 11. Resultado da E2 (2026-11-19)

Capturas em `L:\pbs_dump\lab\bg3\E2` (`lado_<hora>_<vista>.jpg` = jogo sem mod | com mod | FH6; `medidas.txt` com
estatísticas por região; `diag_*`). Vistas: fora e cabine na parada 40 do CCS, céu de frente para o sol na parada 60,
fachadas do outro lado na parada 20. O CCS abriu na linha **"9032 10 TS"**, porque a opção de linha da Interface ainda
não existe. Preset Alto.

**Causa do 18h30 cinza da E1b** [Certo, medido]: o fator de noite vinha do relógio (17h30–19h30), então às 18h30 a LUT
já era meia noite (saturação −45, fria, pé 0,8). Tirando só isso, o dourado voltou (sat 0,37 → 0,54). Agora a noite e a
hora dourada vêm da **altura do sol** do objeto Sun do Enviro (às 18h30, 4,8°). A noite entra entre −2° e −10°; o
fator dourado vale de 12° até −2° e esquenta a LUT (`GoldenTemperature` +40, `GoldenSaturation` +25,
`ExposureGoldenEv` −0,3).

**Peças novas:**

- `AtmosphereModule` (dono de Sky, SunLight e AmbientLight) com `EnviroHook` (Harmony temporário em
  `EnviroSky.Update`/`LateUpdate`; pedido do gancho registrado na nota `contrato-api`).
- `PhysicalSky` e `AerialFog`: porta da 2.0 (shaders já no pacote). Rayleigh dá o azul em cima e o rosa perto do sol;
  o sol da cena tem a cor e a força que sobram depois do ar; à noite entra o brilho de cidade.
- Ambiente: de dia vem do céu físico (Skybox + DynamicGI; a sonda dá B/R 1,49). À noite e dentro da cabine vem do
  Enviro em três faixas: de dia o painel recebia só a metade escura do céu, e à noite o céu físico apagava a rua.
- Céu fechado (chuva): céu, névoa, sol e ambiente voltam ao Enviro. O céu físico, validado na 2.0 para céu aberto,
  saía preto e sem névoa.
- LUT: claros guardam a cor (`HighlightColor` 60%), porque o ombro desbotava o laranja do sol para amarelo claro.
  Sombras frias (`ShadowCool` 70, desligado na cabine): a luz do céu já é azul, mas o asfalto do jogo é quente e a
  sombra saía neutra.
- Faixa do `ExposureNightEv` alargada para −5. O `set` do Lab recusa valor fora da faixa do controle (aviso do Crivo).
- Lab: comando `modulos`. Diagnóstico com céu, ambiente, sol, névoa e buffers da câmera.

**Padrões:** SkySunIntensity 3,0; SkyBrightness 6 com sol alto e 1 com sol abaixo de 5° (rampa até 30°: com o céu
claro no entardecer a exposição fechava e apagava o dourado); SkyAmbient 1,2; SkyCityGlow 0,05; ExposureNightEv −2,0
(recalibrado com o céu físico); demais da E1b.

| Meta (FH6 / limite físico) | Mod | Jogo sem mod | Situação |
|---|---|---|---|
| **18h30: fachada no sol dourada, céu com cor** | fachadas laranja-douradas sob céu azul (do lado oposto ao sol), céu rosa-pêssego de frente para o sol (142,123,126) | sépia uniforme, laranja só no clarão do sol | ver leitura abaixo |
| céu 12h (119–184, 156–214, 208–249) | (111,138,177) a (122,152,197), B/R 1,6 | (169,195,229) | na borda baixa da faixa |
| sombra de dia lum ~93, B/R 1,25–1,35 | lum 49–93, B/R 1,03–1,31 (conforme a vista) | B/R 0,91–0,96 | B/R ok sob árvore; vista aberta menos fria |
| sol/sombra 6–8:1 linear | 4,1:1 (vista aberta) a 12:1 (sombra funda de árvore) | 2,2–9,3:1 | depende da sombra; média perto |
| céu de noite lum 25–30, B/R ≥1,4 | 26–31 olhando para o alto; 47 olhando para o horizonte; B/R 1,41–1,52 | 11–15 | perto (pendência da E1 resolvida no alto) |
| asfalto de noite 40–60 | 56 (ExposureNightEv −2,0) | 44–57 | ok |
| E1 sem regressão: cabine preto ≤ jogo e ≤4,5% de dia | 0,4 / 0,0 / 0,6 / 0,0% (12h/18h30/21h/chuva) | 3,3 / 12,9 / 25,6 / 9,1% | ok |
| E1: estourado ≤1,5% fora; preto ≤4% | 0,0–0,1%; 0,3–2,3% | — | ok |
| saturação 12h 0,23–0,34 | 0,32 | 0,36 | ok |
| saturação tarde ≤0,40 | 0,25–0,55 (fachada 0,25; vista do sol 0,55) | 0,66–0,78 | vista do sol acima |
| chuva sat ≤0,20 [Suposição] | 0,07–0,13 | 0,14–0,34 | ok, mais cinza que o FH6 (0,24) |
| desligar volta ao original | diag igual às 12h e às 21h | — | ok |

Leitura:

- **18h30** [Provável, julgamento de imagem]: comparado com a E1b (cinza), as três vistas melhoraram. Na fachada o
  mod tem o contraste quente/frio de uma hora dourada de verdade, e um leigo tende a preferi-lo ao sépia do jogo. De
  frente para o sol, o céu fica rosado como no FH6, com luz rasante no asfalto, mas as árvores ficam mais escuras que
  no jogo. Na vista sob a árvore (fora) o jogo continua mais laranja; ali a preferência é discutível.
- O asfalto do GraficosLab deixou de ser régua: a faixa da vista dos cartões fica na sombra da parede. Sol e sombra
  foram medidos no asfalto do CCS, separando os 30% mais claros dos 30% mais escuros da mesma máscara.
- Chuva: o céu do Enviro com a curva da E1 fica cinza sombrio (p50 58, perto do nível do FH6 nublado), mas menos
  saturado que o FH6. Ajuste fino na E7.
- fps: adiado para o ajuste final (decisão do usuário). Custo novo a medir nessa fase: tabelas do céu (vista 192x108 e
  névoa 2048x32 por quadro), DynamicGI a cada 1,5 s e um passe de tela da névoa aérea.

**Revisão do Crivo (E2), corrigido e medido:**

1. Erro no gancho do Enviro: o `AfterEnviro` roda dentro do `FrameBudget` (seção `atmosphere.enviro`, que agora
   aparece no "quadros"). Se falhar, o módulo sai do gancho e o próximo `Tick` lança, então o host chama o `Fault` e o
   `Disable` devolve o original.
2. Transições:
   a) Histerese da devolução ao Enviro: entrega com o céu 55% fechado e retoma abaixo de 45%. Cobertura medida com
      60 s por clima: Clear Sky, Cloudy 1–4 e Foggy 1 dão 0,00; Light Rain dá 1,00. Nenhum fica perto do limite.
      Entrada da chuva, em série de prints: a média cai de 124 para 51 em ~2 s (o sol físico é cortado conforme o céu
      fecha, com um degrau de −32 na devolução) e volta a 81 quando a exposição se reajusta. Registrado como aceito
      nesta etapa (parecido com entrar num túnel); a mistura fina fica com a E7, dona da chuva.
   b) Ambiente que troca de modo: na noite (cruzando −6°, passos de 0,2°) a média muda −0,2 e o céu −2,6 na troca,
      sem salto visível. A troca pela cabine acontece no mesmo quadro do corte de câmera F1/F2, que já troca a imagem
      inteira: aceita.
   c) A suavização do céu fechado anda uma vez por quadro (guarda por `Time.frameCount`); sol e ambiente reaplicados
      duas vezes são idempotentes.
3. Troca de cena: a captura não depende da ordem entre o gancho do Enviro e o aviso de cena. A névoa é recapturada
   quando a instância do Enviro muda; o ambiente guarda a cena da captura e recaptura quando a cena ativa muda; e o
   aviso de cena devolve a névoa ao Enviro de onde ela foi lida. Sem teste de troca de mapa pelo menu (o Lab não tem
   comando para isso).
4. Matriz da névoa aérea, calculada no gancho do Enviro: usa a pose da câmera de um quadro antes (o MouseOrbit e o
   Lab movem a câmera no LateUpdate) e não acompanha o jitter do TAA. **Gate de release para todos os presets com a
   névoa (Médio, Alto):** o shader tem de usar as matrizes da Unity no desenho, e o pacote tem de ser refeito. Até lá,
   com TAA ligado na câmera (pós Ultra, mesmo forçado pelo Avançado) a névoa aérea fica desligada e vale a do Enviro.
   Conferido no jogo: no Ultra, a névoa do Enviro volta e o buffer da névoa aérea sai da câmera.
5. `CommandBuffer.Release()` ao remover a névoa aérea.
6. `EnviroSun` usa `EnviroSky.instance` (sem busca na cena).
7. Custos (DynamicGI a cada 1,5 s, tabelas do céu por quadro): ficam para o ajuste de fps.

## 11b. Correção do fim de tarde (E2b, 2026-11-19)

Pedido do Maestro: o 18h30 da E2 ainda não passava (céu escuro e manchado, asfalto frio, árvores escuras contra o
sol). Capturas em `L:\pbs_dump\lab\bg3\E2b`, no mesmo formato.

**Causas medidas:**

1. **Asfalto frio:** com o sol a 4,8° a luz direta quase não chega no chão (cos 85° ≈ 0,08), e ele fica iluminado
   quase só pelo ambiente. O do céu físico é dominado pelo azul do alto, e dava B/R 1,19. **Correção:** o ambiente
   passa a ser a cor que o Enviro calcula para a hora (azulada de dia, laranja no fim de tarde), em três faixas e
   escalada de dia (`SkyAmbient` 2). De dia a faixa de cima puxa para o azul (`DaySkyBlue` 0,55; some com o sol
   baixo, à noite e na cabine), o que mantém a sombra fria do meio-dia. Saiu o DynamicGI a cada 1,5 s.
2. **Céu escuro:** com o sol baixo o céu claro ocupa boa parte da tela e a exposição automática fechava, apagando o céu
   e o primeiro plano. **Correção:** na hora dourada a medição ignora os tons acima do percentil 75
   (`GoldenMeteringTop`), e o céu físico com sol baixo fica no mesmo brilho do de sol alto (`SkyBrightnessLowSun` 6).
   A cena desce `ExposureGoldenEv` −0,7, porque ficava mais clara que o FH6.
3. **Céu bege, não rosa:** a temperatura só soma amarelo. **Correção:** tom magenta na hora dourada (`GoldenTint` 50:
   tira verde na LUT).
4. **Nuvens marrom-escuras:** sem a névoa do Enviro no céu (que o céu físico zerava) as nuvens perto do sol perdiam o
   dourado do horizonte. **Correção:** `SkyEnviroFog` 100% e exposição das nuvens ×3 (`CloudExposure`; guardada e
   devolvida ao desligar). Do lado oposto ao sol elas continuam mais escuras que o céu azul atrás delas.
5. **Céu oliva numa sessão recém-aberta** [Certo, reproduzido]: com neblina densa (Foggy 1 = 7/km, ou névoa do clima
   salvo enquanto o Enviro faz a transição) o céu físico apaga o sol no ar e fica marrom-oliva. **Correção:** neblina
   acima de ~1/km conta como céu fechado e devolve céu, névoa, sol e ambiente ao Enviro, como a chuva. Medido: Clear e
   Cloudy 1–4 ficam com cobertura 0; Foggy 1 e chuva, com 1.

| Meta (Maestro, E2b) | Mod | Jogo sem mod | Situação |
|---|---|---|---|
| céu do lado do sol lum 170–200, rosa/pêssego | 189, (192,180,186) | 148, (161,148,115) | ok |
| céu do lado oposto azul-lavanda claro, não mais escuro que as fachadas | 187, (168,182,204) | 126, oliva | ok |
| asfalto médio B/R ≤1,15 às 18h30 | 0,53–0,73 | 0,70–0,88 | ok |
| preto puro da vista fora ≤ jogo | 0,6% | 0,9% | ok |
| sem regressão às 12h | sat 0,34; contraste 202; sombra B/R 1,34 sob árvore e 0,95 aberta; sol/sombra 3,9–13:1; céu (123,148,184) | — | ok |
| sem regressão às 21h | preto fora 2,1% (jogo 4,7%); céu lum 33 B/R 1,55 | céu 12 | ok (céu um pouco acima de 30) |
| sem regressão na cabine | preto 0,4 / 0,0 / 0,6 / 0,0% (12h/18h30/21h/chuva) | 2,8 / 12,8 / 25,7 / 5,8% | ok |
| desligar volta ao original | igual, fora as câmeras dos espelhos, que variam entre duas leituras sem mexer no mod | — | ok |

Leitura das folhas `lado_18h30_*` [Provável, julgamento de imagem]:
- **Fachada:** fachadas douradas, chão quente e céu azul-lavanda; o jogo é sépia.
- **Céu:** rosa-lavanda de frente para o sol, perto do FH6.
- **Fora:** céu pastel e chão quente; o jogo é mais alaranjado e saturado. É diferença de estilo, e o mod fica mais
  perto do FH6.

**Revisão do Crivo (E2b):** sem achado médio nem bloqueador. Baixos tratados:
1. A névoa do céu do Enviro muda com o clima (1,234 limpo, 1,055 Cloudy 4, 2,0 Foggy): a base passou a seguir a
   regra do sol (o que não é o valor escrito vira a base). A exposição das nuvens é 1,5 em todos os climas. Diag igual
   ao desligar mesmo com a troca Cloudy 4 → Clear no meio, com o mod ligado.
2. Zona de interior do Enviro (túnel, garagem): vale o ambiente do jogo, sem a escala de dia. **Verificação de jogo
   pendente:** num túnel do mapa, o ambiente com o mod não pode ficar mais claro que sem ele (o Lab não tem posição
   de túnel). O `interiorMode` é booleano: ao entrar no túnel a escala de dia sai de uma vez; se o Enviro não suavizar
   a cor dele no interior, aparece um salto. Conferir junto com o teste do túnel.
3. O tint magenta tira verde e escurece ~7% na hora dourada; a calibração do 18h30 foi feita com isso (registrado no
   código).
5. Amanhecer limpo (5h30, 6h, 6h30): neblina 0,071/km e céu fechado 0,00, sem devolução indevida ao Enviro.
6. O diagnóstico lista as câmeras com textura (espelhos, GPS) só pelo nome, inclusive as desligadas, e a comparação
   voltou a ser mecânica: duas leituras sem mexer no mod são iguais.

**Notas para o ajuste de fps:** a seção `atmosphere.enviro` tem picos periódicos de 3–5 ms (provável refazer das tabelas
fixas quando a neblina anda mais de 1%) e 75 ms na primeira carga dos shaders.

## 12. Resultado da E3 Materiais (2026-11-19)

Capturas em `L:\pbs_dump\lab\bg3\E3`: série completa (`lado_<condição>_<vista>.jpg`, mesmas vistas da E2b) e vistas de
perto de três ônibus (`lado_<ônibus>_{sol,sombra,close_sol,close_sombra}_{off,on}.png`, parada 60, 10h, céu limpo).
Diagnósticos `diag_*`. Mapa CCS, preset Alto; o CCS abriu na linha **"9032 10 TS"** (a opção de linha da Interface
ainda não existe; pedido 9166 10).

**O que entrou:**
- `RendererScan`: a Varredura da 2.0, uma para o mod todo. Lista da cena a cada 30 s e só com a fila vazia, trabalho
  com orçamento por quadro (1 ms), cada renderer visto uma vez. A chave é o par objeto gerenciado + nativo
  (`m_CachedPtr`, 0x10): o endereço gerenciado de um objeto destruído volta para outro (visto no diag).
- `MapSurfaces`: o semimetal falso do carregador do mapa vira dielétrico fosco (metal de verdade pelo nome) e o
  asfalto e a calçada "wet" ganham reflexo leve no seco. A regra das folhas da 2.0 saiu (abaixo).
- `VehicleSurfaces`: verniz ClearCoat nas peças "_ref" (material a mais, só peças de um material e um submesh) e vidro
  `VehicleGlass` no lugar do "Glass Reflective" e do "OneClick Glass" seco. O "Steamy Refract" (janela molhada que o
  jogo liga na chuva) fica com o jogo até a E7. O vidro desenha a textura do vidro do jogo onde ela é opaca: os
  adesivos dos mods de ônibus (listras do Move BH) continuam.
- `SkyReflection` (dos materiais): sonda só do céu que segue a câmera, refeita a cada 4 s (64 px, todas as faces de uma
  vez), com a mesma importância das sondas do jogo. A sonda global do Enviro (GlobalReflections, tempo real) nunca é
  renderizada no jogo e sai preta: ela, e qualquer sonda em tempo real sem textura, fica desligada enquanto a nossa
  estiver ativa e volta ao desligar. A sonda do ônibus (cubemap do autor do mod) e sonda local de túnel ou garagem de
  outro mapa continuam ganhando onde existem. Sem câmera de jogo (menu, Garagem) a sonda sai; em zona de interior do
  Enviro a intensidade cai para 0,15.
- Vidro: lê o céu dessa sonda direto (`_BG_SkyCube`): a sonda do ônibus quase não reflete, e a janela virava um buraco.
  O reflexo cai olhando para o horizonte e para baixo (`GlassHorizonReflection` 0,35), onde estariam prédios e rua.
- Ambiente de dia: a luz dos lados e de baixo (Trilight equator e ground) sai do azul cru do Enviro para o cinza
  (`DayHorizonNeutral` 0,85). Some com o sol baixo e à noite, como o `DaySkyBlue`.
- Restauração pela regra do valor escrito: material e parâmetro que o jogo trocou depois ficam como o jogo deixou.
- Diagnóstico: sondas da cena (ligada, modo, importância, textura) e o arquivo `.materiais.txt` com cada material e
  renderer pelo ponteiro (`MaterialsFingerprint`).

**Padrões:** MapGloss 0,2; MapMetalGloss 0,6; AsphaltDryGloss 0,3; CoatSmoothness 0,95; CoatStrength 0,6;
PaintBaseSmoothness 0,5; GlassSideTransmission 0,6; GlassFrontTransmission 0,85; GlassInsideTransmission 0,9;
GlassInsideReflection 0,1; GlassHorizonReflection 0,35; DayHorizonNeutral 0,85; MaterialScanMs 1.

**Metas (ao sol, 10h, vista lateral a 9 m; entre parênteses, sem o mod):**

| Meta | Millennium III | Neobus Mega Plus | Move BH (Millennium BRT 2012) | Situação |
|---|---|---|---|---|
| prata/branco no sol sat 0,04 (foto) | 0,023 (0,021; 0,106 antes do ambiente neutro) | pintura vermelha nesta rodada | cinza 0,069 (0,069) | ok |
| laranja (212,109,79) ±10 (foto) | — | — | — | sem ônibus laranja instalado: não medido |
| janela lateral lum ~45 (foto) | 41–42 (76), interior visível | 32 (27) | 14 (24) | ok no vidro trocado |
| chamadas de desenho +≤5% | +0,49 a +0,81% | +0,13 a +0,22% | +0,53 a +0,55% | ok |

- **Neobus:** o vidro das janelas é "Legacy Shaders/Transparent/Diffuse" e não é trocado (vidros 0). **Move BH:** o
  fumê do próprio ônibus já é escuro, e o vidro dele leva adesivo pintado.
- **Tinta saturada** [Certo]: verde-azulado do Move BH sat 0,59 → 0,47; vermelho do Neobus 0,87 → 0,70. Com o módulo
  de materiais desligado e o resto ligado, a queda é maior: a causa é a LUT e a luz da E1/E2 (`LimitSaturation`), não o
  verniz. Sem meta de foto para tinta saturada; fica para o ajuste da LUT.

**Folhagem (pendência da E1):** é a textura. O albedo das folhas é saturado; a cor do material só multiplica, e
escurecê-la escurece a copa sem dessaturar. A regra da 2.0 (cor × 0,4 nas folhas do Tree Creator sem mapa de
translucidez) deixou a árvore de perto preta vista de baixo (lum 26 contra 73 sem a regra) e saiu. A versão que
reduzia só a cor de translucidez não achou nenhuma folha (as do CCS não têm `_TranslucencyColor`). Sem trocar textura,
o que resta é a LUT, e ela já basta: folhagem às 12h fora sat 0,60 (jogo 0,75; FH6 0,44 a 0,70 nas capturas de
gameplay e na vista de Tóquio), na faixa do FH6.

**Riscos pedidos:**
- Mods de ônibus fora do padrão: três testados (Millennium III, Neobus Mega Plus biarticulado, Millennium BRT 2012 Move
  BH). Vidros vistos: "Glass Reflective" (trocado), "OneClick Glass/Steamy Refract" (molhado, não trocado), "Legacy
  Shaders/Transparent/Diffuse" (itinerário, sombra falsa, vidro do Neobus: não trocados).
- Shaders só-forward: folhas do Tree Creator, água e marcas de pneu não são tocados. O `VehicleGlass` é transparente
  ForwardBase.
- Transparentes do ônibus: só os vidros de material único com os shaders acima (22 no Millennium III, 35 no Move BH,
  no seco). Os demais ficam como estão.

**Regressão (série completa final contra a E2b, `_on`):** sem regressão. Por região, p50 e saturação dentro de poucos
pontos em 12h, 18h30, 21h e nublado, fora, céu, fachada e cabine. Maiores desvios: cabine às 12h "outros" 59 → 73 (o
painel sai menos no preto, para-brisa limpo), folhagem às 12h fora 113 → 103 (sem o verde-menta), asfalto às 21h fora
75 → 60. Preto e estourado: fora 1,0/0,2% (12h), 0,3/0,0% (18h30), 1,8/0,0% (21h), 0,3/0,0% (nublado); cabine
0,0/0,0%, 0,0/0,0%, 1,8/0,0%, 0,0/0,1%.

**Desligar volta ao original** (`diag_<hora>_original.txt` × `diag_<hora>_depois_de_desligar.txt`): fora a linha de
materiais (resumo da cena inteira, que muda com tráfego e pedestres), igual linha a linha; a única outra diferença é
"pacote de shaders aberto", que fica aberto depois do primeiro uso. A GlobalReflections volta ligada. Materiais pelo
`.materiais.txt`, só nos objetos presentes nos dois momentos: 12h, 2801 materiais e 5951 renderers em comum, 0
diferenças; 21h, 2561 e 6198, 0 diferenças. Controle com o mod ligado: 1321–1322 materiais e 42–44 renderers diferentes.

**Revisão do Crivo (E3):**
1. Chaves por ponteiro nos dicionários de veículo: o clone do vidro guarda o material de origem e só é reaproveitado
   se ele bater; verniz e vidro conferem o renderer guardado e descartam a entrada morta; mapa, asfalto e tinta
   conferem o material.
2. Sonda do céu ganhando das sondas do jogo e ativa no menu: importância igual à do jogo, só a sonda em tempo real sem
   textura é desligada (e devolvida), vidro lê o céu por textura própria, sonda sai sem câmera de jogo e cai em zona de
   interior do Enviro. **Aberto como gate:** túnel de dia, mod ligado e desligado (o CCS não tem túnel; junta com o
   gate (c) da E2b).
3. Restauração pela regra do valor escrito (materiais e parâmetros).
4. Sonda passou da atmosfera para os materiais: o vidro não depende mais do módulo de atmosfera.
5. Verniz no tráfego: medir as chamadas com tráfego cheio no ajuste de fps.

**Revisão do Crivo (E3, segunda rodada):** 1 a 4 fechados; dois novos, corrigidos.
6. Entradas mortas em sessão longa (médio): poda a cada 10 s. Sai a entrada de verniz e vidro de renderer destruído,
   o clone de vidro cujo material de origem sumiu (com `Destroy`), a tinta que nenhum verniz vivo usa (de volta ao
   original pela regra do valor escrito) e o material do mapa destruído. O conjunto de renderers vistos é refeito com a
   lista da cena a cada 30 s. Medido em 20 min com teleporte entre três paradas (tráfego nasce e some): entradas de
   veículo 95 → 632 antes da poda e 99–127 depois; renderers vistos 7 mil → 23 mil antes e ~7,5 mil depois. A memória
   total sobe +101 MB em 18 min com o mod ligado (antes e depois da poda) e também com o mod desligado (3839 → 3940
   MB): é do jogo, não do mod.
7. A sonda silenciada exigia só "tempo real sem textura" (baixo): agora também atualização por script (como a
   GlobalReflections do Enviro); sonda de quadro a quadro ou de início que ainda não renderizou fica ligada.

**fps** (ajuste final): a lista da cena (`FindObjectsOfType<Renderer>`) custa 7–9 ms a cada 30 s (`[lento]
materials`); a sonda do céu soma um cubemap de 64 px a cada 4 s; verniz no tráfego (achado 5).

**Pendência da E3 resolvida no início da E4 (vidro do Move BH):** regra do Maestro: o vidro trocado nunca fica mais
escuro que o do jogo quando o do jogo já está abaixo da meta (lum do mod ≥ min(jogo, 45)) e o interior continua
visível de dia. A textura do vidro do jogo passou a ser composta por alfa como no jogo (fumê pintado nela vale no lugar
do fumê do mod, sem somar) e a transmissão lateral foi a 0,9. Medido (10h, lado a 9 m; jogo entre parênteses):
Millennium III 53–63 (73–78), Move BH 30 e 50 (24 e 43), interior visível nos três de perto. Neobus 28 (64): o vidro dele
é Legacy Transparent, não trocado; a região mostra árvores e interior através dele, escurecidos pela curva do mod.

## 13. Resultado da E4 Noite (2026-11-19)

Capturas em `L:\pbs_dump\lab\bg3\E4`: série completa (`lado_<condição>_<vista>.jpg`), noite em `lado_<hora>_<vista>_{off,on}.png`
(21h, 23h, 5h30; vistas poste, farol, fachada, cabine) e os outros dois ônibus às 21h (`lado_{neobus,movebh}_21_*`).
Medidas em `medidas_noite.txt`; diagnósticos `diag_21h_*`. Mapa CCS, preset Alto; o CCS abriu na linha **"9032 10 TS"**
(pedido 9166 10; a Interface ainda não tem a opção).

**Como o jogo monta a noite** (Escafandro + levantamento no jogo, comando `luzes` do Lab): postes são `luzDaRua` com
`luzReal`/`luzReal2` (Point, cor sódio (0,84; 0,84; 0,66), intensidade 1, alcance 15 m, sem sombra), ligados pelo
jogo por distância (`MepMobileControls.distLuzRealPraAtivar` 300 m) e reescritos por `LigaDesligaLuz`. 167 Point ativas
no CCS às 21h; `usarSombrasDeNoite` desligado. Farol do jogador: Spot "luz_low_beam_fixa_" (alcance 25 m, 76°).
Tráfego: Spot `luzFarolReal` em `NovoAI_SegueWaypoint`. Semáforos: Point de cor pura. Letreiro e painel: emissivo.

**O que entrou (`LightingModule`, efeito `LocalLights`):**
- Postes: cor de LED pelo kelvin (6000 K = (1,00; 0,97; 0,93), conversão própria: o `Mathf.CorrelatedColorTemperatureToRGB`
  dava 5000 K mais quente que o sódio), força ×0,8 e alcance ×1,15 sobre o valor do jogo. O jogo reescreve a
  intensidade pela distância: o mod guarda o valor do jogo e escreve sempre um múltiplo dele (valor atual diferente do
  escrito vira a nova base). Desligar devolve só o que ainda está como o mod deixou.
- Sombra dura nos postes mais próximos da câmera até 60 m: 4 no Alto, 8 no Ultra (força 0,85).
- Farol do jogador com sombra suave (Médio e acima); faróis do tráfego com força e alcance ajustáveis (padrão do jogo).
- Semáforos (Point de cor pura fora dos postes) com força ×0,3: sob o LED branco o vermelho pintava faixa e poste de
  rosa (vermelho da faixa 94 → 77).
- Lab: `luzes` (luzes ativas por tipo, chaves de luz real do jogo, spots, luzes por pixel numa grade de 48×27 raios),
  `poste K` (câmera de pé olhando o chão sob o K-ésimo poste e o meio até o vizinho, com as posições na imagem),
  `farol` (liga o farol baixo pelo SDK). O diagnóstico lista as luzes por ponteiro no `.materiais.txt`.

**Padrões:** LampKelvin 6000; LampIntensity 0,8; LampRange 1,15; LampShadowStrength 0,85; LampShadowDistance 60;
HeadlightIntensity 1; HeadlightRange 1; SignalIntensity 0,3.

**Metas (poste 4 da parada 60, chão de asfalto/calçada; entre parênteses, sem o mod):**

| Meta | 21h | 23h | 5h30 (amanhecer) |
|---|---|---|---|
| chão sob poste lum 60–90, sat ~0,05 (foto) | 86, sat 0,12 (62, 0,10) | 88, 0,12 (62, 0,09) | 114 (67): luz do dia somada |
| entre postes lum 30–50 (foto) | 31 (19) | 36 (22) | 51 (25) |
| razão 2:1–3:1 (foto) | 2,7 (3,2) | 2,5 (2,9) | 2,2 |
| LED branco neutro/frio (foto) | 6000 K, poça neutra | idem | idem |
| céu de noite lum ~27 azulado (FH6), B/R ≥ 1,4 | 35, B/R 1,48 (11) | 39, 1,50 (12) | 140 (amanhecer) |
| rua comum 40–60 (FH6 49) | série 21h fora: asfalto 78 (60 na E3; 52 sem mod) | | |
| cabine à noite: preto ≤ jogo | 2,6% (28,8%) | 0,6% (28,2%) | 0,5% (22,0%) |
| fachada só pelo poste ~lum 40 (foto) | 49 (30) | 44 (28) | 96 |
| vitrine estoura (foto) | estourado 0% nas vistas: o CCS não tem vitrine acesa nelas; sem medida | | |
| sombra de poste nítida e longa | sombra dura nos 4 postes mais próximos (Alto) | | |

- A sat 0,12 sob o poste já é 0,10 sem o mod: vem da textura do chão, não da cor da luz.
- O céu de noite fica um pouco acima da meta (35–39 contra ~27) na vista de poste; na vista de frente do ônibus
  mede 27 (B/R 1,8). A exposição muda com o clarão do poste no quadro.
- Asfalto da rua às 21h na série: 78, acima da faixa 40–60 do FH6 [Provável: a vista "fora" tem um poste a 14 m];
  na vista de poste o chão entre postes fica em 31–36.
- **Faróis:** com o ônibus parado no ponto, a poça do farol baixo fica sob o painel e não muda a região medida da
  calçada; ficaram com a força do jogo e sombra suave. Calibrar com o ônibus em movimento fica para a E6 (cabine).
- **Letreiro e painel:** emissivos do jogo, legíveis com o mod (`lado_21_farol_on`, `lado_movebh_21_farol_on`); o mod
  não mexe neles.

**Luzes por pixel** (medida de risco; grade de raios, luzes Point/Spot que alcançam cada ponto): poste 1,75–1,82 de
média, máximo 4; farol 1,35–1,60, máximo 3; fachada 0,31–0,34, máximo 2; cabine 1,64–1,65, máximo 3; nenhum ponto
com mais de 4 em nenhuma vista e hora.

**Ônibus:** Millennium III (série e vistas), Neobus Mega Plus e Move BH às 21h (farol e lado): faróis, letreiro e
lateral sem diferença de comportamento. O retângulo branco no Move BH é o letreiro lateral dele (aparece sem o mod).

**Regressão (série completa contra a E3):** 12h, 18h30 e nublado sem mudança (os postes só acendem à noite); 21h:
asfalto fora 60 → 78 e cabine 23 → 36 (LED branco no lugar do sódio), céu igual; preto ≤ 2,3% e estourado ≤ 0,7%.

**Desligar volta ao original** (início com o mod desligado, `diag_21h_original.txt` × `diag_21h_depois_de_desligar.txt`):
diagnóstico igual linha a linha, fora a linha de materiais e o "pacote aberto"; `.materiais.txt`: 1056 luzes, 2619
materiais e 6243 renderers em comum, 0 diferenças. Controle com o mod ligado: 1052 luzes diferentes.

**Revisão do Crivo (E4):**
1. Semáforo pela cor pegava freio, lanterna e seta de veículo: agora é luz de classe de semáforo do jogo
   (MEPAI_TrafficLights*, SemaforosModMapa, TrafficLightsEU pelos campos lightsource_*, FCG.TrafficLight*) ou luz colorida
   avulsa do mapa (cor pura, solta na raiz, só Transform e Light: é assim que o CCS cria as vermelhas e verdes, sem
   dono identificável). Luz de veículo sempre tem pai e não entra. Faixa sob o semáforo: vermelho 94 → 77 (sem o mod 71).
2. Farol só é Spot que aponta para a frente da raiz (produto escalar > 0,7) e fica na metade da frente; Spot de salão ou
   cabine fica fora. O farol do jogador continua reconhecido.
3. Cache de luzes ignoradas com o par gerenciado + nativo; luzes mortas podadas a cada descoberta.
4. Histerese na sombra dos postes: quem tem sombra só perde ao sair dos N+1 mais próximos ou passar 5 m do limite.
5. Sombra de Point é cubemap (6 passes por luz): primeira medida do ajuste de fps no Ultra à noite; se pesar, Ultra = 4
   e Alto = 2.
Revalidado: diag com início limpo, 1057 luzes, 2653 materiais e 6300 renderers em comum, 0 diferenças.

**fps** (ajuste final): sombras de poste (4 cubemaps de sombra no Alto, 8 no Ultra) e do farol; a lista de luzes a
cada 2 s; ordenação dos postes a cada 0,5 s.

## 13b. Correção da noite (E4b, 2026-11-19)

O Maestro recusou a noite da E4: lavada e cinza, "entardecer nublado" (rua p5/p50/p95 17/38/123 contra 9/28/105 do jogo
e 4–18/58–108/238–252 do FH6; cabine 15/50/147 com teto cinza claro). A meta "preto ≤ jogo" escondia o problema.
Capturas em `L:\pbs_dump\lab\bg3\E4b` (`lado_<hora>h_<vista>.jpg` = jogo | mod | FH6 noite; `n_*` cruas; `serie.log`;
`diag_21h_*`).

**Causas, medidas uma a uma (21h, CCS):**
1. **Ambiente da noite** (a principal): o ambiente do jogo à noite iluminava rua e salão por igual. Com ele inteiro a rua
   ia a p5 34 e p50 86; com 0,3, p5 9 e p50 57 (mesma vista e mesmos demais ajustes).
2. **Nuvens à noite:** o reforço de dia das nuvens (×3) continuava à noite e deixava o céu cinza-claro (lum 103 contra
   12 do jogo): a exposição delas vai para a da noite junto com o sol (`NightCloudExposure` 0,4).
3. **Curva da noite:** pé 0,8 (abaixo de 1 levanta os escuros, pensado para a poluição luminosa) e exposição −2 EV
   seguravam as luzes em p95 ~123. Pé 1,12 e −0,1 EV dão pretos fundos e luzes acima de 180.
4. **Lua:** com a exposição nova, o luar do Enviro deixava a rua sem poste cinza-clara (fachada p50 79 contra 31): a
   direcional da noite fica a ×0,5 (`MoonLight`).
5. **Céu:** o brilho da cidade calibrado com −2 EV ficou forte demais: `SkyCityGlow` 0,05 → 0,01.
6. **Cabine:** o pé da rua esmagava o interior (preto 31%): a cabine à noite tem o seu (`CurveToeNightCabin` 1,1) e
   exposição −0,9 EV.
Descartados pela medida: a direcional não é escrita pelo mod à noite (o "sol na cena 2,7" do resumo era valor velho);
o mínimo de adaptação da noite não muda nada (mesmos números em −2,9, −1,0 e −0,5); o ambiente extra só na cabine não
mudava o teto; bloom mais forte não sobe o p95 (as fontes de luz ocupam menos de 5% da tela).

**Padrões novos:** ExposureNightEv −0,1 (era −2,0); ExposureCabinNightEv −0,9 (era +0,4); CurveToeNight 1,12 (era 0,8);
CurveToeNightCabin 1,1 (novo); NightAmbient 0,3 (novo); NightCloudExposure 0,4 (novo); MoonLight 0,5 (novo);
SkyCityGlow 0,01 (era 0,05).

**Metas (imagem inteira; sem o mod entre parênteses):**

| Meta | 21h | 23h |
|---|---|---|
| rua (vista fora) p5 ≤ 10, p95 ≥ 180, faixa ≥ 160 | 9 / 71 / 202, faixa 193 (7 / 22 / 96) | 6 / 46 / 190, faixa 183 (8 / 21 / 96) |
| rua (vista fora) preto ≤ 4% | **4,3%** (6,2%) | **7,5%** (5,0%) |
| rua (vista céu, avenida) p5 ≤ 10, p95 ≥ 180 | 7 / 54 / **178**, preto **6,0%** | 8 / 42 / **170**, preto **5,0%** |
| céu lum 20–30, B/R ≥ 1,3, nunca mais claro que fachada iluminada | **44**, B/R 1,91 | 32, B/R 1,72 |
| poça sob poste ≥ 2× entre postes | 86 / 31 = 2,8 (E4, mesma luz de poste) | 88 / 36 = 2,4 |
| cabine p50 ≤ 32, preto 2–8% | 29, 3,3% (21, 32,4%) | 30, 3,3% (21, 31,8%) |
| cabine: teto escuro | 32 (31) | 32 (31) |
| rua só de luar (fachada) | p50 62 (31) | p50 46 (28) |
| FH6 noite (referência) | corrida 4 / 58 / 238, preto 7,7%; neon 18 / 108 / 252 | |

Em negrito, o que fica fora. O preto puro e o p5 puxam em sentidos opostos de vista para vista (pé mais alto fecha o
p5 e passa o preto, como o próprio FH6: corrida p5 4 com preto 7,7%, neon p5 18 com preto 0%); o p95 da avenida só
passa de 180 iluminando o que é luar, o que lava a cena (o motivo da recusa). O céu oscila com as nuvens que passam
pela região medida (32–44 com o mesmo ajuste). A rua só de luar continua 2× a do jogo.

**Regressão (série completa contra a E4):** 12h, 18h30 e nublado iguais (p50 por região dentro de poucos pontos);
preto ≤ 0,9% e estourado ≤ 0,4% de dia. Três ônibus (`n_{neobus,movebh}_21_*` e `_10_lado_on`).

**Revisão do Crivo (E4b):** sem bug de código.
1. Transição da lua (verificada em série, 18h30 → 20h30): a cor vem do Enviro em todo quadro (lua (0,30; 0,33; 0,44));
   havia um degrau quando o Enviro passa do sol à lua (sol a ~−5°): a direcional ia de 0 a 0,57 em seis minutos de
   jogo. A lua agora cresce com o fator noite (0 → MoonLight): 0 → 0,08 → 0,12 → 0,20 → 0,34 e 0,42 na noite plena
   (igual a antes; as medidas acima são de noite plena).
2 e 3. Restauração do sol/lua e rebake da cabine conferidos, sem achado.
4. **Decisão pendente do Maestro/usuário:** às 23h o preto puro da rua (vista fora) fica em 7,5% com o mod contra 5,0%
   sem ele, o primeiro número em que o mod fica pior que o jogo no preto puro (regra das etapas anteriores: "nunca
   pior que o jogo"); avenida 21h 6,0%. Também ficam fora a rua só de luar (2× o jogo) e o céu às 21h (44). Registrar
   em decisoes-bg3 se aprovado.

**Desligar volta ao original** (início com o mod desligado, 21h): igual linha a linha fora a linha de materiais e o
"pacote aberto"; 1059 luzes, 2652 materiais e 6573 renderers em comum, 0 diferenças (1 renderer com outro objeto no
mesmo endereço).

## 14. Retrovisores (2026-12-23)

- **Imagem:** o jogo grava os espelhos em ARGB32 e mostra num material iluminado. Com o céu e o sol físicos, os claros saíam cortados e o sol batia por cima. `MirrorSurfaces` passa as câmeras para HDR (ARGBHalf), a superfície usa `MirrorSurface` (só emissão, no G-buffer) e o espelho virtual do HUD, que não passa pelo pós, recebe a imagem revelada por `MirrorDevelop` (mesma LUT, `StreetEv`, faixa de percentis de `PostVolume.StreetMetering`).
- **Superfície:** achada pela textura da câmera, porque ônibus de mod deixa `matEspelho*` do MEPControlesBus vazio.
- **Quando desenha:** o jogo só liga a câmera do espelho com o objeto dela dentro da tela (`WorldToViewportPoint`). Com o vidro visível e a câmera fora do quadro, o mod desenha um espelho a cada 6 quadros. Medido em A/B: +0,4 ms no quadro mediano (18,1 para 18,5 ms, RX 5500 XT, preset Alto).
- **Teste pelo lab:** `interno`, `livre` e `orbita` pausam o MouseOrbitCSHARP e congelam os espelhos. Para fotografar, usar `cam f1`, e só com a partida pronta (`info` já mostra a hora); antes disso a carga trava em 98%.
- **Limite conhecido:** a imagem do espelho não recebe a neblina do mod.

## Fontes da pesquisa

Forza Horizon 6 (referência atual):

- [forza.net: Experience Japan with Ray Tracing in Forza Horizon 6 on PC (RTGI, reflexos RT, DLSS/FSR/XeSS)](https://forza.net/news/forza-horizon-6-pc-experience)
- [forza.net: Forza Horizon 6 features (estações, clima)](https://forza.net/news/forza-horizon-6-features)
- Capturas e origem de cada uma: `lab\referencias\fh6\fontes.txt`

Assetto Corsa EVO (referência até 2026-11-18, mantida como histórico):

- [Overtake: Everything we know so far about AC EVO](https://www.overtake.gg/news/everything-we-know-so-far-about-assetto-corsa-evo.2532/)
- [AllKeyShop: AC EVO roadmap (DX12, clima dinâmico, GI dinâmica, RT)](https://www.allkeyshop.com/blog/en-us/assetto-corsa-evo-roadmap-revealed-january-2025-news-r/)
- [assettocorsa.gg: AC EVO (nuvens e neblina volumétricas, GI dinâmica)](https://assettocorsa.gg/assetto-corsa-evo/)
- [Steam: presets de pós do AC EVO (Default, Natural, Cinematic)](https://steamcommunity.com/app/3058630/discussions/0/797837920511885688/)
- [Steam: guia de vídeo (exposição, véu Soft, DOF)](https://steamcommunity.com/sharedfiles/filedetails/?id=3411017842)
- [GTPlanet: guia de otimização (reflexos de ambiente, volumetria, GI)](https://www.gtplanet.net/assetto-corsa-evo-pc-optimization-guide-the-best-graphics-settings/)
- [KosGames: configurações sugeridas (sombras em tela)](https://kosgames.com/assetto-corsa-evo-quickly-suggested-video-settings-56208/)
- [Simracing Cockpit: sombras são o maior custo no VR](https://simracingcockpit.gg/best-pimax-vr-settings-assetto-corsa-evo/)
- [BoxThisLap: impressões (luz volumétrica, transições de dia)](https://boxthislap.org/assetto-corsa-evo-first-impressions-at-sim-racing-expo-2024/)
- [AllKeyShop: review (críticas a nuvens e chuva)](https://www.allkeyshop.com/blog/assetto-corsa-evo-review-news-k/)

## 10. Resultado da E1 (2026-11-18)

Referência: Forza Horizon 6 (troca do usuário no meio da etapa; seções 1 e 2 e `metas.md`). Capturas e medidas em
`L:\pbs_dump\lab\bg3\E1` (`lado_*.jpg` = jogo sem mod | com mod | FH6; `medidas.txt`). Mapa CCS, parada 40 (rua
aberta), preset Alto. Os cartões e o asfalto foram calibrados no GraficosLab (`bg3_calibra.py`). O CCS abriu na
linha **"9032 10 TS"**, porque a opção de linha da Interface ainda não existe.

**Padrões calibrados (PostTuning):** ExposureDayEv −1,5; ExposureNightEv −1,2; ExposureOvercastEv −0,7 (só com chuva
e só fora da cabine); ExposureCabinEv −0,3 de dia e ExposureCabinNightEv +0,2 à noite (novo); CabinMeteringPercent 45;
Saturation 0; SaturationNight −45; SaturationOvercast −40 (novo, somado à de dia quando chove); Contrast 15;
Temperature −12; TemperatureNight −25; CurveToe 1,2 de dia e de noite; Bloom 0,2 com limiar 1,8.

| Meta (FH6) | 12h | 18h30 | 21h | nublado (Light Rain) | Situação |
|---|---|---|---|---|---|
| fora: estourado ≤1,5% (tarde FH6 0,1–0,2%) | 0,8% | 0,2% | 0,1% | 0,1% | ok |
| fora: preto puro ≤4% (jogo 10–13% na série antiga) | 0,3% | 0,4% | 1,6% | 0,3% | ok |
| fora: contraste p95−p5 200–220 (dia) | 185 (jogo 172) | 144 | 107 | 148 | abaixo; melhor que o jogo |
| fora: p50 (FH6 dia 84–122, tarde 67–104, noite 58–108, nublado 50–169) | 137 | 79 | 39 | 97 | dia um pouco claro, noite escura |
| fora: sat média (dia 0,24–0,34, tarde ≤0,40, nublado 0,13–0,24) | 0,45 (jogo 0,41) | 0,52 (jogo 0,77) | 0,29 | 0,21 (jogo 0,38) | dia e tarde acima |
| céu de noite lum 25–30, B/R ≥1,4 / rua 40–60 | | | céu 22 (B/R 2,0, jogo 11); rua 38–59 conforme a vaga do ônibus | | quase |
| bloom: halo 1,2–1,7× | 1,09 | 0,91 | 0,97 | 0,97 | contido, abaixo do FH6 |
| ponto de branco neutro | (252,252,251) | (249,244,222) quente | | (245,246,247) | ok |
| cabine: preto ≤12% e estourado ~1,7% (cockpit FH6), nunca pior que o jogo | 9,9% / 2,6% (jogo 1,0%) | 8,5% / 1,5% (jogo 12,9%) | 15,5% / 1,5% (jogo 25,1%) | 1,7% / 4,0% (jogo 9,5%) | ok de dia; à noite melhor que o jogo |
| GraficosLab: céu 12h na faixa do FH6 | (164,216,247) sat 0,34 | | | | ok |
| GraficosLab: asfalto ao sol 145–165 | 124 | | | | **não**: E2 |

Leitura:

- **Asfalto ao sol abaixo da meta** [Certo]: o céu do Enviro sai cerca de 5,3 vezes mais claro que o asfalto em linear
  (no FH6, cerca de 2). Levar o asfalto a 145 estoura o céu (23–33% da tela). É o equilíbrio sol/céu, trabalho da E2.
- **Saturação de dia e de tarde acima** [Provável]: a vista do CCS é dominada por árvores (sem o mod já dá 0,41). Nos
  cartões do GraficosLab a saturação fica dentro da faixa. O laranja da tarde vem da cor do sol do Enviro (o mod baixa
  de 0,77 para 0,52) e fica para a E2.
- **Nublado:** no jogo, Cloudy 1–4 e Foggy 1 saem com sol (medido: mesma luminância do céu limpo). O único céu
  fechado é o da chuva. O `ExposureContext` deixou de escurecer os "cloudy", e a comparação de nublado usa Light Rain.
- **Cabine** (achado 2 do Crivo): o paliativo é exposição de cabine separada para dia e noite, medição em 45% e o pé
  da curva em 1,2. Ela não fica mais escura que o jogo em nenhuma condição. A calibração fina (luz das janelas) segue
  na E6. A medida da cabine varia com a vaga onde o ônibus para a cada reinício.
  **Pendência da E6** (registro do Crivo): o estourado na cabine fica em 2,6% ao meio-dia e 4,0% na chuva, contra a
  meta de ≤1,5% de dia (cockpit do FH6 1,7%, chuva do FH6 0,2–2,0%). É o para-brisa, ligado à luz das janelas.
- **Desligar volta ao original:** com a vista fixa, o diagnóstico antes de ligar e depois de desligar é idêntico linha
  a linha (`diag_original.txt`, `diag_depois_de_desligar.txt`). A câmera do espelho entra e sai pela visibilidade.
- **fps:** adiado para o ajuste final, a pedido do usuário. Pendências para essa fase: a varredura de cena do
  supressor custa ~5 ms a cada 3 s (FrameBudget `[lento] post`); o `KeepLayer` liga o PostProcessLayer também no
  Muito Baixo (achado 6 do Crivo). A varredura ficou mais cara com `FindObjectsOfType(true)`: trocar por um cache
  da lista de volumes por cena, relida só na troca de Cena/Fase.

**Revisão do Crivo (E1):** conferida, nenhum achado aberto (8 fechados, o 6 adiado por decisão do usuário).

1. Travada ao refazer a LUT: o bake saiu da thread principal (`Task.Run`, o Core é puro) e caiu de 10,6 para 6,0 ms
   com tabelas 1D por canal e as constantes da curva fora do laço. A cópia para a textura reaproveita um array IL2CPP.
   Refazer a LUT depende do nublado efetivo (`Overcast × (1 − Night)`), e mudar de clima à noite não refaz nada.
   Medido: o máximo do pós durante Light Rain ↔ Clear Sky ficou em 4,8–5,1 ms, o mesmo de antes, sem troca de clima.
2. Cabine: paliativo acima.
3. `PostParameters.Set(TextureParameter)` escreve pela barreira do GC (`il2cpp_gc_wbarrier_set_field`).
4. O supressor desliga também os volumes do jogo em objetos inativos.
5. Os filtros da câmera vêm de uma lista de nomes exatos (conferidos no DummyDll), não de pedaços de nome.
6. Adiado para o ajuste de fps (acima).
7. A saturação de céu fechado é um deslocamento, e o ajuste "Saturação" do jogador continua valendo na chuva.
8. Comentários do nublado corrigidos para chuva. 9. LUT presa por sessão: aceito.

**Mapa dos presets (E1):**

| Preset | Câmera | Pós |
|---|---|---|
| Ultra | deferred + HDR | exposição por EV, LUT, bloom completo, TAA |
| Alto | deferred + HDR | exposição por EV, LUT, bloom, SMAA alto |
| Médio | deferred + HDR | exposição por EV, LUT, bloom rápido, SMAA médio |
| Baixo | deferred + HDR | exposição por EV, LUT, sem bloom, FXAA rápido |
| Muito Baixo | caminho original do jogo + HDR | exposição por EV, LUT, sem bloom, FXAA rápido |

Em todos os presets ficam desligados MotionBlur, Grain, ChromaticAberration, Vignette, DoF, AO e SSR do jogo
(override no volume do mod), além de SleekRender, SunShafts e os filtros legados da câmera (`GamePostSuppressor`).
