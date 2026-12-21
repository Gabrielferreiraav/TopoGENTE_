using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TopoGente.Core.Entities;

/// <summary>Situação de uma poligonal no fluxo PP → PS (T6).</summary>
public enum EstadoPoligonalEnum
{
    /// <summary>Ainda não calculada.</summary>
    NaoCalculada,

    /// <summary>Calculada, mas fora da norma ou com pendência (ex.: exclusão D9 sem decisão). Não serve de apoio.</summary>
    NaoAprovada,

    /// <summary>Calculada e aprovada: a PP aprovada é o apoio das secundárias.</summary>
    Aprovada,

    /// <summary>Calculada sobre uma versão da PP que mudou: o resultado e as irradiações dela não valem mais.</summary>
    Invalidada
}

/// <summary>Situação de uma secundária e a versão da PP com que foi calculada.</summary>
/// <param name="PendenteAceiteRt">Fechamentos linear e de cota dentro, mas sem fechamento angular (D2).</param>
/// <param name="Aceite">Aceite do responsável técnico (T19); some se a PS for invalidada.</param>
public sealed record SituacaoSecundaria(
    string Nome, EstadoPoligonalEnum Estado, string? VersaoPrincipalUsada,
    bool PendenteAceiteRt = false, AceiteResponsavelTecnico? Aceite = null);

/// <summary>A PS foi pedida antes de haver uma PP aprovada (NBR 13133:2021, 3.52 e 5.3.3: a PS se apoia na PP).</summary>
public sealed class PoligonalPrincipalNaoAprovadaException : DadosInsuficientesException
{
    public PoligonalPrincipalNaoAprovadaException(string nomeSecundaria, EstadoPoligonalEnum estadoPrincipal)
        : base($"A poligonal secundária '{nomeSecundaria}' só pode ser calculada depois que a poligonal principal for aprovada " +
               $"(situação atual da principal: {Descrever(estadoPrincipal)}). A secundária usa os vértices compensados da principal " +
               "como pontos fixos (NBR 13133:2021, 3.52 e 5.3.3).")
    {
        NomeSecundaria = nomeSecundaria;
        EstadoPrincipal = estadoPrincipal;
    }

    public string NomeSecundaria { get; }
    public EstadoPoligonalEnum EstadoPrincipal { get; }

    internal static string Descrever(EstadoPoligonalEnum estado) => estado switch
    {
        EstadoPoligonalEnum.NaoCalculada => "não calculada",
        EstadoPoligonalEnum.NaoAprovada => "não aprovada",
        EstadoPoligonalEnum.Aprovada => "aprovada",
        _ => "invalidada"
    };
}

/// <summary>
/// T6: estado da rede de poligonais de uma caderneta. Regras:
/// <list type="number">
/// <item>uma secundária só é calculada com a principal <see cref="EstadoPoligonalEnum.Aprovada"/>;</item>
/// <item>a secundária guarda a versão da principal usada (assinatura das coordenadas compensadas);</item>
/// <item>se a principal for recalculada com outras coordenadas, ou deixar de estar aprovada, toda secundária calculada
/// com a versão anterior fica <see cref="EstadoPoligonalEnum.Invalidada"/>, com as irradiações dela.</item>
/// </list>
/// Recalcular a principal sem mudar as coordenadas compensadas (mesma assinatura) não invalida nada: a secundária
/// depende só dos pontos fixos.
/// </summary>
public sealed class CalculoRedePoligonal
{
    private readonly Dictionary<string, SituacaoSecundaria> _secundarias = new(StringComparer.OrdinalIgnoreCase);

    public EstadoPoligonalEnum EstadoPrincipal { get; private set; } = EstadoPoligonalEnum.NaoCalculada;

    /// <summary>Assinatura das coordenadas compensadas da principal em vigor; null se não calculada.</summary>
    public string? VersaoPrincipal { get; private set; }

    public IReadOnlyCollection<SituacaoSecundaria> Secundarias => _secundarias.Values;

    /// <summary>Registra um cálculo da principal. Retorna as secundárias que ficaram invalidadas por ele.</summary>
    public IReadOnlyList<string> RegistrarCalculoPrincipal(IReadOnlyList<PontoCoordenada> poligonalCompensada, bool aprovada)
    {
        ArgumentNullException.ThrowIfNull(poligonalCompensada);
        return RegistrarCalculoPrincipal(AssinaturaDe(poligonalCompensada), aprovada);
    }

    /// <summary>Como acima, com a assinatura já calculada (<see cref="ResultadoLevantamento.VersaoPrincipal"/>).</summary>
    public IReadOnlyList<string> RegistrarCalculoPrincipal(string versao, bool aprovada)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(versao);
        VersaoPrincipal = versao;
        EstadoPrincipal = aprovada ? EstadoPoligonalEnum.Aprovada : EstadoPoligonalEnum.NaoAprovada;

        var invalidadas = new List<string>();
        foreach (var s in _secundarias.Values.ToList())
        {
            bool calculada = s.Estado is EstadoPoligonalEnum.Aprovada or EstadoPoligonalEnum.NaoAprovada;
            if (calculada && (!aprovada || !string.Equals(s.VersaoPrincipalUsada, versao, StringComparison.Ordinal)))
            {
                _secundarias[s.Nome] = s with { Estado = EstadoPoligonalEnum.Invalidada, Aceite = null }; // o aceite era daquele cálculo
                invalidadas.Add(s.Nome);
            }
        }
        return invalidadas;
    }

    /// <summary>Lança <see cref="PoligonalPrincipalNaoAprovadaException"/> se a principal não está aprovada.</summary>
    public void ExigirPrincipalAprovada(string nomeSecundaria)
    {
        if (EstadoPrincipal != EstadoPoligonalEnum.Aprovada)
            throw new PoligonalPrincipalNaoAprovadaException(nomeSecundaria, EstadoPrincipal);
    }

    /// <summary>
    /// Registra o cálculo de uma secundária sobre a versão em vigor da principal (que tem de estar aprovada).
    /// Recalcular descarta o aceite anterior: o RT aceitou aquele resultado, não o novo.
    /// </summary>
    public void RegistrarCalculoSecundaria(string nome, bool aprovada, bool pendenteAceiteRt = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ExigirPrincipalAprovada(nome);
        _secundarias[nome] = new SituacaoSecundaria(nome.Trim(),
            aprovada ? EstadoPoligonalEnum.Aprovada : EstadoPoligonalEnum.NaoAprovada, VersaoPrincipal,
            PendenteAceiteRt: !aprovada && pendenteAceiteRt);
    }

    /// <summary>
    /// T19 (D2): aceite do RT para uma PS calculada sobre a PP em vigor, com linear e cota dentro e sem fechamento
    /// angular. A partir daí ela serve de apoio (<see cref="EstadoPoligonalEnum.Aprovada"/>). Se a finalidade é
    /// INCRA, o aceite fica registrado, mas a conformidade continua negada (<see cref="Services.ConformidadePoligonalSecundaria"/>).
    /// </summary>
    public void RegistrarAceiteRt(string nome, AceiteResponsavelTecnico aceite)
    {
        ArgumentNullException.ThrowIfNull(aceite);
        if (!_secundarias.TryGetValue(nome, out var s))
            throw new InvalidOperationException($"A secundária '{nome}' ainda não foi calculada: não há o que aceitar.");
        if (s.Estado == EstadoPoligonalEnum.Invalidada || !string.Equals(s.VersaoPrincipalUsada, VersaoPrincipal, StringComparison.Ordinal))
            throw new InvalidOperationException($"A secundária '{nome}' foi calculada sobre outra versão da principal: calcule-a de novo antes do aceite.");
        if (!s.PendenteAceiteRt)
            throw new InvalidOperationException(
                $"A secundária '{nome}' não está pendente de aceite: o aceite do responsável técnico só cobre a falta do fechamento angular (5.6.5 a)), " +
                "com os fechamentos linear e de cota dentro da tolerância.");
        _secundarias[s.Nome] = s with { Estado = EstadoPoligonalEnum.Aprovada, Aceite = aceite };
    }

    /// <summary>
    /// T8: a secundária serve de apoio às irradiações só se estiver aprovada (ou aceita pelo RT) sobre a versão em
    /// vigor da principal.
    /// </summary>
    public bool SecundariaServeDeApoio(string nome) =>
        _secundarias.TryGetValue(nome, out var s) &&
        s.Estado == EstadoPoligonalEnum.Aprovada &&
        EstadoPrincipal == EstadoPoligonalEnum.Aprovada &&
        string.Equals(s.VersaoPrincipalUsada, VersaoPrincipal, StringComparison.Ordinal);

    public void ExigirSecundariaApoio(string nome)
    {
        if (SecundariaServeDeApoio(nome)) return;
        var s = Secundaria(nome);
        string situacao = s == null ? "ainda não calculada"
            : s.Estado == EstadoPoligonalEnum.Invalidada || !string.Equals(s.VersaoPrincipalUsada, VersaoPrincipal, StringComparison.Ordinal)
                ? "calculada sobre outra versão da principal"
                : s.PendenteAceiteRt ? "pendente de aceite do responsável técnico (5.6.5 a))" : "não aprovada";
        throw new DadosInsuficientesException(
            $"As irradiações da secundária '{nome}' só podem ser calculadas com ela aprovada ou aceita pelo responsável técnico (situação atual: {situacao}).");
    }

    public SituacaoSecundaria? Secundaria(string nome) => _secundarias.TryGetValue(nome, out var s) ? s : null;

    public EstadoPoligonalEnum EstadoSecundaria(string nome) =>
        _secundarias.TryGetValue(nome, out var s) ? s.Estado : EstadoPoligonalEnum.NaoCalculada;

    /// <summary>A secundária pode ser calculada agora (a principal está aprovada).</summary>
    public bool SecundariaLiberada => EstadoPrincipal == EstadoPoligonalEnum.Aprovada;

    /// <summary>Esquece tudo (nova caderneta).</summary>
    public void Reiniciar()
    {
        _secundarias.Clear();
        EstadoPrincipal = EstadoPoligonalEnum.NaoCalculada;
        VersaoPrincipal = null;
    }

    /// <summary>
    /// Assinatura das coordenadas compensadas: nome e X, Y, Z arredondados a 0,1 mm, na ordem da poligonal
    /// (abaixo disso a diferença é ruído numérico e não muda a secundária).
    /// </summary>
    public static string AssinaturaDe(IReadOnlyList<PontoCoordenada> poligonal)
    {
        ArgumentNullException.ThrowIfNull(poligonal);
        var sb = new StringBuilder();
        foreach (var p in poligonal)
            sb.Append(CultureInfo.InvariantCulture, $"{p.Nome.Trim().ToUpperInvariant()};{p.X:F4};{p.Y:F4};{p.Z:F4}|");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash, 0, 6);
    }
}
