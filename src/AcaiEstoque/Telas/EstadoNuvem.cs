using System;
using AcaiEstoque.Nucleo.Nuvem;

namespace AcaiEstoque.Telas
{
    /// <summary>Situação do backup na nuvem, compartilhada entre o menu lateral e a página Backup.</summary>
    internal sealed class EstadoNuvem
    {
        readonly Servico servico;

        public EstadoNuvem(Servico servico)
        {
            this.servico = servico;
            servico.NuvemMudou += Atualizar;
        }

        public Situacao? Situacao { get; private set; }

        public event Action? Atualizou;

        /// <summary>Tempo até a próxima tentativa; nulo se não configurado.</summary>
        public TimeSpan? Restante => Situacao?.ProximaTentativaEm - DateTime.UtcNow;

        public void Atualizar()
        {
            try
            {
                Situacao = servico.SituacaoNuvem();
            }
            catch
            {
                // Mantém a última situação conhecida.
            }
            Atualizou?.Invoke();
        }
    }
}
