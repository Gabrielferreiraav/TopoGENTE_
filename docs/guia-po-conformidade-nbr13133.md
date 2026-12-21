# topoGENTE e a NBR 13133:2021 — guia para o responsável pelo produto

Este documento explica, em linguagem de agrimensura, **o que o topoGENTE faz com um levantamento e em que se apoia para
fazer**: o que vem direto da norma, onde a norma oferece opções e qual foi escolhida, e onde a norma é omissa e foi
preciso decidir. No fim estão as divergências encontradas na própria norma e o que o sistema ainda não verifica.

Situação em 21/12/2026. Norma de referência: ABNT NBR 13133:2021 — Execução de levantamento topográfico —
Procedimento. Caderneta usada para conferir tudo: `readme/cadernetadecampo.FBK` (poligonal principal M01-M02-M03-M00,
secundária PS-1 em laço a partir de M00 e secundária PS-2 de M01 até M02), comparada com o processamento da mesma
caderneta no Civil 3D.

Legenda usada nas tabelas:

- **Da norma**: aplicado como o texto da norma manda.
- **Escolha entre opções da norma**: a norma admite mais de um caminho; o sistema seguiu um deles.
- **Decisão (norma omissa)**: a norma não trata do assunto; a regra foi definida pelo produto, com o motivo registrado.

---

## 1. O que o sistema faz, do campo ao relatório

1. **Lê a caderneta** (formato Field Book `.fbk`, ou arquivo de texto/CSV): ocupações, visadas de ré, vante e
   irradiações, alturas do instrumento e do prisma, e o azimute de partida registrado em campo (`AZ`).
2. **Reconhece a rede**: separa a poligonal principal das secundárias pelas próprias visadas (quem ocupa o quê e de
   onde parte), sem depender das descrições digitadas em campo.
3. **Exige a orientação da partida** antes de calcular: azimute da caderneta, coordenada conhecida da ré ou azimute
   digitado pelo profissional (inclusive 0° para sistema local, que fica registrado). A leitura do limbo na ré nunca é
   tomada como azimute.
4. **Combina medições repetidas**: séries do mesmo ângulo e distâncias e desníveis medidos mais de uma vez no mesmo
   lance. Aponta a medição discordante, mas **quem decide excluí-la é o profissional**.
5. **Calcula e compensa a poligonal principal**, conferindo antes os fechamentos com as tolerâncias da norma.
6. **Calcula as secundárias** a partir da principal já aprovada, uma de cada vez.
7. **Calcula as irradiações** de cada estação.
8. **Calcula a precisão (desvio-padrão) de cada vértice e de cada ponto irradiado.**
9. **Emite** o relatório de conformidade da principal, um relatório para cada secundária, a memória de cálculo, a lista
   de pontos com o desvio-padrão de cada um e o desenho (DXF). Gera também o modelo do terreno (triangulação, curvas
   de nível).
10. **Guarda o projeto**: reabrir traz a caderneta, a sequência da poligonal e as decisões do profissional, sem
    perguntar de novo.

---

## 2. Classes e tolerâncias

| Item da norma | O que mede ou exige | Como o sistema aplica | Origem |
|---|---|---|---|
| 5.2.5, 3.51 e 3.52 | Duas classes de poligonal: principal (PP) e secundária (PS) | O profissional escolhe a classe; as secundárias usam sempre as tolerâncias de PS | Da norma |
| 5.6.6 a) | Tolerância do fechamento angular: 3·p·√n + 10″ | p = 5″ na PP e 10″ na PS. Na caderneta de referência (4 ângulos na PP): 40″ | Da norma; ver 2.1 sobre o *n* |
| 5.6.6 b) | Fechamento linear relativo, depois da compensação angular: 1:12 000 | Aplicado à PP e às PS. Pode ser alterado "em comum acordo" (configuração personalizada do projeto), e o relatório mostra o valor efetivamente usado | Da norma |
| Tabela 6 | Fechamento altimétrico do nivelamento trigonométrico: C·√K (K em km) | PP: 120 mm·√K. PS: 200 mm·√K | Escolha entre opções da norma (ver 2.1) |
| Tabela 2 | Classes de instrumento (1, 2 e 3: 2″/5″/10″; 1/2/3 mm + 1/2/3 ppm) | Perfil do instrumento do projeto; sem informação, usa a classe compatível com a poligonal (PP → classe 2) e avisa se o instrumento for mais fraco que a classe exige | Da norma; o perfil padrão é decisão |
| Edição de 1994 | Classes I P a V P | Mantidas para levantamentos antigos, com aviso de que não é a edição vigente | Decisão |

### 2.1 Pontos de interpretação nas tolerâncias

- **O *n* da tolerância angular.** O texto diz "número de estações". O sistema usa o **número de ângulos medidos**,
  que é igual ao de estações, mais um quando há visada de fechamento externa. É o número de ângulos que entra no erro
  de fechamento angular.
- **Tabela 6 para PP e PS.** A tabela associa os coeficientes à classe da estação e ao número de séries, não à classe
  da poligonal. Foi adotado 120 mm·√K para a PP (duas séries) e 200 mm·√K para a PS (uma série).

---

## 3. Cálculo e compensação da poligonal

| Item da norma | O que exige | Como o sistema aplica | Origem |
|---|---|---|---|
| 5.6.5 a) | O fechamento angular é conferido **antes** de compensar | Fora da tolerância, nada é compensado e o relatório reprova | Da norma |
| 5.6.5 b) e NOTA | O erro linear é calculado **depois** da compensação angular | Assim calculado; o relatório diz isso ao lado do valor | Da norma |
| 5.6.4 | Erro angular distribuído entre as estações | Partes iguais por estação | Da norma |
| 5.6.4 | Erro linear distribuído proporcionalmente aos lados **ou** às coordenadas relativas | Proporcional aos lados (Bowditch), na PP e nas PS | Escolha entre opções da norma |
| 5.6.4 ("desde que atendidas") | A planimetria e a altimetria são julgadas cada uma pela sua tolerância | Se só a cota reprova, a planimetria é compensada e as cotas ficam sem compensação, com aviso | Escolha entre opções da norma |
| 5.6.1 | Distância horizontal = distância inclinada · sen Z | Assim calculado | Da norma |
| Tabela 4 (leituras recíprocas) | Recíprocas na poligonal | Distância horizontal e desnível do lance = média da vante e da ré | Escolha entre opções da norma |
| Norma omissa | Como distribuir o erro de cota do nivelamento trigonométrico | Proporcional à distância, por analogia com o nivelamento geométrico (5.5.2.12), o que é citado no memorial | Decisão (norma omissa) |
| 5.5.3.1 | Visada longa sem recíproca: efeito de curvatura e refração | Aviso acima de 125 m sem recíproca; nenhuma correção é aplicada | Da norma (só aviso) |
| Tabela 6 | Visada máxima no nivelamento trigonométrico (300 m / 200 m) | Aviso | Da norma (só aviso) |
| Anexo N f) | Limite do plano topográfico local: 35 km | Acima disso, o cálculo é recusado | Da norma |

### 3.1 Orientação da partida

- **Obrigatória.** A compensação fica bloqueada até haver orientação: o azimute `AZ` da caderneta, a coordenada da
  ré ou um azimute digitado. Isso evita calcular em silêncio com a leitura do limbo; nesta caderneta, essa leitura
  giraria tudo em cerca de 15°25′. *(Decisão; a norma exige orientação, mas não diz o que fazer quando ela falta.)*
- **Azimute da caderneta.** É o registro primário, e o sistema o adota (344°34′12,7″ nesta caderneta). O Civil 3D usou
  344°35′00,1″, valor sem registro de campo. Nas comparações com o Civil, a orientação dele entra como dado só para
  comparar o cálculo. *(Decisão)*
- **Ré com coordenada e `AZ` ao mesmo tempo.** Vale a coordenada, com aviso quando os dois divergem mais de 25″.
  *(Decisão)*

---

## 4. Séries e medições repetidas

| Item da norma | O que exige | Como o sistema aplica | Origem |
|---|---|---|---|
| 3.42 e Tabela 4 | Ângulo adotado = média das séries | Ocupações com a mesma ré e a mesma vante são tratadas como séries do mesmo ângulo, e o adotado é a média | Da norma; o que conta como série é decisão (ver abaixo) |
| 5.2.11 | Rejeitar a série que se afastar mais de 3 × a precisão nominal | Desvio de cada série em relação à média; rejeita **uma por vez** a mais afastada acima de 3 × a precisão nominal do instrumento | Da norma |
| Norma omissa | Só duas séries discordantes: qual está errada? | Não há como saber: adota a média e recomenda reobservar | Decisão (norma omissa) |
| Norma omissa | Distâncias e desníveis repetidos num mesmo lance | Ver abaixo | Decisão (norma omissa) |

**Distâncias e desníveis repetidos.** A norma não tem critério para eles. O que foi definido:

- **Identificação.** A medição candidata é a que mais se afasta da mediana.
- **Limite.** O limite é 3 vezes o desvio-padrão esperado, calculado com a centragem do instrumento e do alvo.
- **Quando exclui.** Só há exclusão com pelo menos três medições, quando as restantes concordam entre si, e no máximo
  uma por lance.
- **Valor adotado.** É a média das restantes. Se a exclusão não for possível, a média de todas, com aviso.
- **Quem decide.** A exclusão é **proposta, nunca imposta**. A principal só é aprovada depois que o profissional
  confirma ou reverte cada uma. A decisão fica registrada com nome e data.
- **Efeito nas irradiações.** Os pontos irradiados da ocupação cujo desnível foi excluído saem marcados "cota sob
  suspeita".

É o mesmo modo de trabalho dos softwares de mercado (Trimble Business Center, Leica Infinity, Civil 3D): o programa
aponta, o profissional decide.

**O que conta como série.** Na caderneta Field Book cada ocupação tem uma só face. Por isso, uma "série" é uma nova
ocupação da mesma estação com a mesma ré e a mesma vante, e não um par de leituras direta e inversa.

---

## 5. Poligonais secundárias

| Item da norma | O que exige | Como o sistema aplica | Origem |
|---|---|---|---|
| 3.52 e 5.3.3 | A secundária se apoia na principal | Só calcula com a principal aprovada. Se a principal for recalculada e mudar, as secundárias são recalculadas ou invalidadas | Da norma |
| Norma omissa | Como orientar e ancorar a secundária | Pelas coordenadas **compensadas** da principal, nunca digitadas. A diferença para o Civil 3D (1,9″ e 1,7 mm na PS-2) é desprezível frente à tolerância de 27 mm | Decisão |
| 5.6.5 a) | Fechamento angular conferido antes de compensar | Secundária sem visada de orientação na chegada: calcula e compensa só o linear e a cota, **sem aprovar sozinha** (ver abaixo) | Decisão (a norma não prevê exceção) |
| Norma omissa | Secundária apoiada em outra secundária | Reconhecida, mas ainda não calculada | Decisão (fora do escopo atual) |

**Secundária sem controle angular na chegada** (PS-1 em laço sem ângulo de fechamento; PS-2 sem orientação na
chegada):

- **Estado.** O sistema calcula, como o Civil 3D e o Trimble Access, mas a poligonal fica **"não conforme ao 5.6.5 a),
  pendente de aceite do responsável técnico"**.
- **Aceite.** Ela só serve de apoio depois de um aceite explícito, com nome, data e justificativa.
- **Registro.** O relatório e o memorial registram que o requisito 5.6.5 a) não foi atendido.
- **Laço sem ângulo de fechamento.** O relatório explica que, nesse caso, um erro grosseiro na direção de saída não pode
  ser detectado.
- **Controles substitutos.** O relatório mostra a distância medida até a ré comparada com a calculada pela principal
  e, quando a estação de partida visou duas direções conhecidas, o ângulo entre elas comparado com o calculado.
- **Georreferenciamento INCRA.** Se a finalidade do levantamento for essa, a secundária fica "não conforme" mesmo
  aceita, porque o manual do INCRA exige direção de fechamento.

Aceitar sem esse controle é responsabilidade do profissional. O único apoio na norma é o "comum acordo entre
contratante e contratado" do 5.6.6 b).

---

## 6. Precisão das coordenadas (desvio-padrão)

| Item da norma | O que exige | Como o sistema aplica | Origem |
|---|---|---|---|
| 5.6.7 | Coordenadas com desvio-padrão, por propagação rigorosa ou simplificada | Propagação simplificada para todos os vértices (principal e secundárias) e para cada ponto irradiado | Da norma; o método simplificado é escolha entre opções |
| Anexo E | Erros esperados de cada medição: distância, ângulo zenital, ângulo horizontal (com centragem e nivelamento) | Fórmulas do Anexo E, com os parâmetros do perfil do instrumento | Da norma |
| Anexo E.1 (método polar) | Precisão de um ponto a partir da estação | Soma o desvio da estação, o do azimute da ré, o do ângulo e o da distância | Da norma |
| F.3 | Precisão da cota: estação + desnível, com 2 mm para a altura do instrumento e 2 mm para a do sinal | Assim calculado | Da norma |
| Anexo L | Propagar a partir da partida e, quando possível, da chegada; adotar o resultado mais preciso | Feito vértice a vértice. Nas secundárias sem orientação na chegada, a planimetria só pode vir da partida; a cota vem dos dois lados | Da norma |
| 5.3.2 | A secundária herda a precisão dos vértices da principal | Parte dos vértices da principal com o desvio deles; nunca sai mais precisa que eles | Da norma |
| 5.6.8 | Simplificação sem covariâncias | Sem covariâncias: os valores são conservadores (um pouco maiores que os de um ajustamento) | Da norma |
| Norma omissa | Qual é a referência | A partida da principal e a direção de orientação (partida → ré) são tomadas como sem erro | Decisão |
| Norma omissa | Desvio do valor médio de várias medições | Desvio da média de *m* medições = √(soma dos desvios²)/*m* | Decisão |

Onde aparece: tabela por vértice no relatório da principal (a rede toda) e no de cada secundária; resumo por estação
das irradiações; e duas colunas na lista de pontos exportada (desvio horizontal e desvio da cota).

Resultado nesta caderneta (perfil classe 2):

- **Vértices da principal:** de 1,5 a 10,2 mm na horizontal.
- **Vértices das secundárias:** de 4,3 a 15,5 mm.
- **Pior ponto irradiado:** 28,0 mm, a partir de A02, a última estação da PS-1.

---

## 7. Divergências encontradas na própria norma

1. **O resultado impresso no exemplo E.2 tem erro de unidade.**
   - **O erro.** O exemplo imprime 21,2 mm (E) e 24,2 mm (N). Esse resultado só sai deixando a distância em metros no
     termo do azimute.
   - **O valor coerente.** Com unidades coerentes, o resultado é 24,2 mm e 26,2 mm.
   - **O que bate.** O desvio do azimute da ré do mesmo exemplo (60,1″) e o exemplo F.4 da cota (23,2 mm) conferem com
     o sistema.
   - **O que o sistema faz.** Usa a fórmula coerente. Quem conferir pelo número impresso vai ver essa diferença, que é
     da norma.
2. **Precisão nominal da distância: soma direta ou quadrática?**
   - **Os dois exemplos.** O exemplo E.2 soma direto (2 mm + 2 ppm). O exemplo C.2 soma em quadratura (3,75 mm a
     750 m, onde a soma direta daria 5,25 mm).
   - **A escolha.** O sistema adota a soma direta, que dá desvio igual ou maior, ou seja, o lado seguro. A diferença só
     pesa em visadas longas.
3. **"Número de estações" na tolerância angular.** Ver 2.1: o sistema conta os ângulos medidos.
4. **Tabela 6.** A tabela associa os coeficientes à classe da estação e às séries, não à classe da poligonal. Ver 2.1.

---

## 8. Conferências e checagens que não são da norma

O relatório separa estas checagens com a frase "as tolerâncias de conferência são do projeto, não da NBR":

- **Conferência da ré na partida.** Distância medida comparada com a calculada pelas coordenadas, e cota medida
  comparada com a conhecida. Tolerâncias: 10 mm e 15 mm na PP, 20 mm e 30 mm na PS.
- **Pontos de controle.** Diferença em planta e em cota em relação às coordenadas conhecidas.
- **Mesmo nome em pontos diferentes.** Até 0,10 m (ajustável), é o mesmo ponto medido duas vezes. Acima disso, são
  pontos diferentes com o mesmo nome. Só a primeira medição entra no modelo do terreno.
- **Pontos de nomes diferentes muito próximos.** Saem como aviso.

---

## 9. O que o sistema ainda não verifica

| Item | Situação |
|---|---|
| Anexo K (erros de fechamento longitudinal e transversal) | Não calculado. O exemplo K.2 da norma já está separado para servir de conferência quando for feito |
| Ajustamento por mínimos quadrados (testes a posteriori, elipses de erro) | Futuro. Hoje a compensação é por Bowditch e a precisão é propagada pelo método simplificado |
| Secundária apoiada em outra secundária | Reconhecida, mas não calculada |
| Precisão das bases | A partida é tomada como sem erro. Não há como informar o desvio de uma base levantada por GNSS |
| Tabela 4 | Não confere desenvolvimento máximo, lado mínimo, número de séries exigido nem leituras direta e inversa (a caderneta Field Book tem uma face por ocupação) |
| 5.6.2 e Anexo J | Redução das distâncias ao plano de referência altimétrico: não aplicada |
| Anexo N g) | Limite de 150 m de desnível no plano topográfico: não verificado |
| 5.5.3.1 nas secundárias | O aviso de visada longa sem recíproca só é feito na principal |
| 5.8 a) a f) | O relatório não tem campos para objeto, período, local, sistema de referência, equipe e identificação do responsável técnico na principal |
| 6.3, Tabela 7, 7.2 e 7.3 | Inspeção por amostragem: não implementada |
| Modelo do terreno | Nenhuma regra da norma específica para o modelo do terreno está implementada |

---

## 10. Como o sistema foi conferido

Cada conferência abaixo é um teste automático que roda a cada mudança no código. Para cada uma: com o que se comparou,
com quais dados, com que precisão, e onde o resultado **não** é igual e por quê.

### 10.1 Exemplos resolvidos da própria norma

Os dados de entrada dos exemplos são digitados no teste, e o sistema tem de chegar aos números impressos na norma.

| Exemplo | O que confere | Norma | Sistema |
|---|---|---|---|
| E.2 (instrumento 2 mm + 2 ppm e 5″; base nivelante; prisma em bastão; DI 50,324 m) | desvio da distância inclinada | 4,3 mm | 4,3 mm |
| | desvio do ângulo zenital | 5″ | 5,05″ |
| | desvio da distância horizontal | 4,3 mm | 4,3 mm |
| | erro de centragem no ângulo horizontal | 17,5″ | 17,5″ |
| | desvio do ângulo horizontal | 18,9″ | 18,9″ |
| | desvio do azimute da ré, calculado pelas coordenadas | 60,1″ | 60,1″ |
| | desvio do ponto visado (E / N) | 21,2 / 24,2 mm | **24,2 / 26,2 mm** |
| F.4 (DI 26,479 m, desvio de 23 mm na cota da estação) | desvio da cota do ponto | 23,2 mm | 23,2 mm |

**Onde não é igual.** O desvio do ponto visado no E.2 não bate, e o motivo é um erro de unidade **na norma**.

- **O que aconteceu.** O exemplo usou a distância em metros (50,317) num termo que pede milímetros.
- **O tamanho do efeito.** Um erro de 63″ no azimute desloca um ponto a 50 m cerca de 15 mm para o lado, e o
  resultado impresso ignora isso.
- **Como o teste mostra.** Ele reproduz os 21,2 / 24,2 mm da norma **só** quando repete o erro de unidade, e confere
  24,2 / 26,2 mm com as unidades certas.
- **Por que confiar no resto.** Todas as outras etapas do mesmo exemplo batem, e por isso a conclusão é segura.

### 10.2 Comparação com o Civil 3D (mesma caderneta)

Você processou a caderneta no Civil 3D, e os arquivos dele (coordenadas ajustadas, fechamentos, ajuste das cotas e o
arquivo de observações `.lsi`) estão em `readme/POLIGONAIS`. Os testes leem esses arquivos e comparam.

**a) Desvios-padrão a priori.** O `.lsi` do Civil traz o desvio esperado de cada ângulo e de cada distância da rede.

- **Parâmetros.** O teste usa os do Civil: centragem de 1,5 mm no instrumento e 1,7 mm no refletor, distância de
  5 mm + 5 ppm e duas leituras.
- **Ângulos.** Confere os 11 ângulos da principal e das secundárias. Todos batem com o Civil a menos de **0,5″**, por
  exemplo 6,16″ em M03-M00-M01 e 10,80″ em M00-M01-B00.
- **Distâncias.** Confere 5 distâncias, de 58 m a 354 m. Todas batem a menos de **0,1 mm**.
- **Diferença de convenção.** O Civil não divide por dois a centragem do instrumento, e a norma (Anexo E) divide.
  Para comparar, o teste converte o valor do Civil para a convenção da norma (1,5 mm no Civil equivale a 2,12 mm
  aqui). O sistema segue a norma.

**b) Secundárias: o mesmo cálculo com os mesmos dados.** Para comparar só o método de cálculo, o teste dá ao sistema
**exatamente o que o Civil usou**:

- as coordenadas ajustadas da principal do Civil, como pontos fixos;
- só a medição de vante de cada lance, que é o que o Civil usa. Um teste à parte confere que os ângulos e distâncias
  que o sistema tira da caderneta são os mesmos do `.lsi`: ângulos a 0,02″ e distâncias a 0,1 mm.

Nessas condições:

| Secundária | Resultado do Civil | Sistema |
|---|---|---|
| PS-1 (laço em M00, ré M03) | erro linear 9,9 mm; cota 7,6 mm; perímetro 380,4302 m; 1:38 359 | **igual**: cada coordenada de A00, A01 e A02 a 0,1 mm; erros e perímetro a 0,1 mm; precisão a 0,1 % |
| PS-2 (M01 → M02, ré M00) | erro linear 18,3 mm; 1:17 671; perímetro 323,4226 m | **diferente**: erro 16,6 mm, 1:19 490 (mesmo perímetro) |

**Por que a PS-2 não sai igual.** A diferença é a **orientação da partida**, uma escolha de produto:

- **O Civil.** Orientou a PS-2 pelo azimute M01 → M00 = **344,58337°** (344°35′00,1″). É o mesmo valor que você
  digitou como orientação de entrada da principal no Civil. Quando há uma direção registrada entre a partida e a ré, o
  Civil a reaproveita. Na PS-1, cuja ré é M03, não há essa direção, e ele usa as coordenadas; por isso a PS-1 bate.
- **O sistema.** Orienta toda secundária pelas **coordenadas compensadas** da principal. Pelas coordenadas, o azimute
  M01 → M00 é **344,58389°**, 1,9″ a mais. A diferença existe porque a compensação da principal move M00 alguns
  milímetros, e isso gira a linha M01 → M00.
- **Por que essa escolha.** Se a principal é a referência fixa, a direção entre dois pontos fixos é a das coordenadas
  finais deles. As irradiações já eram orientadas assim. Orientar a PS-2 de outro jeito deixaria B00 e B01 girados
  1,9″ em relação aos pontos irradiados de M01.
- **O tamanho.** Cerca de 1,7 mm em 323 m, contra uma tolerância de 27 mm.
- **A prova.** Um terceiro teste dá ao sistema o azimute do Civil (344,58337°), e aí a PS-2 sai **igual** ao Civil:
  B00 e B01 a 0,1 mm, erro de 18,3 mm.

**c) Secundárias no cálculo real.** No cálculo do aplicativo, o sistema usa a **média** das medições de ida e volta,
enquanto o Civil usa só a vante. Um teste confere que, com a principal do Civil, essa diferença desloca A00, A01 e
A02 **no máximo 5 mm**, bem abaixo da tolerância da PS-1 (32 mm).

**d) A principal não é comparada como "igual ao Civil", e isso é intencional.** As duas diferem em três escolhas,
todas documentadas:

| Escolha | Civil 3D | Sistema | Efeito nesta caderneta |
|---|---|---|---|
| Azimute de partida M01 → M00 | 344°35′00,1″, digitado, sem registro de campo | 344°34′12,7″, o `AZ` da caderneta | 47,5″ de giro, cerca de 5 cm em M03 |
| Ângulo com duas séries | a **última** série | a **média** das séries (norma 3.42) | erro angular de +13,3″ no Civil e −3,2″ no sistema (tolerância de 40″ nos dois) |
| Distância e desnível medidos várias vezes | a **última** medição | a **média** das medições, com exclusão da discordante decidida pelo profissional | erro linear de 7,6 mm (1:110 551) no Civil e 11,37 mm (1:73 776) no sistema, com todas as medições mantidas |

Por isso as secundárias do aplicativo não reproduzem os números do Civil, mesmo estando corretas: elas partem de uma
principal calculada com outras escolhas. A comparação de método com o Civil é a do item b), feita com a principal
dele.

### 10.3 A caderneta de referência na principal

O teste processa a caderneta inteira, orientada pelo `AZ` 344°34′12,7″, e confere:

- **Azimute do primeiro lance.** É o azimute de partida mais o ângulo adotado em M01. O ângulo adotado (148,02265°)
  é a média das duas séries de M01, que diferem 11,2″.
- **As séries.** As de M02 diferem 22,0″, ou seja, 11″ de cada lado da média, abaixo de 3 × 5″ = 15″. Por isso passam
  na regra 5.2.11 sem rejeição.
- **O erro angular.** É −3,2″. Só com a primeira série, daria −19,8″.
- **A medição discordante.** A primeira ocupação de M01 é apontada como discordante: o desnível dela difere cerca de
  140 mm, provavelmente por altura do instrumento ou do prisma anotada errada.
  - Com a exclusão proposta, o erro linear seria 6,92 mm e o de cota 1,68 mm.
  - A principal **não é aprovada** enquanto o profissional não decidir.
  - As 297 irradiações daquela ocupação ficam marcadas com "cota sob suspeita".
  - Mantendo todas as medições (como no seu último teste), o erro linear fica em 11,37 mm, que é o valor da tabela
    abaixo.

### 10.4 Outras cadernetas reais (regressão)

São duas cadernetas reais de outros levantamentos, usadas para garantir que uma mudança no código não altere um
resultado já conferido:

- **113503:** aprovada. Erro linear de 6,20 mm contra o limite de 8,12 mm (1:15 716).
- **121377:** **reprovada no fechamento angular**. Ela não foi preparada para isso: é o caso real de reprovação. O
  teste confere três coisas:
  - nada é compensado;
  - o relatório diz "REPROVADO — erro de fechamento angular fora da tolerância";
  - o erro linear (13,47 mm contra o limite de 11,44 mm, 1:10 192) aparece só como diagnóstico.

### 10.5 Resultado da caderneta de referência no aplicativo

Rodada de 21/12/2026, com todas as medições mantidas e perfil de instrumento classe 2:

| Poligonal | Erro angular | Erro linear | Precisão linear | Erro de cota | Situação |
|---|---|---|---|---|---|
| Principal (M01-M02-M03-M00) | −3,24″ (tolerância 40″) | 11,37 mm (tolerância 69,89 mm) | 1:73 776 | −1,34 mm (tolerância 109,89 mm) | Aprovada |
| PS-1 (laço em M00) | não verificável (sem ângulo de fechamento) | 6,80 mm (tolerância 31,7 mm) | 1:55 952 | +0,16 mm | Não conforme ao 5.6.5 a), pendente de aceite do responsável técnico |
| PS-2 (M01 → M02) | não verificável (sem orientação na chegada) | 21,80 mm (tolerância 27,0 mm) | 1:14 836 | −56,38 mm | Não conforme ao 5.6.5 a), pendente de aceite do responsável técnico |

**Sobre o aceite das secundárias.** Nas rodadas de teste, um aceite foi registrado nas duas secundárias **só para
exercitar o fluxo** do aplicativo (irradiações, relatórios e exportação), e não como decisão técnica. Esse aceite não
tem valor de laudo. O enquadramento correto das duas é o da tabela: o fechamento linear e o de cota estão dentro da
tolerância, mas o controle angular exigido pelo 5.6.5 a) não existe. Cabe ao responsável técnico do levantamento
aceitar ou mandar reobservar, por exemplo medindo uma visada de orientação na chegada da PS-2 ou o ângulo de
fechamento da PS-1 em M00.

---

## Glossário

- **PP / PS**: poligonal principal / poligonal secundária (NBR 13133:2021, 3.51 e 3.52).
- **Série**: nova medição do mesmo ângulo (mesma estação, mesma ré e mesma vante).
- **Precisão nominal (PNang, PNlin)**: precisão do instrumento declarada pelo fabricante.
- **Desvio-padrão (σ)**: medida da incerteza de uma coordenada ou observação; quanto menor, mais precisa.
- **Compensação de Bowditch**: distribuição do erro de fechamento linear proporcional ao comprimento dos lados.
- **Responsável técnico**: profissional que assina o levantamento e registra os aceites.
