using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// T10: fluxo PP → PS-1 → PS-2 na tela: calcular a PS, registrar o aceite do RT, os pontos dela entrarem no
/// levantamento (vértices no lugar dos provisórios, irradiações das estações da PS) e o relatório da PS.
/// </summary>
public sealed class DashboardSecundariasE2ETests
{
    private static readonly AceiteResponsavelTecnico Aceite =
        new("Eng. Fulano de Tal", new DateTime(2026, 12, 17, 10, 30, 0), "Controles substitutos da partida dentro de 3σ.");

    private static string ResolverReadme(string nome)
    {
        var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (dir != null)
        {
            var c = Path.Combine(dir.FullName, "readme", nome);
            if (File.Exists(c)) return c;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(nome);
    }

    private static async Task<(DashboardViewModel Vm, DashboardViewModelTestBuilder Builder)> PpAprovada(string? salvarEm = null)
    {
        var builder = new DashboardViewModelTestBuilder();
        if (salvarEm != null) builder.ComArquivoSalvamento(salvarEm);
        builder.ComCadernetaEmMemoria("cadernetadecampo.FBK", File.ReadAllLines(ResolverReadme("cadernetadecampo.FBK")));
        var vm = builder.Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        builder.MessageSpy.RespostaPadrao = true; // confirma as exclusões D9: PP aprovada
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        Assert.Equal(EstadoPoligonalEnum.Aprovada, vm.CalculoRede.EstadoPrincipal);
        return (vm, builder);
    }

    private static PoligonalDetectadaItemViewModel Item(DashboardViewModel vm, string nome) => vm.PoligonaisDetectadas.Single(p => p.Nome == nome);

    [Fact]
    public async Task ProjetoReaberto_MantemExclusoesEAceite_SemPerguntarDeNovo()
    {
        // Usuário confirma as exclusões, aceita a PS-1 e salva. Ao reabrir e processar, nada é perguntado de novo:
        // a PP continua aprovada e o aceite da PS-1 continua valendo (mesma PP, mesmo resultado da PS).
        var projeto = Path.Combine(Path.GetTempPath(), $"reabrir_{Guid.NewGuid():N}.topogente");
        try
        {
            var (vm, builder) = await PpAprovada(projeto);
            int perguntasNaPrimeira = builder.MessageSpy.Perguntas.Count;
            Assert.True(perguntasNaPrimeira > 0);
            await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));
            builder.DialogStub.Aceite = Aceite;
            await vm.RegistrarAceiteSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));
            Assert.Equal(1259, vm.TotalPontos);
            await ((AsyncRelayCommand)vm.SalvarProjetoCommand).ExecuteAsync(null);
            Assert.True(File.Exists(projeto));
            Assert.Contains("\"Decisao\": \"Confirmada\"", File.ReadAllText(projeto));

            var reaberto = new DashboardViewModelTestBuilder();
            reaberto.ComCadernetaEmMemoria(projeto, Array.Empty<string>()); // o diálogo "Abrir" devolve o .topogente salvo
            var vm2 = reaberto.Build();
            reaberto.MessageSpy.RespostaPadrao = null; // se perguntar, fica pendente (e o teste falha)
            await ((AsyncRelayCommand)vm2.AbrirProjetoCommand).ExecuteAsync(null);
            await ((AsyncRelayCommand)vm2.ProcessarCommand).ExecuteAsync(null);

            Assert.Empty(reaberto.MessageSpy.Perguntas);
            Assert.Equal(EstadoPoligonalEnum.Aprovada, vm2.CalculoRede.EstadoPrincipal);
            Assert.Equal("AZ da caderneta (linha 3)", vm2.Poligonais[0].OrigemAzimuteTexto);
            Assert.Equal(new[] { "M01", "M02", "M03", "M00", "M01" }, vm2.Poligonais[0].Estacoes);
            Assert.StartsWith("Aceita pelo responsável técnico (Eng. Fulano de Tal", Item(vm2, "PS-1").Situacao);
            Assert.Equal(1259, vm2.TotalPontos);
        }
        finally
        {
            if (File.Exists(projeto)) File.Delete(projeto);
        }
    }

    [Fact]
    public async Task FluxoPpPs1Ps2_CalculaAceitaEJuntaOsPontos()
    {
        var relatorioPp = Path.Combine(Path.GetTempPath(), $"t10_pp_{Guid.NewGuid():N}.txt");
        var (vm, builder) = await PpAprovada(relatorioPp);
        Assert.Equal(905, vm.TotalPontos);
        Assert.True(Item(vm, "PS-1").PodeCalcular);

        // PS-1 calculada: sem fechamento angular → pendente; não serve de apoio, nada entra no levantamento.
        await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));
        var ps1 = Item(vm, "PS-1");
        Assert.True(ps1.Calculada);
        Assert.False(ps1.PodeCalcular);
        Assert.Equal("Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico", ps1.Situacao);
        Assert.True(ps1.PodeAceitar);
        Assert.Contains("irradiações não calculadas", ps1.Resumo);
        Assert.Equal(905, vm.TotalPontos);
        Assert.Empty(vm.SecundariasDeApoioParaDesenho()); // pendente: sem traço no desenho
        Assert.True(vm.StaticPoligonaisSecundariasGeometry.IsEmpty());

        // Aceite do RT: a PS-1 vira apoio; A00 provisório sai, entram A00/A01/A02 compensados e 352 irradiações.
        builder.DialogStub.Aceite = Aceite;
        await vm.RegistrarAceiteSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));
        ps1 = Item(vm, "PS-1");
        Assert.Equal(new[] { "PS-1" }, builder.DialogStub.PedidosDeAceite);
        Assert.StartsWith("Aceita pelo responsável técnico (Eng. Fulano de Tal", ps1.Situacao);
        Assert.False(ps1.PodeAceitar);
        Assert.Contains("352 irradiações calculadas", ps1.Resumo);
        Assert.Equal(905 - 1 + 3 + 352, vm.TotalPontos);
        // Aceita: o traço da PS-1 aparece (laço M00 → A00 → A01 → A02 → M00), tracejado, ao lado da principal.
        var tracoPs1 = Assert.Single(vm.SecundariasDeApoioParaDesenho());
        Assert.Equal(new[] { "M00", "A00", "A01", "A02", "M00" }, tracoPs1.Select(p => p.Nome));
        Assert.False(vm.StaticPoligonaisSecundariasGeometry.IsEmpty());

        // PS-2: mesmo caminho; B00 provisório sai, entram B00/B01 e 198 irradiações (550 no total das PS).
        await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-2"));
        await vm.RegistrarAceiteSecundariaCommand.ExecuteAsync(Item(vm, "PS-2"));
        Assert.StartsWith("Aceita pelo responsável técnico", Item(vm, "PS-2").Situacao);
        Assert.Equal(905 - 2 + 5 + 550, vm.TotalPontos);
        Assert.Equal(new[] { "M01", "B00", "B01", "M02" }, vm.SecundariasDeApoioParaDesenho()[1].Select(p => p.Nome));
        builder.MessageSpy.AssertSemErros();

        // Relatório da PS (T9) com o que a tela calculou.
        var texto = vm.MontarTextoRelatorioSecundaria(vm.SecundariasCalculadas["PS-1"]);
        // NBR 13133:2021, 5.6.7: σ dos vértices da PS-1, a partir da principal.
        Assert.Contains("Precisão das coordenadas (NBR 13133:2021, 5.6.7; Anexos E, F e L)", texto);
        Assert.Matches(@"\nA02\s+\d+\.\d\s+\d+\.\d", texto);
        var precisao = vm.PrecisaoRede!;
        Assert.Empty(precisao.Avisos);
        Assert.Equal(new[] { "M02", "M03", "M00" }, precisao.Principal.Select(v => v.Nome));
        Assert.Equal(new[] { "PS-1", "PS-2" }, precisao.Secundarias.Keys.OrderBy(k => k));
        // Uma secundária nunca é mais precisa que o vértice da principal de onde parte (5.3.2).
        var m00 = precisao.Principal.Single(v => v.Nome == "M00");
        Assert.All(precisao.Secundarias["PS-1"], v => Assert.True(v.Sigma2DMm > m00.Sigma2DMm));

        // σ de cada irradiação (5.6.7): toda irradiação desta caderneta tem ré e recebe σ, maior que o da estação.
        var irr = vm.PrecisaoIrradiacoes!;
        Assert.Equal(0, irr.SemPrecisao);
        Assert.Equal(352 + 198, irr.PorEstacao.Where(e => e.Poligonal != null).Sum(e => e.Pontos)); // as irradiações das duas PS
        Assert.Contains(irr.PorEstacao, e => e.Estacao == "A02" && e.Poligonal == "PS-1" && e.Pontos == 103);
        Assert.All(irr.PorEstacao, e => Assert.True(e.MaiorSigma2DMm > e.SigmaEstacao2DMm));
        Assert.InRange(irr.MaiorSigma2D!.Precisao!.Sigma2DMm, 5, 100);
        Assert.Contains("  Precisão (NBR 13133:2021, 5.6.7; Anexo E.1 e F.3", texto);
        Assert.Contains("RESULTADO: Aceita pelo responsável técnico (Eng. Fulano de Tal, 17/12/2026 10:30)", texto);
        Assert.Contains("    A00: 249 ponto(s)", texto);

        // Reprocessar não pede o aceite de novo nem o perde (mesma PP, mesmo resultado da PS).
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        Assert.StartsWith("Aceita pelo responsável técnico", Item(vm, "PS-1").Situacao);
        Assert.Equal(905 - 2 + 5 + 550, vm.TotalPontos);
        Assert.Single(builder.DialogStub.PedidosDeAceite, n => n == "PS-1");

        // Relatório da PP: bloco das secundárias com o estado e os pontos de cada uma.
        try
        {
            vm.ExportarRelatorioQaCommand.Execute(null);
            var pp = File.ReadAllText(relatorioPp);
            Assert.Contains("POLIGONAIS SECUNDÁRIAS (apoiadas nesta poligonal; cada uma tem relatório próprio)", pp);
            Assert.Contains("PRECISÃO DAS COORDENADAS DOS VÉRTICES (NBR 13133:2021, 5.6.7", pp);
            Assert.Contains("PRECISÃO DAS IRRADIAÇÕES (NBR 13133:2021, 5.6.7", pp);
            Assert.Contains("Maior σ horizontal do levantamento:", pp);
            // O sem erro é a direção M01 → M00 (AZ), não o ponto M00, que tem σ próprio na tabela.
            Assert.Contains("Referência: M01 e a orientação M01 → M00 sem erro", pp);
            Assert.DoesNotContain("M01 e M00 sem erro", pp);
            Assert.Matches(@"\n  M02\s+principal\s+\d", pp);
            Assert.Matches(@"\n  B01\s+PS-2\s+\d", pp);
            Assert.Contains("  PS-1 (M00 → A00 → A01 → A02 → M00): Aceita pelo responsável técnico (Eng. Fulano de Tal", pp);
            Assert.Contains("    No levantamento: 3 vértice(s) compensado(s) e 352 irradiação(ões) das estações dela.", pp);
            Assert.Contains("    No levantamento: 2 vértice(s) compensado(s) e 198 irradiação(ões) das estações dela.", pp);
            // 905 − A00 e B00 provisórios = 903 da PP; 5 vértices + 550 irradiações das PS = 555; total 1458.
            Assert.Contains("  Pontos do levantamento: 903 da principal e 555 das secundárias; os vértices delas", pp);
            Assert.Contains("Vértice de secundária, fora da poligonal", pp); // tabela 1.1 (o resto quebra na célula)
            Assert.DoesNotContain("pelo RT", pp);
            Assert.DoesNotContain("só são calculadas com a secundária aprovada", pp);
        }
        finally
        {
            if (File.Exists(relatorioPp)) File.Delete(relatorioPp);
        }
    }

    [Fact]
    public async Task AceiteCancelado_PsContinuaPendente()
    {
        var (vm, builder) = await PpAprovada();
        await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-2"));
        builder.DialogStub.Aceite = null; // usuário cancela o diálogo

        await vm.RegistrarAceiteSecundariaCommand.ExecuteAsync(Item(vm, "PS-2"));

        Assert.Equal("Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico", Item(vm, "PS-2").Situacao);
        Assert.Equal(905, vm.TotalPontos);
    }

    [Fact]
    public async Task RelatorioPp_PsNaoCalculadaEPendente()
    {
        var relatorioPp = Path.Combine(Path.GetTempPath(), $"t10_pp_{Guid.NewGuid():N}.txt");
        try
        {
            var (vm, _) = await PpAprovada(relatorioPp);
            await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));

            vm.ExportarRelatorioQaCommand.Execute(null);
            var pp = File.ReadAllText(relatorioPp);

            Assert.Contains("  PS-1 (M00 → A00 → A01 → A02 → M00): Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico", pp);
            Assert.Contains("  PS-2 (M01 → B00 → B01 → M02): não calculada — Secundária: liberada (poligonal principal aprovada).", pp);
            Assert.Contains("    Nenhum ponto dela no levantamento: as irradiações das estações dela não foram calculadas.", pp);
            Assert.DoesNotContain("da principal e", pp);
        }
        finally
        {
            if (File.Exists(relatorioPp)) File.Delete(relatorioPp);
        }
    }

    [Fact]
    public async Task FinalidadeIncra_AceiteRegistrado_MasNaoConforme()
    {
        var (vm, builder) = await PpAprovada();
        vm.FinalidadeSelecionada = FinalidadeLevantamentoEnum.GeorreferenciamentoIncra;
        await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));
        Assert.StartsWith("Não conforme (MTGIR 2ª ed., cap. 3, p. 41–43)", Item(vm, "PS-1").Situacao);

        builder.DialogStub.Aceite = Aceite;
        await vm.RegistrarAceiteSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));

        Assert.Equal("Não conforme (MTGIR 2ª ed., cap. 3, p. 41–43) — aceite do responsável técnico registrado, mas não supre o MTGIR", Item(vm, "PS-1").Situacao);
        Assert.False(vm.SecundariasCalculadas["PS-1"].Conformidade.PodeExportarComoConforme);
    }

    [Fact]
    public async Task PpNaoAprovada_CalcularSecundaria_Bloqueia()
    {
        var builder = new DashboardViewModelTestBuilder().ComCadernetaEmMemoria("cadernetadecampo.FBK", File.ReadAllLines(ResolverReadme("cadernetadecampo.FBK")));
        var vm = builder.Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        builder.MessageSpy.RespostaPadrao = null; // decide depois: PP pendente
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

        await vm.CalcularSecundariaCommand.ExecuteAsync(Item(vm, "PS-1"));

        Assert.Contains(builder.MessageSpy.Erros, e => e.Titulo == "Secundária bloqueada");
        Assert.False(Item(vm, "PS-1").Calculada);
    }
}
