# Simulação elétrica: modelo físico

Este documento descreve o núcleo `src/Faisca.Eletrica`: o que é simulado, com quais equações e dados, como foi validado e o que ainda falta. Critério do projeto: **o mais real possível**. Onde há simplificação, ela está listada na seção 6.

## 1. Princípios

- Biblioteca .NET pura (net8.0), sem dependência de engine. Roda igual no cliente Godot e no servidor autoritativo.
- Grandezas em SI. Tensões e correntes são **fasores eficazes** (`System.Numerics.Complex`); em CC a parte imaginária é zero. Temperaturas de fio em °C e de filamento em K.
- Componentes que mudam com o tempo (temperatura, desgaste) evoluem em passos (`Circuit.Step(dt)`). O jogo escolhe o passo; 10 ms basta para lâmpadas e fios.

## 2. Solver

- **Análise nodal modificada (MNA)**, o método do SPICE: `Y·x = b`. As incógnitas são as tensões de nó (nó 0 = referência) e as correntes de ramo das fontes de tensão ideais.
- Eliminação de Gauss com pivoteamento parcial, em matriz densa complexa.
- **GMIN** = 10⁻¹² S de cada nó para a referência, como no SPICE. Mantém a matriz resolvível com trechos flutuando (chave aberta, fio rompido). O efeito é da ordem de nanovolts.
- Laço de fontes de tensão ideais (por exemplo, duas em paralelo com tensões diferentes) é fisicamente impossível e gera exceção. Fontes reais (gerador, bateria) têm resistência interna e não sofrem disso.
- **Passo de tempo:** todos os componentes evoluem a partir da solução do início do passo; no fim do passo o circuito é resolvido de novo com os estados novos. Eventos (falha de isolação, fusão) recebem o instante exato dentro do passo quando a solução permite.

## 3. Componentes do nível 1

### 3.1 Fio (`Wire`)

Um condutor de cobre isolado. Dados de bitola em `WireGauge`:

| Seção (mm²) | R a 20 °C (Ω/km) | Iz (A) |
|---|---|---|
| 0,5 | 39,0 | 9 |
| 0,75 | 26,0 | 11 |
| 1 | 19,5 | 14 |
| 1,5 | 13,3 | 17,5 |
| 2,5 | 7,98 | 24 |
| 4 | 4,95 | 32 |
| 6 | 3,30 | 41 |
| 10 | 1,91 | 57 |
| 16 | 1,21 | 76 |
| 25 | 0,780 | 101 |

- R: resistência máxima em CC a 20 °C, IEC 60228, condutor flexível classe 5.
- Iz: NBR 5410, tabela 36, método B1 (eletroduto sobre parede), 2 condutores carregados, PVC 70 °C, ambiente 30 °C.
- **Atenção:** os valores foram transcritos de memória pelo assistente. Conferir com as normas antes de tratá-los como definitivos.

**Resistência:** `r(T) = r20·[1 + α(T − 20)]`, com α = 0,00393 /K (IEC 60028).

**Térmica**, por metro de condutor (a temperatura não depende do comprimento):

```
C'·dT/dt = I²·r(T) − (T − Tamb)/R'th
C'   = cv · S_ef                  cv = 3,45 J/(cm³·K), S_ef = ρ20 / r20
R'th = (70 − 30) / (Iz² · r(70))  calibrada pela própria tabela de Iz
```

- `S_ef` é a seção efetiva de cobre deduzida da resistência real do cabo encordoado (2,161 mm² num cabo de 2,5 mm²).
- Como `r(T)` é linear, a EDO é linear e é integrada **exatamente** em cada passo (estável com qualquer `dt`).
- Consequências que saem da física sem ajuste:
  - Em Iz, com 30 °C de ambiente, o condutor estabiliza em 70 °C.
  - Com ambiente de 40 °C, a corrente que mantém 70 °C é 0,866·Iz (tabela 40 da NBR 5410: 0,87).
  - Em curto (aquecimento adiabático de 70 °C a 160 °C) o tempo reproduz `I²t = k²S²` com k = 115.

**Estados e eventos:**
- `IsOverloaded`: acima de 70 °C (limite contínuo do PVC).
- `InsulationFailed`: passou de 160 °C (limite de curto do PVC). Evento `InsulationFailed`.
- `IsMelted`: chegou a 1085 °C. O condutor abre. Evento `ConductorMelted`.

### 3.2 Lâmpada incandescente (`IncandescentLamp`)

Filamento de tungstênio com balanço térmico:

```
C·dT/dt = V²/R(T) − K·(T⁴ − Tamb⁴)
R(T)    = R_quente · (T/Tn)^1,215         R_quente = Vn²/Pn
K       = Pn / (Tn⁴ − Tamb⁴)              radiação calibrada no ponto nominal
C       = 4·Pn·τ / Tn                     τ = 0,08 s (filamento quente)
```

- Tn = 2800 K (nominal). Fria (~303 K), a resistência é ~15 vezes menor: daí o pico de corrente ao ligar.
- Em regime, `T ∝ V^(2/5,215)`. Com isso, as leis empíricas das incandescentes viram leis em T:
  - fluxo luminoso ∝ V^3,4 → `(T/Tn)^8,87`;
  - vida ∝ V^−13 → desgaste acumulado a `(T/Tn)^33,9 / vida nominal`.
- A potência sai `∝ V^1,53`, contra a regra empírica de `V^1,6` (diferença de 0,7% a 90% da tensão).
- Integração explícita com subpassos limitados (τ/10 e 10 K por subpasso), com a tensão do início do passo.
- Rompe (`FilamentBurnedOut`) se T ≥ 3695 K (fusão do tungstênio) ou se o desgaste chega a 1.

### 3.3 Gerador de ímã permanente (`DcGenerator`)

Manivela, moinho ou roda d'água:

```
E = Ke·ω        (fonte E em série com Ra, montada como Norton)
I = (E − V)/Ra
τ = Kt·I        (Kt = Ke em SI): torque resistente na manivela
P_mec = E·I = V·I + I²·Ra
```

A velocidade é uma entrada (`Speed`, `SpeedRpm`). Mais carga ou um curto deixam a manivela mais pesada.

### 3.4 Outros

- `Switch`: chave de um polo; fechada, 5 mΩ de contato; aberta, não conduz.
- `Resistor`, `IdealVoltageSource`, `CurrentSource`: elementos de base, usados nos testes e como blocos para os próximos níveis.

## 4. Validação (testes em `tests/Faisca.Eletrica.Tests`)

| Caso | Referência | Resultado do modelo |
|---|---|---|
| 100 m de 2,5 mm² a 20 °C | IEC 60228: 0,798 Ω | 0,798 Ω |
| Iz em 1,5 / 2,5 / 10 mm², ambiente 30 °C | NBR 5410: 70 °C | 70,0 °C |
| 0,87·Iz com ambiente 40 °C | NBR 5410 tab. 40 | 70,3 °C |
| Curto de 500 A em 2,5 mm², de 70 a 160 °C | k²S²/I² = 0,2469 s | 0,2472 s |
| Bateria 12 V / 10 mΩ em curto por 1 m de 0,5 mm² | — | 237 A; isolação falha em 0,10 s; cobre funde em 1,72 s |
| Lâmpada 12 V / 21 W, ligada fria | pico típico de 10 a 15 × a corrente nominal | 14,9 × |
| A 90% da tensão | P ∝ V^1,6; fluxo ∝ V^3,4 | P = 85,1%; fluxo = 69,9% |
| Ao dobro da tensão | vida ∝ V^−13: 1000 h / 2¹³ ≈ 440 s | queima em 440 s |
| Ao triplo da tensão | tungstênio funde | queima em 0,036 s |
| Manivela (14 V a 120 rpm, Ra 0,4 Ω) + 2×5 m de 1,5 mm² + chave + lâmpada | — | lâmpada a 13,0 V e 1,83 A; manivela pede 2,0 N·m (25,6 W) |
| A mesma manivela em curto por 1 m de 0,5 mm² | — | 31,8 A e 35 N·m; isolação falha em 4,7 s; cobre funde em 56 s |

## 5. Constantes térmicas resultantes (cobre apenas)

| Seção | C' (J/(K·m)) | R'th (K·m/W) | τ aprox. |
|---|---|---|---|
| 0,5 mm² | 1,53 | 10,6 | 16 s |
| 1,5 mm² | 4,47 | 8,2 | 37 s |
| 2,5 mm² | 7,45 | 7,3 | 54 s |
| 10 mm² | 31,1 | 5,4 | 168 s |
| 25 mm² | 76,3 | 4,2 | 320 s |

## 6. Limitações conhecidas

1. **Capacidade térmica só do cobre.** Isolação e eletroduto também guardam calor, então cabos reais demoram mais para esquentar e esfriar em sobrecargas lentas. Para curto (adiabático) o modelo está certo; para sobrecarga, é conservador (esquenta antes).
2. **Dissipação linear (R'th constante).** Em temperaturas muito altas a perda por radiação cresce com T⁴ e o modelo a subestima. Casos limítrofes de fusão, como a manivela em curto (fundiu em 56 s, com saldo de calor de poucos watts perto de 1000 °C), são incertos. Curtos francos não são afetados.
3. **Ampacidade só para PVC, método B1.** Fio solto ao ar dissipa melhor; outros métodos e outras isolações (EPR/XLPE, 90 °C / 250 °C) precisam das tabelas correspondentes.
4. **Falha de isolação só gera o evento.** O curto entre condutores depois da falha precisa do modelo de cabo com várias vias (próximo passo).
5. **Acoplamento elétrico-térmico explícito por passo:** o fio usa a corrente do início do passo e a lâmpada, a tensão. Validado com passos de 1 a 10 ms; rever quando entrarem motores.
6. **Gerador sem lado mecânico:** a velocidade é imposta. Falta inércia e o torque do jogador (a manivela deveria desacelerar num curto).
7. **Desempenho:** matriz densa, circuito inteiro resolvido a cada passo. Para escala de MMO: separar redes isoladas, resolver só quando algo muda, matriz esparsa.
8. **Desgaste determinístico:** lâmpadas reais têm dispersão estatística de vida útil.

## 7. Próximo: nível 2

- Relé e contator: bobina (com resistência e indutância) + contatos NA/NF com tempo de atuação e corrente nominal (AC-3).
- Botoeira NA/NF, selo, intertravamento, partida direta e reversão.
- Proteção: fusível (curva I²t), disjuntor curvas B/C/D (térmico + magnético), relé térmico classe 10.
- CA fasorial a 60 Hz, monofásico e trifásico; motor de indução com corrente de partida.
- Cabo de várias vias (curto entre condutores após falha de isolação).
