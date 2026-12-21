# topoGENTE — guia para quem continua o desenvolvimento

Objetivo: permitir que um desenvolvedor novo **encontre rapidamente onde cada coisa está**, entenda **qual regra da
NBR 13133:2021 cada parte implementa e qual teste a protege**, e saiba **quais dívidas técnicas existem** antes de
mexer.

Situação em 21/12/2026, branch `feature_PS` (último commit 6c39481): 658 testes de unidade e 66 de interface passando.
O documento irmão, para o responsável pelo produto, está em [guia-po-conformidade-nbr13133.md](guia-po-conformidade-nbr13133.md)
e explica as mesmas regras em linguagem de agrimensura.

---

## 1. Primeiros passos

| Tarefa | Comando ou local |
|---|---|
| Compilar tudo | `dotnet build TopoGENTE_.slnx` (saída em português: procure "0 Erro(s)") |
| Testes de unidade | `dotnet test TOPOGENTE.Test/TopoGente.Test.csproj` |
| Testes de interface (ViewModel + XAML, só Windows) | `dotnet test TopoGente.UI.E2ETests` (rode pelo projeto: a solução marca o E2E como `Build="false"` em Debug) |
| Rodar o aplicativo | `dotnet run --project TopoGente.UI/TopoGente.UI.csproj` |
| Caderneta de referência | `readme/cadernetadecampo.FBK` (PP + PS-1 + PS-2) |
| Resultado do Civil 3D da mesma caderneta | `readme/POLIGONAIS/*.trv`, `*.lsi`, `*.lso` |
| Cadernetas de regressão | `readme/113503.FBK`, `readme/121377.FBK` (esta é um caso real reprovado no fechamento angular) |
| Norma | Não está no repositório (direitos autorais). Peça a cópia ao responsável pelo produto |

**Armadilha de caixa no git.** A pasta dos testes de unidade está registrada no git como **`TopoGENTE.Test/`**. No
Windows, `TOPOGENTE.Test` funciona no disco, mas num `git add` com a grafia errada o arquivo fica de fora **sem aviso**.
Isso já aconteceu duas vezes. Confira antes de commitar:

```
git add -n --verbose <arquivos>
```

O `.slnx` também aponta `TopoGENTE.Test/TopoGENTE.Test.csproj`, enquanto o arquivo real é `TopoGente.Test.csproj`. Só
funciona porque o Windows não diferencia maiúsculas de minúsculas.

**Fora do repositório** (estão no `.gitignore` ou nunca foram versionados):

- `AGENTS.md`, `scripts/` (inclui o gerador de telas `docs/prints_ui`), `publish/` e `scratch/`.
- `docs/complementar/*.md`: análise e backlog da feature de secundárias. As decisões que importam estão resumidas na
  seção 5 deste guia.
- Os testes `TopoGente.UI.E2ETests/Fbk121377E2ETests.cs` e `TopoGENTE.Test/Loop113503FbkTests.cs`, que são locais.

---

## 2. Arquitetura

Hexagonal: o domínio matemático não conhece interface, arquivo nem biblioteca CAD.

```
TopoGente.UI (WPF, MVVM) ──► TopoGente.PresentationCore ──► TopoGente.Core ◄── TopoGente.Infrastructure
          └────────────────────────────────────────────────────►┘    ▲ portas      (FBK/CSV/LandXML, DXF, TXT,
                                                                     │              JSON do projeto, Tinfour)
```

| Projeto | Papel | Depende de |
|---|---|---|
| `TopoGente.Core` (net10.0, sem pacotes) | Entidades, regras da norma, cálculo, compensação, precisão, portas | nada |
| `TopoGente.Infrastructure` | Adaptadores: leitores de caderneta, exportadores DXF/TXT, `.topogente` em JSON, triangulação (Tinfour.NET 0.99.0-rc1, netDxf) | Core |
| `TopoGente.PresentationCore` | Relatórios em texto, apresentação de tolerâncias, unidades, máquina de estados do CAD, índices espaciais (testável sem WPF) | Core |
| `TopoGente.UI` (net10.0-windows) | Telas, ViewModels, composição | todos |

- **Raiz de composição:** `TopoGente.UI/App.xaml.cs`. Não há contêiner de injeção de dependência: tudo é criado com
  `new` e passado ao construtor do `DashboardViewModel`.
- **Portas (Core) e adaptadores:**

  | Porta | Adaptador |
  |---|---|
  | `ILeitorArquivo` / `ILeituraArquivoFactory` | `LeitorFbk`, `LeitorCsvPadrao`, `LeitorLandXml`, `LeituraArquivoFactory` |
  | `IArquivoProjetoService` | `ArquivoProjetoService` (JSON) |
  | `IExportadorDxfService` | `ExportadorDxfService` |
  | `IExportarTxtService` | `ExportarTxtService` |
  | `ITerrainTriangulator`, `ITopographicAnalytics` (`Core/Ports`) | `RichFeatureTinfourAdapter` |

  As portas internas do Core (`ILevantamentoProcessor`, `IQaCheckService`, `IOrganizarCaminhamento`,
  `IClassificadorGrafo`, `IFormatadorMemorialPericialService`) existem para a UI poder ser testada com substitutos.
- **Estados do motor:** `Core/Domain/EstadoMotor.cs` define `Bruto`, `Calculando`, `Compensado`, `ReprovadoNorma` e
  `PendenteConfirmacao`.

### Convenções de domínio

- X = Este, Y = Norte, Z = cota.
- Ângulos em graus decimais no código; a conversão para GMS fica em `ConversorAngulos` e `FormatadorUnidades`.
- Distâncias e coordenadas em metros. Desvios-padrão de distância e de coordenada em **milímetros**; de ângulo em
  **segundos**. `ModeloErroAPriori.Rho` = 206 264,8″.
- Azimute de coordenadas: `GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas`. Distância horizontal e desnível:
  `CalcularDistanciaHorizontal` e `CalcularDesnivel`.
- Toda regra da norma tem comentário XML citando o item (ex.: `NBR 13133:2021, 5.2.11`). Mantenha isso: é o que torna
  o código pesquisável por item da norma (`grep "5.6.7"`).

---

## 3. Onde está cada etapa do fluxo

`DVM` = `TopoGente.UI/ViewModels/DashboardViewModel.cs`. Para achar o método, procure pelo nome; as linhas mudam.

| Etapa | Entrada na UI | Core / Infrastructure, em ordem |
|---|---|---|
| Importar caderneta | `ImportarCadernetaCommand` → `ImportarCadernetaAsync` | `LeituraArquivoFactory` → `LeitorFbk` (comandos UNIT, NEZ, AZ, STN, PRISM, BS, AD VA) → `OrganizarCaminhamento.UnificarEstacoes` → `DetectorRedePoligonal.Detectar` → `LevantamentoProcessor.GerarEsbocoBruto` |
| Configurar a poligonal | `SequenciaPoligonalViewModel` (coleção `Poligonais`; `[0]` é a principal) | `SequenciaPoligonal`, `MetadadosCenario` |
| Orientação da partida | preenchida na importação (`AzimuteConhecido`, coordenada da ré) | `MetadadosCenario.ResolverOrientacaoPartida` (bloqueia sem orientação); `ConferenciaOrientacao` (AZ × coordenada) |
| Processar a principal | `ProcessarCommand` → `ProcessarAsync` | `ClassificadorGrafo` → `LevantamentoProcessor.Processar` → `ProcessarUnico`: reduções e recíprocas → `CombinadorSeriesAngulares` → `AvaliadorMedicoesLance` → malha bruta → limite de 35 km → `CompensacaoStrategyFactory` (`CompensacaoFechadaStrategy` / `CompensacaoEnquadradaStrategy` / `VerificacaoLinhaBaseStrategy`) com `Tolerancia*Strategy` → `CondicoesNivelamentoTrigonometrico` → `CalculoIrradiacaoVisitor` → `ClassificadorNomesRepetidos` |
| Medição discordante | `PerguntarExclusoesPendentes` | `AvaliadorMedicoesLance` (proposta), `DecisaoExclusaoMedicao`; a PP fica `PendenteConfirmacao` até decidir |
| Conferências (QA) | depois do processamento | `QaCheckService` → `RelatorioQA` |
| Rede PP → PS | `CalcularSecundariaCommand` → `ProcessarSecundarias` | `CalculoRedePoligonal` (estado e versão da PP) → `ProcessadorSecundarias` → `CalculoPoligonalSecundariaService` → `CalculadoraPoligonalApoiada` → `ConformidadePoligonalSecundaria` → `ControlesSubstitutosPsService` → `IrradiacoesSecundariaService` → `ResultadoLevantamento.AplicarSecundarias` |
| Aceite do responsável técnico | `RegistrarAceiteSecundariaCommand` | `AceiteResponsavelTecnico`, `CalculoRedePoligonal.RegistrarAceiteRt`; o aceite cai se a PP ou o resultado da PS mudarem |
| Precisão (5.6.7) | `CalcularPrecisaoRede` e `CalcularPrecisaoIrradiacoes` no DVM | `PrecisaoRedePoligonal` → `PropagacaoPrecisaoPoligonal` (`Propagar`, `Passo`, `SigmaAzimuteSegundos`); `PrecisaoIrradiacoes`; σ das observações em `ModeloErroAPriori` + `PerfilInstrumento` |
| Relatório da PP | `ExportarRelatorioQaCommand` → `MontarTextoRelatorioPoligonal` | `FormatadorRelatorioPoligonal` (PresentationCore) + capítulos de `FormatadorMemorialPericialService` (Core) |
| Relatório da PS | `ExportarRelatorioSecundariaCommand` | `FormatadorRelatorioSecundaria`; a tabela de σ fica em `FormatadorPrecisaoVertices` |
| Exportar TXT | `ExportarTxtCommand` | `ExportarTxtService.ExportarCoordenadasGestor` (lista de pontos, com σ nas duas últimas colunas) e `ExportarMemoriaCalculo` |
| Exportar DXF | `ExportarDxfCommand` | `DxfExportPayload` → `ExportadorDxfService` (layers da PP, PS, pontos, MDT, curvas) |
| Salvar e reabrir | `SalvarProjetoCommand` / `AbrirProjetoCommand` | `ProjetoTopo` (JSON, versão "2.0") com caderneta, sequências (`ConfiguracaoSequenciaDto`), decisões (`DecisaoExclusaoDto`), aceites (`AceiteSecundariaDto`), perfil e finalidade |
| Modelo do terreno | `RenderizarTinDeResultadoAsync` | `EntradaMdt.Montar` → `SelecaoVerticesMdt` → `ITerrainTriangulator` (Tinfour) → `ComputeContourMap`; linhas de quebra: `AddBreaklineCommand` + `SweepLineValidator` |
| Ferramentas CAD | `DashboardView.xaml.cs` | `CadStateMachine` (PresentationCore, estados de seleção, medição e linha); `KdTree2D` para atração ao ponto |

---

## 4. Regras da NBR 13133:2021 → código → testes

Origem:

- **Norma**: literal.
- **Opção**: a norma permite opções e o código escolheu uma.
- **Decisão**: a norma é omissa; a seção 5 traz o D# correspondente.

Oráculo do teste:

- **N**: exemplo resolvido da própria norma.
- **C3D**: arquivos do Civil 3D em `readme/POLIGONAIS`, lidos por `TopoGENTE.Test/Infra/ReferenciaCivil3D.cs`.
- **FB**: caderneta real.
- **S**: dados sintéticos ou calculados à mão.

### 4.1 Classes e tolerâncias

| Regra | O que mede | Onde | Testes (oráculo) | Origem |
|---|---|---|---|---|
| 5.2.5, 3.51, 3.52: classes PP e PS | — | `ParametrosTolerancia` (presets `PoligonalPrincipalPP`, `PoligonalSecundariaPS`) | `ToleranciasNbr13133Tests.Nbr2021_PoligonalPrincipalPP_*`, `*_PoligonalSecundariaPS_*` (S) | Norma |
| 5.6.6 a): Tα = 3·p·√n + 10″ | fechamento angular | `ToleranciaNbr2021Strategy`; decisão única em `ParametrosTolerancia.AvaliarConformidadeAngular`; *n* em `CompensacaoFechadaStrategy` e `LevantamentoProcessor` | `CompensacaoFechadaTests` (tolerância 40″), `CompensacaoEnquadradaTests.Compensar_NoLimiteExatoDaToleranciaAngular_*`, `FormatadorRelatorioPoligonalTests.ConformidadeAngular_QaEEstrategiaUsamOMesmoCriterioNaFronteira` (S) | Norma; *n* = ângulos medidos (Opção) |
| 5.6.6 b): 1:12 000 | erro linear relativo | `ToleranciaNbr2021Strategy`; personalizado em `ParametrosTolerancia.CriarPersonalizado` | `CompensacaoEnquadradaTests.Compensar_FronteiraDoFechamentoLinearPP2021_*` (S); `ApresentacaoFechamentoLinearNbr2021Tests.Laudo113503_*`, `Laudo121377_*` (FB) | Norma |
| Tabela 6: C·√K (120 mm PP / 200 mm PS) | fechamento de cota | `ToleranciaNbr2021Strategy`; `ParametrosTolerancia.AvaliarConformidadeAltimetrica` | `FechamentoAltimetricoRegraUnicaTests.*` (S) | Opção (D4) |
| Tabela 2: classes de instrumento | precisão nominal | `PerfilInstrumento.ClasseNbr`, `ClasseDaDirecao`, `ClasseNbr2021` | `ModeloErroAPrioriTests.ClasseNbr_*` (S) | Norma |
| Compatibilidade do instrumento com a classe | aviso | `PerfilInstrumento.AvisoCompatibilidade`, `NominalPara` | `ModeloErroAPrioriTests.AvisoCompatibilidade_*`; E2E `PerfilInstrumentoViewModelTests.Classe3EmPP_*` | Decisão (D12) |
| Edição 1994 (classes I P a V P) | legado | `ToleranciaNbr1994Strategy` | `ToleranciasNbr13133Tests.ParametrosTolerancia_ClasseIP*` (S) | Legado |

### 4.2 Cálculo e compensação

| Regra | Onde | Testes (oráculo) | Origem |
|---|---|---|---|
| 5.6.5 a): angular conferido antes de compensar; reprova sem compensar | `CompensacaoFechadaStrategy.Compensar`, `CompensacaoEnquadradaStrategy` | `CompensacaoFechadaTests.Compensar_QuandoErroAngularExcede*` (S); `Caderneta121377_ReprovadoNoAngular_*` (FB) | Norma |
| 5.6.5 b) e NOTA: linear depois da compensação angular | mesmas estratégias | `CompensacaoFechadaTests.Compensar_QuandoReprovaAngular_CalculaErroLinearPosGiro*` | Norma |
| 5.6.4: erro angular em partes iguais | `CalcularAzimutesCompensados`; PS em `CalculadoraPoligonalApoiada` | `CalculoPoligonalSecundariaTests.Sintetica_ComOrientacaoNaChegada_*` (S) | Norma |
| 5.6.4: linear proporcional aos lados (Bowditch) | `CompensarPlanimetriaBowditch` (duas estratégias); PS em `CalculadoraPoligonalApoiada` | `Compensar_PoligonalFechadaPP2021ComLadosDesiguais_*` (S); `PoligonalFechadaCadernetaIntegracaoTests` (S); `CalculoPoligonalSecundariaTests.Ps1_IgualAoCivil` (C3D) | Opção |
| 5.6.4: cota julgada à parte (XY compensado, Z bruto se só a cota reprova) | estratégias | `*_AltimetriaReprovadaPlanimetriaAprovada_CompensaXYEMantemCotasBrutas` (S) | Opção |
| Distribuição do erro de cota proporcional à distância | `CompensarAltimetriaProporcional` | `Compensar_RateioAltimetrico_*`, `Memorial_Capitulo3_*_CitaO5_5_2_12PorAnalogia` (S) | Decisão (analogia com 5.5.2.12) |
| Tabela 4: recíprocas (média vante/ré de DH e DN) | `LevantamentoProcessor.CalcularReducoesPoligonal` | `Processar_ComVisadasReciprocas_*`, `Enquadrada_ComReducoesReciprocas_*` (S) | Opção |
| 5.6.1: dh = di·sen z | `GeometriaTopograficaHelper` | `GeometriaTopograficaSingularidadeTests` (S) | Norma |
| Orientação obrigatória na partida | `MetadadosCenario.ResolverOrientacaoPartida` | `OrientacaoPartidaObrigatoriaTests.*` (S); `ProcessarPp_OrientadaPeloAzDaCaderneta_*` (FB); E2E `SequenciaPoligonalOrientacaoTests` | Decisão (D8) |
| AZ do FBK como azimute de partida | `LeitorFbk`, `AzimuteConhecido` | `LeitorFbkAzimuteTests` (FB/S) | Decisão (D1, D5) |
| Coordenada da ré prevalece sobre AZ; aviso > 25″ | `ConferenciaOrientacao` (**chamado só pelo DVM**) | `ConferenciaOrientacao_*` (S) | Decisão (D11) |
| Tabela 6: visada máxima; 5.5.3.1: > 125 m sem recíproca | `CondicoesNivelamentoTrigonometrico` (só avisos; **só na PP**) | `FechamentoAltimetricoRegraUnicaTests.Condicoes_*` (S) | Norma (aviso) |
| Anexo N f): plano topográfico ≤ 35 km | `LevantamentoProcessor.ProcessarUnico` (lança `NotSupportedException`) | **nenhum teste** | Norma |

### 4.3 Séries e medições redundantes

| Regra | Onde | Testes (oráculo) | Origem |
|---|---|---|---|
| 3.42 + Tabela 4: ângulo = média das séries | `CombinadorSeriesAngulares.Combinar` | `CombinadorSeriesAngularesTests.DuasSeriesDentroDoLimite_*`, `AnguloPertoDeZero_*` (S); valor −3,2″ em `ProcessarPp_OrientadaPeloAzDaCaderneta_*` (FB) | Norma; "série" = nova ocupação com mesma ré e vante (D7) |
| 5.2.11: rejeita uma por vez > 3 × PNang da média | `CombinadorSeriesAngulares` (`FatorLimite`) | `TresSeries_UmaDiscrepante_*`, `LimiteVemDoInstrumento_*` (S) | Norma (D9) |
| Duas séries discordantes: média + aviso | idem | `DuasSeriesForaDoLimite_AdotaAMediaEAvisaParaReobservar` (S) | Decisão (D9) |
| DH/DN repetidos: candidato pela mediana, limite 3σ com centragem, n ≥ 3, uma por lance, média das restantes | `AvaliadorMedicoesLance` | `AvaliadorMedicoesLanceTests.Caderneta_*`, `DecisaoConfirmada_*` (FB) | Decisão (D9, T14, T15) |
| PP não aprovada com exclusão pendente; cotas sob suspeita | `LevantamentoProcessor` (`MarcarCotasSobSuspeita`) | `Relatorio_ExclusaoPendente_*`, `Exportacao_*_MarcaCotaSobSuspeita` (FB); E2E `DashboardExclusaoMedicaoE2ETests` | Decisão (D9) |

### 4.4 Modelo de erro a priori (Anexo E, F.3)

| Regra | Onde | Testes (oráculo) | Origem |
|---|---|---|---|
| σDI, σZ, σDH, σ nivelamento, σ centragem, σ ângulo horizontal | `ModeloErroAPriori` | `ModeloErroAPrioriTests.ExemploE2_*`: 4,3 mm, 5″, 17,5″, 18,9″ (N); `Civil_SigmaAngular_ReproduzOLsiEmMeioSegundo` (C3D) | Norma |
| PNlin = a + b·D em soma direta (E.2), não quadratura (C.2) | `PerfilInstrumento.PrecisaoNominalLinearMm` | `PrecisaoLinear_SomaDiretaComoNoE2_NaoQuadraturaComoNoC2` (N) | Opção (registrada) |
| σ das alturas: 2 mm instrumento + 2 mm sinal | `ModeloErroAPriori.SigmaDesnivelMm` | `SigmaDesnivel_IncluiAlturasDoInstrumentoEDoSinal` (S); `ExemploF4_Cota_23_2mm` (N) | Norma |
| n = 1 por leitura (FBK tem uma face) | `AvaliadorMedicoesLance`, `CombinadorSeriesAngulares`, `PrecisaoIrradiacoes` | implícito | Opção |
| σ da média de m medições = √(Σσ²)/m | `CalculoPoligonalSecundariaService.SigmaDaMedia` | **sem teste direto** | Decisão |

### 4.5 Precisão das coordenadas (5.6.7, 5.6.8, 5.3.2, Anexo L)

| Regra | Onde | Testes (oráculo) | Origem |
|---|---|---|---|
| E.1: passo polar | `PropagacaoPrecisaoPoligonal.Passo` | `ExemploE2_PontoVisado_ComUnidadesCoerentes` (N; documenta o erro de unidade do exemplo impresso) | Norma |
| E.1: σ do azimute da ré pelas coordenadas | `SigmaAzimuteSegundos` | `ExemploE2_AzimuteDaRe_60_1Segundos` (N) | Norma |
| F.3: σZ² = σZ0² + σDN² | `Passo` | `ExemploF4_Cota_23_2mm` (N) | Norma |
| L.1.2–L.1.5: dois sentidos, menor σ | `PropagacaoPrecisaoPoligonal.Propagar` | `Fechada_PropagaNosDoisSentidos_*`, `SemOrientacaoNaChegada_*` (S); `PrecisaoRedeCadernetaTests.RedeReal_ImprimeEConfere` (FB + C3D) | Norma |
| 5.3.2: PS herda o σ da PP | `PrecisaoRedePoligonal.Calcular` | `ApoioComSigma_SecundariaNuncaMaisPrecisaQueAPrincipal` (S) | Norma |
| 5.6.8: sem covariâncias | — | — | Opção (conservador) |
| Partida e orientação sem erro | `PrecisaoRedePoligonal`, `PrecisaoIrradiacoes` | `OrientacaoPelaPartida_NaoSomaErroDeAzimuteDaRe` (S) | Decisão |
| σ de cada irradiação (n = 1, com σ da estação) | `PrecisaoIrradiacoes.Ponto` / `Calcular` | `PrecisaoIrradiacoesTests.*` (S); E2E `DashboardSecundariasE2ETests.FluxoPpPs1Ps2_*` | Norma; n = 1 é Opção |
| Saída: relatórios, memória, colunas de σ na lista de pontos | `FormatadorRelatorioPoligonal`, `FormatadorRelatorioSecundaria`, `FormatadorPrecisaoVertices`, `ExportarTxtService` | E2E (cabeçalhos); **sem teste de unidade das colunas** | Norma |

### 4.6 Poligonais secundárias

| Regra | Onde | Testes (oráculo) | Origem |
|---|---|---|---|
| 3.52, 5.3.3: PS só com PP aprovada; PP recalculada invalida PS (assinatura das coordenadas a 0,1 mm) | `CalculoRedePoligonal` | `CalculoRedePoligonalTests` (S/FB); E2E `PpNaoAprovada_CalcularSecundaria_Bloqueia` | Norma + Decisão (T6) |
| Detecção da rede pela topologia (PS em PS é detectada, não calculada) | `DetectorRedePoligonal.Detectar` | `DetectorRedePoligonalTests` (FB + S) | Decisão (T4, D6) |
| PS ancorada e orientada pelas coordenadas compensadas da PP | `CalculoPoligonalSecundariaService.Preparar` | `Ps1_IgualAoCivil`, `Ps2_ComAOrientacaoDoCivil_IgualAoCivil` (C3D) | Decisão (D3) |
| Sem orientação de chegada: calcula, não aprova sozinha (`PendenteAceiteRt`) | `CalculadoraPoligonalApoiada`, `ConformidadePoligonalSecundaria` | `SemAnguloSemAceite_PendenteComTextoDoRequisito` (S); `Ps1Real_*` (FB) | Decisão (D2) |
| Aceite do RT (justificativa ≥ 20 caracteres); INCRA = não conforme mesmo aceita | `ConformidadePoligonalSecundaria`, `FinalidadeEAceite.cs` | `ConformidadePoligonalSecundariaTests`, `ProcessadorSecundariasTests`; E2E `FinalidadeIncra_*`, `AceiteCancelado_*` | Decisão (D2, D13, T19) |
| Controles substitutos (distância e ângulo na partida contra a PP) | `ControlesSubstitutosPsService` | `ControlesSubstitutosPsTests.Ps1_*`, `Ps2_*` (FB) | Decisão (D2 d) |
| Irradiações da PS só com a PS aprovada ou aceita | `IrradiacoesSecundariaService` | `IrradiacoesSecundariaTests` (FB) | Decisão (T8) |

### 4.7 Conferências que não são da norma

| Regra | Onde | Testes |
|---|---|---|
| Ré na partida: DH e cota medidas × coordenadas (10/15 mm PP, 20/30 mm PS) | `QaCheckService.AuditarAmarracaoRePartida` | `QaCheckServiceTests`, `Caderneta113503_*` (FB) |
| Pontos de controle (`check`) | `QaCheckService` | `QaCheckService_ValidaCheckpointsComToleranciaCustomizada` (S) |
| Mesmo nome: mesmo ponto até 0,10 m; só o 1º entra no MDT | `ClassificadorNomesRepetidos`, `SelecaoVerticesMdt` | `NomesRepetidosClassificacaoTests`, `SelecaoVerticesMdtTests`; E2E `DashboardCriteriosProjetoE2ETests` |
| Verificação de linha de base (transporte sem ajuste) | `VerificacaoLinhaBaseStrategy` | `VerificacaoLinhaBaseTests` (S) |

O relatório marca essas tolerâncias como "do projeto, não da NBR". Mantenha essa distinção ao criar conferências novas.

### 4.8 Lacunas conhecidas em relação à norma

- **Anexo K** (erro longitudinal e transversal) não existe no código. O oráculo é o exemplo K.2: S = 1 181,133 m,
  fx = −0,015 m, fy = 0,035 m, [x] = −654,248 m, [y] = 983,379 m, com fl = 0,038 m e ft = 0,007 m.
- **Limite de 35 km** sem teste; **Anexo N g)** (150 m de desnível) não implementado.
- **5.5.3.1 nas PS:** a decisão D11 diz que o aviso vale também nos lances de PS, mas `CondicoesNivelamentoTrigonometrico`
  só é chamado para a PP.
- **Tabela 4** (desenvolvimento máximo, lado mínimo, número de séries, PD/PI), **5.6.2/Anexo J** (redução ao nível de
  referência), **5.8 a)–f)** (campos de identificação do relatório) e **6.3/Tabela 7** (inspeção por amostragem) não
  implementados.
- **σ das bases** é assumido zero: não há entrada para o σ de uma base GNSS.
- **MMQ** (σ0², qui-quadrado, resíduos padronizados, elipses): futuro (T18).

---

## 5. Decisões de produto já tomadas

O backlog completo não é versionado; este é o resumo que precisa acompanhar o código. "Dn" é a referência usada em
comentários e testes.

| # | Decisão | Por quê |
|---|---|---|
| D1 | O azimute de partida da PP é o `AZ` da caderneta. Nos testes contra o Civil, a orientação do Civil entra como dado de teste | A caderneta é o registro primário; o valor do Civil não tem registro de campo |
| D2 | PS sem orientação de chegada: calcula, compensa só linear e cota e fica "pendente de aceite do RT". Com finalidade INCRA, fica não conforme mesmo aceita. Relatório com controles substitutos | 5.6.5 a) não tem exceção; aceitar é responsabilidade do RT |
| D3 | PS orientada e ancorada pelas coordenadas compensadas da PP | Coerente com as irradiações; diferença para o Civil desprezível |
| D4 | Tolerâncias da PS: 3·10″·√n + 10″, 1:12 000, 200 mm·√K | 5.6.6 e Tabela 6 |
| D5 | O `AZ` do FBK preenche o azimute de partida (editável) | — |
| D6 | Escopo: PS só sobre a PP, Bowditch em cascata; PS em PS e MMQ ficam fora | 5.6.4 aceita |
| D7 | Séries (mesma estação, ré e vante) combinadas pela média | 3.42 e Tabela 4 |
| D8 | Orientação da partida obrigatória **no Core**; o limbo da ré nunca vira azimute | Evita rotação silenciosa (15°25′ nesta caderneta) |
| D9 | Medições redundantes: ângulos por 5.2.11; DH/DN por regra própria (seção 4.3); o profissional confirma cada exclusão | 5.2.11; prática de TBC, Infinity e Civil |
| D10 | Precisão: modelo a priori (Anexo E) + propagação simplificada (E, F, L); MMQ depois | 5.6.7; o Civil usa o mesmo modelo |
| D11 | Coordenada da ré vence o AZ (aviso > 25″); só nomes ocupados por `STN` viram vértice; aviso 5.5.3.1 nos lances de PS (pendente) | — |
| D12 | Perfil do instrumento por projeto; sem informação, a classe compatível com a poligonal (PP → classe 2) | Tabela 2 |
| D13 | Finalidade do levantamento (NBR 13133 ou INCRA) no projeto | Define o estado das PS sem controle angular |
| 21/12 | PNlin por soma direta (E.2), não quadratura (C.2) | Lado seguro; registrado em teste |
| 21/12 | O resultado impresso do exemplo E.2 tem erro de unidade; o código usa a fórmula coerente | Registrado em teste |

**Regra de texto.** Mensagens, relatórios e diálogos falam a língua do agrimensor: nada de D9, T10, nomes de enum,
hash ou jargão de programação. Os códigos ficam nos comentários e nos testes.

---

## 6. Testes

- **`TopoGENTE.Test`** (xUnit, FluentAssertions 8, sem WPF): `Core/` por tema (`Caminhamento`, `Compensacao`,
  `Conferencia`, `Dominio`, `Mdt`, `Memorial`, `Orientacao`, `Variancias`), `Adapters/` (leitores, exportadores, MDT,
  projeto), `PresentationCore/`, `Integracao/`. Ajudantes em `Infra/`:
  - `CadernetasReais` acha `readme/<arquivo>` subindo a partir de `bin`;
  - `ReferenciaCivil3D` lê os `.trv` e `.lsi`;
  - há builders de poligonal, resultado e terreno.
- **`TopoGente.UI.E2ETests`** (STA, sem automação de tela): `DashboardViewModelTestBuilder` liga o Core e a
  Infrastructure reais com substitutos de diálogo, arquivo e mensagem. Valida fluxos completos pelo ViewModel e
  carrega XAML real para checar bindings.
- **Catálogo de testes** (não versionado): `docs/catalogo_testes_topogente.md`.

### Ao implementar uma regra nova da norma

1. Leia o item no texto da norma e procure um **exemplo resolvido** (anexos E, F, K e outros). Ele vira o primeiro
   teste.
2. A regra vai no Core, com comentário XML citando o item. Se a norma for omissa ou ambígua, registre a decisão (seção 5)
   e um teste que a documente.
3. Teste na caderneta de referência e, se possível, contra o Civil 3D.
4. Leve ao relatório com texto de agrimensor e confirme por um teste E2E que o texto aparece.
5. Rode as duas suítes. O E2E não roda pela solução em Debug.

---

## 7. Dívidas técnicas

Levantamento de 21/12/2026. As linhas citadas são desse dia e mudam com qualquer edição: procure pelo nome do
método. Em cada item: o problema, a evidência, por que atrapalha e um **primeiro passo** pequeno e seguro.

### Saúde do build

- **Avisos.** `dotnet build TopoGENTE_.slnx` dá 0 erros e 50 avisos, **todos em `TopoGENTE.Test`**. Os mais comuns
  são S8969 (21, `!` desnecessário) e S6562 (16, `DateTime` sem `Kind`). Também há 2 CS8602 e 1 teste sem asserção
  (`BreaklineTopologiaTests`).
- **Analisador.** O SonarAnalyzer está só no projeto de testes, então os projetos de produção **nunca são
  analisados**. Não há `Directory.Build.props`, `.editorconfig` nem CI.
- **Solução incompleta.** `TopoGente.PresentationCore` não está no `.slnx`, e o E2E não compila em Debug pela solução.
- **Primeiro passo:**
  1. Sonar em todos os projetos via `Directory.Build.props`, como aviso.
  2. PresentationCore no `.slnx`.
  3. Corrigir os dois CS8602 e o teste sem asserção.
  4. Um pipeline de CI com as duas suítes.

### Prioridade alta

**A1. `DashboardViewModel` é uma classe-deus (6 737 linhas).**

- **Evidência:**
  - 3 644 das linhas são **em branco**: quase todo comando é seguido de 2 ou 3 linhas vazias.
  - Tem 209 membros públicos, cerca de 111 campos, 22 comandos e 4 interfaces, sem `#region`.
  - Há comentários com acentuação quebrada ("Coleffues", "Relat3rio").
- **Responsabilidades misturadas:** espaços de trabalho e camadas, unidades e tolerâncias (cerca de 530 linhas de
  código), câmera, zoom e HUD do CAD, secundárias e precisão, MDT, importação (`ImportarCadernetaAsync`, cerca de 445
  linhas), processamento (`ProcessarAsync`, cerca de 890 linhas, com 5 construtores de geometria), projeto,
  exportações e linha de base.
- **Por que atrapalha:** toda feature passa por esse arquivo, os conflitos de merge são certos, e quase nada ali é
  testável por unidade (os 9 arquivos E2E sobem a VM inteira).
- **Plano de extração**, cada passo num PR próprio com o E2E como rede de segurança:
  1. Commit **só de espaços**: remover as linhas em branco em excesso (o arquivo cai para cerca de 3 100 linhas, sem
     mudar comportamento) e corrigir os acentos.
  2. Apagar código morto: o bloco `Exibir*`, `DeletarElementoSelecionadoCommand` e o stub dele.
  3. `GeometriaPoligonalFactory`: os 5 blocos repetidos de `StreamGeometry` e `ConstruirBuffersGeometricos`, como
     funções puras e testáveis.
  4. `ToleranciasViewModel` como VM filha, no padrão de `PerfilInstrumentoViewModel`.
  5. `CadViewportViewModel`: câmera, HUD, atração ao ponto, `ICadCanvasContext` e desfazer/refazer.
  6. `MdtViewModel`.
  7. `SecundariasViewModel`.
  8. `LinhaBaseViewModel`.
  9. Serviço de projeto e exportação.
  10. Por último, mover para o Core as regras de domínio que restarem (A2).

**A2. Regras de domínio dentro do ViewModel.**

- **Evidência:**
  - A ré e a vante de cada estação na tabela do caminhamento (DVM perto da linha 4396) repetem
    `LevantamentoProcessor.ObterLeituraReAtiva`.
  - Lá estão também as regras de orientação da partida (D8/D11, perto da linha 3641), a árvore aprovado / pendente /
    reprovado com as mensagens da norma (perto da 4829) e a escolha dos pontos da linha de base (perto da 6286).
  - A orquestração da precisão (5.6.7) e `ConferenciaOrientacao` são chamadas só pelo DVM.
  - `SequenciaPoligonalViewModel` calcula azimute com tolerâncias diferentes no mesmo arquivo (1e-4 e 1e-3).
- **Por que atrapalha:** decisões da norma fora do alcance dos testes de unidade, que podem divergir do Core.
- **Primeiro passo:** extrair a tabela do caminhamento para uma função pura no Core e testá-la com as cadernetas reais.

**A3. Segundo caminho de cálculo na linha de base.**

- **Evidência:** `ExecutarVerificacaoLinhaBaseAsync` cria `new CompensacaoStrategyFactory()` e monta o
  `CompensacaoPoligonalInputDTO` à mão (DVM perto da 6540), quando `ProcessarAsync` já trata `VerificacaoLinhaBase`
  pelo processador.
- **Por que atrapalha:** os dois caminhos podem divergir. Um comentário ali já registra uma divergência corrigida
  (D8).
- **Primeiro passo:** um teste E2E exigindo o mesmo laudo pelos dois caminhos, depois o comando chama `ProcessarAsync`.

**A4. Estratégias de compensação copiadas.**

- **Evidência:** `CompensacaoFechadaStrategy` (609 linhas) e `CompensacaoEnquadradaStrategy` (622) compartilham 12 de
  14 métodos privados (`CalcularAzimutesCompensados`, `CompensarAltimetriaProporcional`, `CriarRateioVertices`,
  `CriarMemorialLances`…), com cerca de 263 linhas idênticas. `VerificacaoLinhaBaseStrategy` tem o seu próprio
  `CriarMemorialLances`.
- **Mais uma implementação:** a PS usa `CalculadoraPoligonalApoiada`, uma terceira implementação da mesma matemática,
  validada contra o Civil.
- **Por que atrapalha:** é o coração normativo. Uma correção no Bowditch ou na regra da cota tem de ser feita 2 ou 3
  vezes.
- **Primeiro passo:** `internal static class CompensacaoComum` com os auxiliares idênticos, coberta pelos testes que
  já existem.

**A5. Lógica de ângulo e de ré duplicada.**

- **Evidência:**
  - As irradiações da PP (`CalculoIrradiacaoVisitor`) e da PS (`IrradiacoesSecundariaService`) repetem o cálculo, mas
    acham a ré de jeitos diferentes: `TipoLeitura.Re` numa, `Purpose == "re"` na outra.
  - O teste textual `"re"`/`"vante"` aparece em 15 arquivos.
  - A redução a ±180° está escrita 5 vezes, com fronteira inconsistente (`< -180` e `<= -180`).
  - A normalização 0–360° está escrita 6 vezes.
  - A formatação GMS está escrita 3 vezes, com arredondamentos diferentes.
  - O visitor ainda tem um "fallback do legado" (`AzimuteChegada ± 180`) quando falta ré.
- **Primeiro passo:** extensões `EhRe()`/`EhVante()` no Core e uma única redução angular em
  `GeometriaTopograficaHelper`, com testes em ±180° e 360°.

**A6. Erros engolidos ou soltos.**

- **Evidência:**
  - `catch { }` na geração do esboço depois da importação.
  - Chamadas sem tratamento de erro: `Task.Run` e `_ = RenderizarTinDeResultadoAsync`.
  - O setter de `ModoCalculo` dispara `_ = ProcessarAsync(...)`.
- **Por que atrapalha:** erros somem, recálculos podem concorrer, e os testes E2E precisam fazer espera ativa.
- **Primeiro passo:** trocar o `catch { }` por um aviso e envolver as chamadas soltas num único `ExecutarSeguro`.

### Prioridade média

**M1. `DashboardView.xaml` com 3 217 linhas.**

- **Evidência:** cada item de camada é um bloco de cerca de 88 linhas quase idêntico (7 vezes), repetido de novo nos
  espaços de trabalho 2, 3 e 4. São 76 DataTriggers e 33 estilos inline.
- **Primeiro passo:** um `CamadaToggleControl` (ou um DataTemplate sobre uma lista de camadas) e os estilos num
  ResourceDictionary. Depois, um UserControl por espaço de trabalho, ligado às VMs filhas de A1.

**M2. `LevantamentoProcessor` com 1 513 linhas.**

- **Evidência:** `ProcessarUnico` tem cerca de 365 linhas e `GerarEsbocoBruto` cerca de 217. A resolução de ré e de
  fechamento ocupa as linhas 1009–1513.
- **Primeiro passo:** mover esse bloco para um `ResolvedorLeiturasRe` estático. Ele já é puro e está coberto por
  `OrientacaoInstrumentalSequenciamentoReTests`.

**M3. Camadas misturadas.**

- **Evidência:**
  - `FormatadorMemorialPericialService` está no **Core**, mas só formata texto.
  - `LaudoDiscrepanciaLinhaBase` (entidade) tem 7 propriedades `*Formatado`.
  - A PresentationCore declara os namespaces `TopoGente.UI.CadInteraction` e `TopoGente.UI.Spatial`.
  - O Core versiona `survey.pdf` (16,7 MB), `survey_compressed.docx`, `LandXML-1.2.xsd`, arquivos de `obj/` e
    `Saida_teste/coordenadas_603030101.txt`.
  - Ponto positivo: o Core não referencia WPF nem infraestrutura.
- **Primeiro passo:**
  1. Mover o formatador do memorial para `TopoGente.PresentationCore.Relatorio`.
  2. Rodar `git rm --cached` nos arquivos de `obj/` e de `Saida_teste`.
  3. Levar o PDF, o DOCX e o XSD para `docs/referencias`.

**M4. Serviços estáticos e composição manual.**

- **Evidência:** 25 classes `public static` no Core (`ProcessadorSecundarias`, `PrecisaoRedePoligonal`,
  `DetectorRedePoligonal`, `ModeloErroAPriori`…) e só 6 serviços com interface. O DVM usa
  `?? new FormatadorMemorialPericialService()`, e o `App` não passa o formatador.
- **Por que atrapalha:** o fluxo de secundárias e de precisão não pode ser substituído nos testes da VM.
- **Primeiro passo:** passar o formatador explicitamente no `App.xaml.cs` e criar `ISecundariasService` em volta de
  `ProcessadorSecundarias`.

**M5. Entidades mutáveis onde há invariantes.**

- **Evidência:** `PontoCoordenada` tem 17 `{ get; set; }`, inclusive X, Y, Z, as coordenadas brutas e `Precisao`.
  Serviços diferentes alteram esses campos depois da criação (`ClassificadorNomesRepetidos`, `MarcarCotasSobSuspeita`,
  `PrecisaoIrradiacoes`). O mesmo objeto é compartilhado entre a PP, as PS e o desenho.
- **Por que atrapalha:** uma alteração tardia muda em silêncio um resultado já usado.
- **Primeiro passo:** deixar `XBruto`, `YBruto`, `ZBruto` e `LeituraOrigem` como `init`.

**M6. Código morto.**

- **Tipos sem referência fora do próprio arquivo:** `LeituraValidator` e `ValidationResult`, `LeituraArquivoService`,
  `CaminhamentoPoligonalIterator`, `CadernetaTopografica`, `SentidoAngulo`, `EditingState`, `AngularUnitConverter`,
  `LinearUnitConverter`, `UiEventHub`, `EventHubAdapter` e `DiagnosticoErrosWindow` com sua VM.
- **Comandos sem chamador:** `DeleteBreaklineCommand`, `InsertVertexCommand` e `DeleteVertexCommand`.
- **Configuração do projeto:**
  - O csproj do Core tem 6 `Compile Remove` para arquivos que não existem mais.
  - A UI referencia **43 pacotes MahApps.Metro.IconPacks que nenhum XAML ou C# usa**: os ícones vêm de
    `materialDesign:PackIcon`.
- **Primeiro passo:** um PR só de remoção. A compilação e as duas suítes provam que nada quebra.

**M7. Nomes inconsistentes.**

- **Evidência:**
  - A pasta `Adpters.Exportadores` tem erro de digitação (o namespace está certo).
  - O arquivo `ClalculoPoligonalVisitor.cs` também tem erro de digitação.
  - Há raízes `TopoGENTE.Domain.*` e `TopoGENTE.Infrastructure.Adapters` misturadas com `TopoGente.*`.
  - Exceções ficam em dois lugares (`Entities/Exceptions.cs` e `Exceptions/`).
  - 19 de 33 enums têm o sufixo `Enum`.
  - Há duas bases MVVM em uso: `ObservableObject` e `RelayCommand` próprios, junto com os do CommunityToolkit.
  - A pasta `TopoGENTE.Test` contém o projeto `TopoGente.Test.csproj`.
- **Primeiro passo:** `git mv` nas duas grafias, renomear o csproj ou a pasta, e unificar as raízes de namespace pela
  IDE.

**M8. Lacunas e fragilidade dos testes.**

- **Sem testes:**
  - `LeitorLandXml` (398 linhas, um dos três formatos de importação).
  - `FormatadorPrecisaoVertices`.
  - As três `Tolerancia*Strategy` (exercitadas só de forma indireta).
  - O limite de 35 km.
  - `SigmaDaMedia`.
- **Fragilidade:**
  - Os dados dos testes ficam em `readme/`, pasta de documentação: arrumar essa pasta quebra os testes.
  - `DashboardExclusaoMedicaoE2ETests` espera com `Task.Delay` e verifica o estado em laço até um prazo.
  - `ThreadSafetyTests` bloqueia em `.Result`.
- **Primeiro passo:**
  1. Mover os dados de teste para `TopoGENTE.Test/Fixtures/`, copiados para a saída.
  2. Criar `LeitorLandXmlTests`.
  3. No E2E, aguardar `AsyncRelayCommand.ExecutionTask` em vez de esperar com `Task.Delay`.

### Prioridade baixa

- **Bagunça no repositório:**
  - Na raiz, fora do git: PNGs de diagramas (4,5 MB), `scratch/` e um `$tmpDir/` vazio deixado por um script.
  - Em `readme/`: relatórios de auditoria e de PS gerados à mão (um com sufixo duplicado
    `_MemoriaCalculo_MemoriaCalculo`).
  - Arquivos `.trx` versionados em `docs/complementar`.
  - **Primeiro passo:** `.gitignore` para `scratch/`, `$tmpDir/`, `*.trx` e `readme/Relatorio_*`, e os diagramas em
    `docs/diagramas/`.
- **README desatualizado:**
  - Fala em 217 testes (são 658 + 66) e aponta o csproj com a grafia errada.
  - Descreve a PresentationCore só como formatação de unidades.
  - Não avisa que o E2E fica fora do build Debug nem que os testes dependem de `readme/`.
  - **Decisão pendente:** se o `AGENTS.md` (instruções de arquitetura do projeto) deve ser versionado.
- **Nome do arquivo da memória:** ao exportar o TXT, a memória recebe sempre o sufixo `_MemoriaCalculo`. Se o nome
  escolhido já termina assim, o sufixo dobra.
- **Constantes mágicas:** 58 literais de epsilon (`1e-3`, `1e-4`, `1e-6`) para "mesmo ponto" e "mesma altura".
  **Primeiro passo:** uma classe `Tolerancias.Geometricas`.
- **Exceções como controle de fluxo:** `DadosInsuficientesException` é usada para isso em dois pontos do Core.
- **Nomes que enganam:**
  - `ParametrosTolerancia.PrecisaoInstrumentoP` é documentado como precisão do instrumento, mas é a precisão da
    finalidade (D12).
  - `ToleranciaInfoHelper` cita "Tabela 4 e 5" (a 5 é de nivelamento geométrico).
  - A constante `PrecisaoEquipamentoSegundos = 5.0` não é usada nas duas estratégias.
  - `LevantamentoProcessor.ToleranciaFechamento = 0.05` ("5 cm por km") não tem base na norma.
- **Pacote de teste:** o FluentAssertions 8 está sob licença comercial da Xceed. Confira se o uso do projeto se
  enquadra.

### Ordem sugerida para pagar

1. Sem risco: remover as linhas em branco do DVM, o código morto e os IconPacks.
2. Higiene: `obj/`, `Saida_teste`, PDF/DOCX fora do Core, `.gitignore`, README, PresentationCore no `.slnx`.
3. Nomes: `Adpters`, `Clalculo`, grafia do csproj, raízes de namespace.
4. Auxiliares únicos de ângulo e de ré (A5), depois os auxiliares comuns das estratégias (A4). Os dois já têm testes.
5. Regras de domínio fora da VM (A2, A3), depois a divisão da VM (A1) junto com a do XAML (M1).
6. Analisadores em todos os projetos e CI.

---

## 8. Próximos passos sugeridos

1. **T21 — Anexo K** (normativo), com o exemplo K.2 como oráculo.
2. **Pagar as dívidas de prioridade alta da seção 7** antes de novas features grandes; a maior é o `DashboardViewModel`.
3. **Fechar lacunas baratas:** teste do limite de 35 km, aviso 5.5.3.1 nas PS, teste unitário das colunas de σ.
4. **T18 — MMQ**, quando houver demanda (INCRA/SIGEF).
5. **PS apoiada em PS** (a detecção já existe).
