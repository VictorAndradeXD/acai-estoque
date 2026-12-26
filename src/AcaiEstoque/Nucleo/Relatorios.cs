using System;
using System.Collections.Generic;
using System.Linq;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Totais de vendas (sem as canceladas) de um dia ou de um período.</summary>
    public sealed class TotaisVendas
    {
        public int Vendas { get; set; }
        public long TotalCentavos { get; set; }
        public long DescontosCentavos { get; set; }
        /// <summary>Recebido em cada forma, já sem o troco.</summary>
        public Dictionary<FormaPagamento, long> PorForma { get; } =
            Enum.GetValues(typeof(FormaPagamento)).Cast<FormaPagamento>().ToDictionary(f => f, f => 0L);
        public long TicketMedioCentavos => Vendas == 0 ? 0 : (TotalCentavos + Vendas / 2) / Vendas;
    }

    public sealed class VendasDoDia
    {
        /// <summary>Dia no horário local.</summary>
        public DateTime Dia { get; set; }
        public TotaisVendas Totais { get; } = new TotaisVendas();
    }

    public sealed class VendasPeriodo
    {
        public TotaisVendas Totais { get; } = new TotaisVendas();
        public int Canceladas { get; set; }
        /// <summary>Só os dias com venda, do mais recente para o mais antigo.</summary>
        public List<VendasDoDia> Dias { get; } = new List<VendasDoDia>();
    }

    public sealed class ProdutoVendido
    {
        public long ProdutoId { get; set; }
        public string Nome { get; set; } = "";
        public TipoVenda Venda { get; set; }
        /// <summary>Gramas ou unidades.</summary>
        public long Quantidade { get; set; }
        /// <summary>Soma dos itens, antes do desconto dado na venda.</summary>
        public long ValorCentavos { get; set; }
        /// <summary>Em quantas vendas o produto apareceu.</summary>
        public int Vendas { get; set; }
    }

    public sealed class CaixaDoPeriodo
    {
        public ResumoCaixa Resumo { get; set; } = new ResumoCaixa();
        /// <summary>Contado menos esperado; nulo enquanto o caixa está aberto.</summary>
        public long? DiferencaCentavos =>
            Resumo.Caixa.FechamentoContadoCentavos is long contado ? contado - Resumo.DinheiroEsperadoCentavos : (long?)null;
    }

    /// <summary>Consultas dos relatórios. Períodos são dias do horário local, com as duas pontas incluídas.</summary>
    public static class Relatorios
    {
        /// <summary>Limites em UTC (texto do banco) de [primeiro dia 00:00, dia seguinte ao último 00:00).</summary>
        internal static (string Inicio, string Fim) Limites(DateTime de, DateTime ate)
        {
            if (ate.Date < de.Date) (de, ate) = (ate, de);
            var inicio = DateTime.SpecifyKind(de.Date, DateTimeKind.Local);
            var fim = DateTime.SpecifyKind(ate.Date.AddDays(1), DateTimeKind.Local);
            return (HistoricoEnvios.Formatar(inicio), HistoricoEnvios.Formatar(fim));
        }

        static DateTime DiaLocal(string isoUtc) =>
            (HistoricoEnvios.Ler(isoUtc) ?? DateTime.MinValue).ToLocalTime().Date;

        public static VendasPeriodo Vendas(SqliteConnection c, DateTime de, DateTime ate)
        {
            var (inicio, fim) = Limites(de, ate);
            var p = new VendasPeriodo();
            var dias = new Dictionary<DateTime, VendasDoDia>();
            VendasDoDia Dia(string criadoEm)
            {
                var d = DiaLocal(criadoEm);
                if (!dias.TryGetValue(d, out var v)) dias[d] = v = new VendasDoDia { Dia = d };
                return v;
            }

            foreach (var (criado, total, desconto, cancelada) in Sql.Listar(c, @"
                SELECT criado_em, total_centavos, desconto_centavos, cancelada_em IS NOT NULL
                FROM vendas WHERE criado_em >= $inicio AND criado_em < $fim",
                r => (r.GetString(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3) == 1),
                ("$inicio", inicio), ("$fim", fim)))
            {
                if (cancelada)
                {
                    p.Canceladas++;
                    continue;
                }
                foreach (var t in new[] { p.Totais, Dia(criado).Totais })
                {
                    t.Vendas++;
                    t.TotalCentavos += total;
                    t.DescontosCentavos += desconto;
                }
            }

            foreach (var (criado, forma, valor) in Sql.Listar(c, @"
                SELECT v.criado_em, g.forma, g.valor_centavos - g.troco_centavos
                FROM venda_pagamentos g JOIN vendas v ON v.id = g.venda_id
                WHERE v.criado_em >= $inicio AND v.criado_em < $fim AND v.cancelada_em IS NULL",
                r => (r.GetString(0), Caixas.DeTexto(r.GetString(1)), r.GetInt64(2)),
                ("$inicio", inicio), ("$fim", fim)))
            {
                p.Totais.PorForma[forma] += valor;
                Dia(criado).Totais.PorForma[forma] += valor;
            }

            p.Dias.AddRange(dias.Values.OrderByDescending(d => d.Dia));
            return p;
        }

        /// <summary>Produtos vendidos no período, do maior valor para o menor.</summary>
        public static List<ProdutoVendido> MaisVendidos(SqliteConnection c, DateTime de, DateTime ate)
        {
            var (inicio, fim) = Limites(de, ate);
            return Sql.Listar(c, @"
                SELECT p.id, p.nome, p.venda, SUM(i.quantidade), SUM(i.total_centavos), COUNT(DISTINCT i.venda_id)
                FROM venda_itens i
                JOIN vendas v ON v.id = i.venda_id
                JOIN produtos p ON p.id = i.produto_id
                WHERE v.criado_em >= $inicio AND v.criado_em < $fim AND v.cancelada_em IS NULL
                GROUP BY p.id
                ORDER BY SUM(i.total_centavos) DESC, p.nome",
                r => new ProdutoVendido
                {
                    ProdutoId = r.GetInt64(0),
                    Nome = r.GetString(1),
                    Venda = Produtos.DeTexto(r.GetString(2)),
                    Quantidade = r.GetInt64(3),
                    ValorCentavos = r.GetInt64(4),
                    Vendas = (int)r.GetInt64(5),
                },
                ("$inicio", inicio), ("$fim", fim));
        }

        /// <summary>Caixas abertos no período, do mais recente para o mais antigo.</summary>
        public static List<CaixaDoPeriodo> CaixasDoPeriodo(SqliteConnection c, DateTime de, DateTime ate)
        {
            var (inicio, fim) = Limites(de, ate);
            var ids = Sql.Listar(c,
                "SELECT id FROM caixas WHERE aberto_em >= $inicio AND aberto_em < $fim ORDER BY aberto_em DESC, id DESC",
                r => r.GetInt64(0), ("$inicio", inicio), ("$fim", fim));
            return ids.Select(id => new CaixaDoPeriodo { Resumo = Caixas.Resumo(c, id) }).ToList();
        }

        /// <summary>
        /// Produtos ativos com controle de estoque que estão zerados/negativos ou no mínimo avisado.
        /// Os mais críticos primeiro.
        /// </summary>
        public static List<Produto> EstoqueBaixo(SqliteConnection c) =>
            Produtos.Listar(c, false)
                .Where(p => p.ControlaEstoque && (p.Saldo <= 0 || (p.EstoqueMinimo > 0 && p.Saldo <= p.EstoqueMinimo)))
                .OrderBy(p => p.Saldo <= 0 ? 0 : 1)
                .ThenBy(p => p.EstoqueMinimo == 0 ? 1.0 : (double)p.Saldo / p.EstoqueMinimo)
                .ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
    }
}
