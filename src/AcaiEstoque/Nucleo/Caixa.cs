using System;
using System.Collections.Generic;
using System.Linq;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    public enum FormaPagamento { Dinheiro, Pix, Debito, Credito }

    public sealed class Caixa
    {
        public long Id { get; set; }
        public DateTime AbertoEm { get; set; }
        public DateTime? FechadoEm { get; set; }
        public long AberturaCentavos { get; set; }
        public long? FechamentoContadoCentavos { get; set; }
        public string? Observacao { get; set; }
    }

    /// <summary>Item pedido no caixa: o preço vem do cadastro no momento da venda.</summary>
    public sealed class ItemPedido
    {
        public long ProdutoId { get; set; }
        /// <summary>Gramas (peso) ou unidades.</summary>
        public long Quantidade { get; set; }
    }

    public sealed class Pagamento
    {
        public FormaPagamento Forma { get; set; }
        /// <summary>Valor entregue nessa forma (no dinheiro, o que o cliente deu).</summary>
        public long ValorCentavos { get; set; }
        /// <summary>Só no dinheiro.</summary>
        public long TrocoCentavos { get; set; }
    }

    public sealed class NovaVenda
    {
        public List<ItemPedido> Itens { get; set; } = new List<ItemPedido>();
        public long DescontoCentavos { get; set; }
        public List<Pagamento> Pagamentos { get; set; } = new List<Pagamento>();
    }

    public sealed class VendaResumo
    {
        public long Id { get; set; }
        public DateTime CriadoEm { get; set; }
        public long TotalCentavos { get; set; }
        public long DescontoCentavos { get; set; }
        /// <summary>Ex.: "Açaí tradicional 0,385 kg, Copo 500 ml 1 un".</summary>
        public string Itens { get; set; } = "";
        /// <summary>Ex.: "Pix + Dinheiro".</summary>
        public string Formas { get; set; } = "";
        public long TrocoCentavos { get; set; }
        public bool Cancelada { get; set; }
        public string? MotivoCancelamento { get; set; }
    }

    public sealed class ResumoCaixa
    {
        public Caixa Caixa { get; set; } = new Caixa();
        public int Vendas { get; set; }
        public int Canceladas { get; set; }
        public long TotalVendidoCentavos { get; set; }
        public long DescontosCentavos { get; set; }
        /// <summary>Recebido em cada forma, já sem o troco.</summary>
        public Dictionary<FormaPagamento, long> PorForma { get; set; } = new Dictionary<FormaPagamento, long>();
        /// <summary>Fundo de troco + dinheiro recebido (sem o troco devolvido).</summary>
        public long DinheiroEsperadoCentavos => Caixa.AberturaCentavos + PorForma[FormaPagamento.Dinheiro];
    }

    /// <summary>Como fica o pagamento com os valores digitados em cada forma.</summary>
    public sealed class CalculoPagamento
    {
        public long PagoCentavos { get; set; }
        public long FaltaCentavos { get; set; }
        public long TrocoCentavos { get; set; }
        /// <summary>Mensagem quando não dá para finalizar; nula se está tudo certo.</summary>
        public string? Problema { get; set; }
        public List<Pagamento> Pagamentos { get; set; } = new List<Pagamento>();
    }

    /// <summary>Caixa: abertura, vendas (com baixa no estoque), cancelamento e fechamento.</summary>
    public static class Caixas
    {
        internal static string ComoTexto(FormaPagamento f) => f switch
        {
            FormaPagamento.Dinheiro => "dinheiro",
            FormaPagamento.Pix => "pix",
            FormaPagamento.Debito => "debito",
            _ => "credito",
        };

        internal static FormaPagamento DeTexto(string s) => s switch
        {
            "dinheiro" => FormaPagamento.Dinheiro,
            "pix" => FormaPagamento.Pix,
            "debito" => FormaPagamento.Debito,
            "credito" => FormaPagamento.Credito,
            _ => throw new InvalidOperationException($"forma de pagamento desconhecida: {s}"),
        };

        public static string Nome(FormaPagamento f) => f switch
        {
            FormaPagamento.Dinheiro => "Dinheiro",
            FormaPagamento.Pix => "Pix",
            FormaPagamento.Debito => "Débito",
            _ => "Crédito",
        };

        static DateTime Data(string texto) => HistoricoEnvios.Ler(texto) ?? DateTime.MinValue;

        static Caixa DeLinha(SqliteDataReader r) => new Caixa
        {
            Id = r.GetInt64(0),
            AbertoEm = Data(r.GetString(1)),
            FechadoEm = r.IsDBNull(2) ? (DateTime?)null : Data(r.GetString(2)),
            AberturaCentavos = r.GetInt64(3),
            FechamentoContadoCentavos = Sql.LongOuNulo(r, 4),
            Observacao = Sql.TextoOuNulo(r, 5),
        };

        const string SelectCaixa =
            "SELECT id, aberto_em, fechado_em, abertura_centavos, fechamento_contado_centavos, observacao FROM caixas";

        /// <summary>O caixa aberto agora, se houver (o banco garante no máximo um).</summary>
        public static Caixa? Aberto(SqliteConnection c) =>
            Sql.Listar(c, SelectCaixa + " WHERE fechado_em IS NULL", DeLinha).FirstOrDefault();

        public static Caixa Buscar(SqliteConnection c, long id) =>
            Sql.Listar(c, SelectCaixa + " WHERE id = $id", DeLinha, ("$id", id)).FirstOrDefault()
            ?? throw new NaoEncontrado();

        public static Caixa Abrir(SqliteConnection c, long fundoCentavos)
        {
            if (fundoCentavos < 0) throw new ErroValidacao("O fundo de troco não pode ser negativo.");
            if (Aberto(c) != null) throw new ErroValidacao("Já existe um caixa aberto.");
            var id = (long)Sql.Escalar(c,
                "INSERT INTO caixas (abertura_centavos) VALUES ($fundo) RETURNING id", ("$fundo", fundoCentavos))!;
            return Buscar(c, id);
        }

        /// <summary>
        /// Distribui o que foi digitado em cada forma. O troco só sai do dinheiro: Pix e cartão
        /// não podem passar do que falta pagar.
        /// </summary>
        public static CalculoPagamento CalcularPagamento(long totalCentavos, long dinheiro, long pix, long debito, long credito)
        {
            var r = new CalculoPagamento();
            if (dinheiro < 0 || pix < 0 || debito < 0 || credito < 0)
            {
                r.Problema = "Os valores pagos não podem ser negativos.";
                return r;
            }
            var semDinheiro = pix + debito + credito;
            r.PagoCentavos = dinheiro + semDinheiro;
            r.FaltaCentavos = Math.Max(0, totalCentavos - r.PagoCentavos);
            r.TrocoCentavos = Math.Max(0, r.PagoCentavos - totalCentavos);
            foreach (var (forma, valor) in new[]
            {
                (FormaPagamento.Dinheiro, dinheiro), (FormaPagamento.Pix, pix),
                (FormaPagamento.Debito, debito), (FormaPagamento.Credito, credito),
            })
            {
                if (valor > 0)
                    r.Pagamentos.Add(new Pagamento
                    {
                        Forma = forma,
                        ValorCentavos = valor,
                        TrocoCentavos = forma == FormaPagamento.Dinheiro ? r.TrocoCentavos : 0,
                    });
            }
            if (semDinheiro > totalCentavos)
                r.Problema = "Pix e cartão passam do total da venda. Troco só em dinheiro.";
            else if (r.FaltaCentavos > 0)
                r.Problema = "Falta receber " + (r.FaltaCentavos / 100m).ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + ".";
            return r;
        }

        /// <summary>Registra a venda no caixa aberto, com baixa no estoque. Devolve o id da venda.</summary>
        public static long RegistrarVenda(SqliteConnection c, NovaVenda v) => Sql.EmTransacao(c, () =>
        {
            var caixa = Aberto(c) ?? throw new ErroValidacao("Abra o caixa antes de vender.");
            if (v.Itens.Count == 0) throw new ErroValidacao("Adicione pelo menos um item.");

            var itens = new List<(Produto Produto, long Quantidade, long Total)>();
            foreach (var i in v.Itens)
            {
                if (i.Quantidade <= 0) throw new ErroValidacao("A quantidade de cada item deve ser maior que zero.");
                var p = Produtos.Buscar(c, i.ProdutoId);
                if (!p.Ativo) throw new ErroValidacao($"O produto \"{p.Nome}\" está desativado.");
                itens.Add((p, i.Quantidade, Produtos.ValorCentavos(p.Venda, p.PrecoCentavos, i.Quantidade)));
            }
            var subtotal = itens.Sum(i => i.Total);
            if (v.DescontoCentavos < 0) throw new ErroValidacao("O desconto não pode ser negativo.");
            if (v.DescontoCentavos > subtotal) throw new ErroValidacao("O desconto não pode passar do valor da venda.");
            var total = subtotal - v.DescontoCentavos;

            var pagamentos = v.Pagamentos.Where(p => p.ValorCentavos != 0 || p.TrocoCentavos != 0).ToList();
            if (pagamentos.Any(p => p.ValorCentavos <= 0 || p.TrocoCentavos < 0))
                throw new ErroValidacao("Pagamento inválido.");
            if (pagamentos.Any(p => p.TrocoCentavos > 0 && (p.Forma != FormaPagamento.Dinheiro || p.TrocoCentavos >= p.ValorCentavos)))
                throw new ErroValidacao("Troco só em dinheiro, e menor que o valor recebido.");
            if (pagamentos.GroupBy(p => p.Forma).Any(g => g.Count() > 1))
                throw new ErroValidacao("Informe cada forma de pagamento uma vez só.");
            var recebido = pagamentos.Sum(p => p.ValorCentavos - p.TrocoCentavos);
            if (recebido != total)
                throw new ErroValidacao(recebido < total
                    ? "O pagamento não cobre o total da venda."
                    : "O pagamento passa do total da venda.");

            var vendaId = (long)Sql.Escalar(c, @"
                INSERT INTO vendas (caixa_id, subtotal_centavos, desconto_centavos, total_centavos)
                VALUES ($caixa, $subtotal, $desconto, $total) RETURNING id",
                ("$caixa", caixa.Id), ("$subtotal", subtotal), ("$desconto", v.DescontoCentavos), ("$total", total))!;

            foreach (var (p, qtd, totalItem) in itens)
            {
                Sql.Executar(c, @"
                    INSERT INTO venda_itens (venda_id, produto_id, quantidade, preco_centavos, total_centavos)
                    VALUES ($venda, $produto, $qtd, $preco, $total)",
                    ("$venda", vendaId), ("$produto", p.Id), ("$qtd", qtd), ("$preco", p.PrecoCentavos), ("$total", totalItem));
                // Estoque zerado não impede a venda (a loja não pode parar); o produto aparece como negativo.
                if (p.ControlaEstoque)
                    Sql.Executar(c, @"
                        INSERT INTO movimentacoes_estoque (produto_id, tipo, quantidade, venda_id)
                        VALUES ($produto, 'venda', $qtd, $venda)",
                        ("$produto", p.Id), ("$qtd", -qtd), ("$venda", vendaId));
            }
            foreach (var pg in pagamentos)
                Sql.Executar(c, @"
                    INSERT INTO venda_pagamentos (venda_id, forma, valor_centavos, troco_centavos)
                    VALUES ($venda, $forma, $valor, $troco)",
                    ("$venda", vendaId), ("$forma", ComoTexto(pg.Forma)), ("$valor", pg.ValorCentavos), ("$troco", pg.TrocoCentavos));
            return vendaId;
        });

        /// <summary>Cancela uma venda do caixa aberto e devolve as quantidades ao estoque.</summary>
        public static void CancelarVenda(SqliteConnection c, long vendaId, string? motivo) => Sql.EmTransacao(c, () =>
        {
            var caixa = Aberto(c) ?? throw new ErroValidacao("Só dá para cancelar vendas com o caixa aberto.");
            var venda = Sql.Listar(c, "SELECT caixa_id, cancelada_em FROM vendas WHERE id = $id",
                r => (Caixa: r.GetInt64(0), Cancelada: !r.IsDBNull(1)), ("$id", vendaId)).FirstOrDefault();
            if (venda == default) throw new NaoEncontrado();
            if (venda.Caixa != caixa.Id) throw new ErroValidacao("Só dá para cancelar vendas do caixa aberto.");
            if (venda.Cancelada) throw new ErroValidacao("Essa venda já foi cancelada.");

            var texto = string.IsNullOrWhiteSpace(motivo) ? null : motivo!.Trim();
            Sql.Executar(c, @"
                UPDATE vendas SET cancelada_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), motivo_cancelamento = $motivo
                WHERE id = $id", ("$id", vendaId), ("$motivo", texto));
            Sql.Executar(c, @"
                INSERT INTO movimentacoes_estoque (produto_id, tipo, quantidade, venda_id, observacao)
                SELECT produto_id, 'cancelamento', -quantidade, venda_id, $obs
                FROM movimentacoes_estoque WHERE venda_id = $id AND tipo = 'venda'",
                ("$id", vendaId), ("$obs", texto));
            return 0;
        });

        /// <summary>Vendas de um caixa, mais recentes primeiro.</summary>
        public static List<VendaResumo> Vendas(SqliteConnection c, long caixaId)
        {
            var vendas = Sql.Listar(c, @"
                SELECT v.id, v.criado_em, v.total_centavos, v.desconto_centavos, v.cancelada_em, v.motivo_cancelamento,
                       COALESCE((SELECT SUM(troco_centavos) FROM venda_pagamentos WHERE venda_id = v.id), 0)
                FROM vendas v WHERE v.caixa_id = $caixa ORDER BY v.id DESC",
                r => new VendaResumo
                {
                    Id = r.GetInt64(0),
                    CriadoEm = Data(r.GetString(1)),
                    TotalCentavos = r.GetInt64(2),
                    DescontoCentavos = r.GetInt64(3),
                    Cancelada = !r.IsDBNull(4),
                    MotivoCancelamento = Sql.TextoOuNulo(r, 5),
                    TrocoCentavos = r.GetInt64(6),
                },
                ("$caixa", caixaId));
            if (vendas.Count == 0) return vendas;

            var itens = Sql.Listar(c, @"
                SELECT i.venda_id, p.nome, p.venda, i.quantidade
                FROM venda_itens i JOIN produtos p ON p.id = i.produto_id
                JOIN vendas v ON v.id = i.venda_id
                WHERE v.caixa_id = $caixa ORDER BY i.id",
                r => (Venda: r.GetInt64(0), Nome: r.GetString(1), Tipo: Produtos.DeTexto(r.GetString(2)), Qtd: r.GetInt64(3)),
                ("$caixa", caixaId)).ToLookup(i => i.Venda);
            var formas = Sql.Listar(c, @"
                SELECT g.venda_id, g.forma
                FROM venda_pagamentos g JOIN vendas v ON v.id = g.venda_id
                WHERE v.caixa_id = $caixa ORDER BY g.id",
                r => (Venda: r.GetInt64(0), Forma: DeTexto(r.GetString(1))),
                ("$caixa", caixaId)).ToLookup(f => f.Venda);

            foreach (var v in vendas)
            {
                v.Itens = string.Join(", ", itens[v.Id].Select(i => $"{i.Nome} {QuantidadeCurta(i.Qtd, i.Tipo)}"));
                v.Formas = string.Join(" + ", formas[v.Id].Select(f => Nome(f.Forma)));
            }
            return vendas;
        }

        static string QuantidadeCurta(long qtd, TipoVenda tipo) =>
            tipo == TipoVenda.Peso
                ? (qtd / 1000m).ToString("0.000", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " kg"
                : qtd + " un";

        /// <summary>Totais do caixa (vendas canceladas não entram).</summary>
        public static ResumoCaixa Resumo(SqliteConnection c, long caixaId)
        {
            var r = new ResumoCaixa { Caixa = Buscar(c, caixaId) };
            foreach (FormaPagamento f in Enum.GetValues(typeof(FormaPagamento))) r.PorForma[f] = 0;

            var (vendas, total, descontos) = Sql.Listar(c, @"
                SELECT COUNT(*), COALESCE(SUM(total_centavos), 0), COALESCE(SUM(desconto_centavos), 0)
                FROM vendas WHERE caixa_id = $caixa AND cancelada_em IS NULL",
                l => (l.GetInt64(0), l.GetInt64(1), l.GetInt64(2)), ("$caixa", caixaId)).First();
            r.Vendas = (int)vendas;
            r.TotalVendidoCentavos = total;
            r.DescontosCentavos = descontos;
            r.Canceladas = (int)(long)Sql.Escalar(c,
                "SELECT COUNT(*) FROM vendas WHERE caixa_id = $caixa AND cancelada_em IS NOT NULL", ("$caixa", caixaId))!;

            foreach (var (forma, valor) in Sql.Listar(c, @"
                SELECT g.forma, SUM(g.valor_centavos - g.troco_centavos)
                FROM venda_pagamentos g JOIN vendas v ON v.id = g.venda_id
                WHERE v.caixa_id = $caixa AND v.cancelada_em IS NULL
                GROUP BY g.forma",
                l => (DeTexto(l.GetString(0)), l.GetInt64(1)), ("$caixa", caixaId)))
                r.PorForma[forma] = valor;
            return r;
        }

        /// <summary>Fecha o caixa aberto com o dinheiro contado na gaveta.</summary>
        public static void Fechar(SqliteConnection c, long caixaId, long contadoCentavos, string? observacao)
        {
            if (contadoCentavos < 0) throw new ErroValidacao("O valor contado não pode ser negativo.");
            var alteradas = Sql.Executar(c, @"
                UPDATE caixas SET fechado_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now'),
                                  fechamento_contado_centavos = $contado, observacao = $obs
                WHERE id = $id AND fechado_em IS NULL",
                ("$id", caixaId), ("$contado", contadoCentavos),
                ("$obs", string.IsNullOrWhiteSpace(observacao) ? null : observacao!.Trim()));
            if (alteradas == 0) throw new ErroValidacao("Esse caixa não está aberto.");
        }
    }
}
