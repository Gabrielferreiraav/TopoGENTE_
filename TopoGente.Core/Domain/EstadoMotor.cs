namespace TopoGente.Core.Domain
{
    public enum EstadoMotor
    {
        Bruto,
        Calculando,
        Compensado,
        ReprovadoNorma,

        /// <summary>Fechamentos dentro da tolerância, mas há exclusão de medição (D9) sem decisão do usuário.</summary>
        PendenteConfirmacao
    }
}