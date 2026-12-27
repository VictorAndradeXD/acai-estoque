using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque.Telas
{
    /// <summary>Vendas do período, mais vendidos, caixas e estoque baixo. Exporta a lista para planilha (CSV).</summary>
    internal sealed class PaginaRelatorios : Pagina
    {
        enum Secao { PorDia, MaisVendidos, Caixas, EstoqueBaixo }

        static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
        static readonly string[] Periodos = { "Hoje", "Ontem", "Últimos 7 dias", "Este mês", "Mês passado", "Escolher datas" };
        const int EscolherDatas = 5;

        readonly Servico servico;
        readonly Aviso aviso = new Aviso();
        readonly ComboBox periodo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.Fonte, Width = Ui.Px(170) };
        readonly DateTimePicker de = new DateTimePicker { Format = DateTimePickerFormat.Short, Font = Ui.Fonte, Width = Ui.Px(130) };
        readonly DateTimePicker ate = new DateTimePicker { Format = DateTimePickerFormat.Short, Font = Ui.Fonte, Width = Ui.Px(130) };
        readonly Dictionary<string, Label> valores = new Dictionary<string, Label>();
        readonly Label canceladas = Ui.Rotulo("", Ui.Pequena, Ui.TextoSuave);

        readonly Dictionary<Secao, Button> botoes = new Dictionary<Secao, Button>
        {
            [Secao.PorDia] = Ui.Botao("Vendas por dia"),
            [Secao.MaisVendidos] = Ui.Botao("Mais vendidos"),
            [Secao.Caixas] = Ui.Botao("Caixas"),
            [Secao.EstoqueBaixo] = Ui.Botao("Estoque baixo"),
        };
        readonly Button exportar = Ui.Botao("Salvar planilha");
        readonly Label nota = Ui.Rotulo("", Ui.Pequena, Ui.TextoSuave);
        readonly Label vazio = Ui.Rotulo("", cor: Ui.TextoSuave);
        readonly Lista lista = new Lista();

        Secao secao = Secao.PorDia;
        bool ajustandoDatas;

        public PaginaRelatorios(Servico servico)
        {
            this.servico = servico;

            Linha(Ui.TituloPagina("Relatórios"));
            Linha(aviso);

            var rotuloDe = Ui.Rotulo("De", cor: Ui.TextoSuave);
            var rotuloAte = Ui.Rotulo("até", cor: Ui.TextoSuave);
            foreach (var l in new[] { rotuloDe, rotuloAte }) l.Margin = Ui.Pad(14, 6, 6, 0);
            periodo.Margin = de.Margin = ate.Margin = Ui.Pad(0, 2, 0, 0);
            var linhaPeriodo = Ui.Linha(Ui.Rotulo("Período", Ui.Negrito), periodo, rotuloDe, de, rotuloAte, ate);
            ((Label)linhaPeriodo.Controls[0]).Margin = Ui.Pad(0, 6, 10, 0);
            linhaPeriodo.Margin = Ui.Pad(0, 0, 0, 14);

            Linha(Ui.Cartao(linhaPeriodo, Quadro(), canceladas));

            foreach (var b in botoes)
            {
                var s = b.Key;
                b.Value.Margin = Ui.Pad(0, 0, 6, 0);
                b.Value.Click += (o, e) => Escolher(s);
            }
            var abas = Ui.Linha(botoes.Values.Cast<Control>().ToArray());
            Linha(Ui.Cabecalho(abas, exportar));
            nota.Margin = Ui.Pad(0, 0, 0, 6);
            Linha(nota);
            Linha(vazio);
            Linha(lista, ocupaResto: true);

            periodo.Items.AddRange(Periodos);
            periodo.SelectedIndex = 0;
            AplicarPeriodo();
            periodo.SelectionChangeCommitted += (s, e) =>
            {
                AplicarPeriodo();
                Carregar();
            };
            foreach (var d in new[] { de, ate })
                d.ValueChanged += (s, e) =>
                {
                    if (ajustandoDatas) return;
                    periodo.SelectedIndex = EscolherDatas;
                    Carregar();
                };
            exportar.Click += (s, e) => Exportar();
            Marcar();
        }

        /// <summary>Quadro de totais: 4 colunas, rótulo pequeno em cima e valor embaixo.</summary>
        TableLayoutPanel Quadro()
        {
            var t = new TableLayoutPanel
            {
                ColumnCount = 4,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = Ui.Pad(0, 0, 0, 4),
            };
            for (var i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            var nomes = new[]
            {
                "Total vendido", "Vendas", "Ticket médio", "Descontos dados",
                "Dinheiro", "Pix", "Débito", "Crédito",
            };
            for (var linha = 0; linha < 2; linha++)
            {
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (var col = 0; col < 4; col++)
                {
                    var nome = nomes[linha * 4 + col];
                    var rotulo = Ui.Rotulo(nome, Ui.Pequena, Ui.TextoSuave);
                    rotulo.Margin = Ui.Pad(0);
                    var valor = Ui.Rotulo("—", linha == 0 ? Ui.Subtitulo : Ui.Negrito, linha == 0 ? Ui.Roxo : Ui.Texto);
                    valor.Margin = Ui.Pad(0, 0, 0, 10);
                    valores[nome] = valor;
                    t.Controls.Add(rotulo, col, linha * 2);
                    t.Controls.Add(valor, col, linha * 2 + 1);
                }
            }
            t.RowCount = 4;
            return t;
        }

        public override void AoMostrar()
        {
            // Os períodos relativos ("Hoje"...) andam com o relógio: recalcula ao voltar para a página.
            if (periodo.SelectedIndex != EscolherDatas) AplicarPeriodo();
            Carregar();
        }

        void AplicarPeriodo()
        {
            var hoje = DateTime.Today;
            var inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
            (DateTime, DateTime)? datas = periodo.SelectedIndex switch
            {
                0 => (hoje, hoje),
                1 => (hoje.AddDays(-1), hoje.AddDays(-1)),
                2 => (hoje.AddDays(-6), hoje),
                3 => (inicioMes, hoje),
                4 => (inicioMes.AddMonths(-1), inicioMes.AddDays(-1)),
                _ => null,
            };
            if (datas is not (DateTime inicio, DateTime fim)) return;
            ajustandoDatas = true;
            de.Value = inicio;
            ate.Value = fim;
            ajustandoDatas = false;
        }

        void Escolher(Secao s)
        {
            secao = s;
            Marcar();
            CarregarLista();
        }

        void Marcar()
        {
            foreach (var b in botoes)
            {
                var ativo = b.Key == secao;
                b.Value.BackColor = ativo ? Ui.Roxo : Color.White;
                b.Value.ForeColor = ativo ? Color.White : Ui.Roxo;
                b.Value.FlatAppearance.BorderColor = ativo ? Ui.Roxo : Ui.RoxoBorda;
                b.Value.FlatAppearance.MouseOverBackColor = ativo ? Ui.RoxoEscuro : Ui.RoxoClaro;
            }
        }

        void Carregar()
        {
            try
            {
                aviso.Limpar();
                var v = servico.ComBanco(c => Relatorios.Vendas(c, de.Value, ate.Value));
                var t = v.Totais;
                valores["Total vendido"].Text = Formato.Reais(t.TotalCentavos);
                valores["Vendas"].Text = t.Vendas.ToString("#,##0", PtBr);
                valores["Ticket médio"].Text = Formato.Reais(t.TicketMedioCentavos);
                valores["Descontos dados"].Text = Formato.Reais(t.DescontosCentavos);
                valores["Dinheiro"].Text = Formato.Reais(t.PorForma[FormaPagamento.Dinheiro]);
                valores["Pix"].Text = Formato.Reais(t.PorForma[FormaPagamento.Pix]);
                valores["Débito"].Text = Formato.Reais(t.PorForma[FormaPagamento.Debito]);
                valores["Crédito"].Text = Formato.Reais(t.PorForma[FormaPagamento.Credito]);
                canceladas.Text = v.Canceladas == 0
                    ? "Nenhuma venda cancelada no período."
                    : $"{v.Canceladas} venda(s) cancelada(s) no período, fora destes totais.";
                CarregarLista(v);
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void CarregarLista(VendasPeriodo? jaCarregado = null)
        {
            try
            {
                lista.BeginUpdate();
                lista.Items.Clear();
                switch (secao)
                {
                    case Secao.PorDia: PorDia(jaCarregado ?? servico.ComBanco(c => Relatorios.Vendas(c, de.Value, ate.Value))); break;
                    case Secao.MaisVendidos: MaisVendidos(); break;
                    case Secao.Caixas: Caixas(); break;
                    case Secao.EstoqueBaixo: EstoqueBaixo(); break;
                }
                lista.EndUpdate();
                lista.AjustarColunas();
                vazio.Visible = lista.Items.Count == 0;
                lista.Visible = lista.Items.Count > 0;
                exportar.Enabled = lista.Items.Count > 0;
            }
            catch (Exception e)
            {
                lista.EndUpdate();
                aviso.Erro(e);
            }
        }

        void PorDia(VendasPeriodo v)
        {
            lista.DefinirColunas(("Dia", 16, false), ("Vendas", 8, true), ("Total", 12, true), ("Ticket médio", 11, true),
                ("Dinheiro", 11, true), ("Pix", 11, true), ("Débito", 11, true), ("Crédito", 11, true));
            nota.Text = "Valores recebidos, já sem o troco e sem as vendas canceladas.";
            vazio.Text = "Nenhuma venda no período.";
            foreach (var d in v.Dias)
            {
                var t = d.Totais;
                lista.Items.Add(new ListViewItem(new[]
                {
                    d.Dia.ToString("ddd, dd/MM/yyyy", PtBr),
                    t.Vendas.ToString(PtBr),
                    Formato.Reais(t.TotalCentavos),
                    Formato.Reais(t.TicketMedioCentavos),
                    Formato.Reais(t.PorForma[FormaPagamento.Dinheiro]),
                    Formato.Reais(t.PorForma[FormaPagamento.Pix]),
                    Formato.Reais(t.PorForma[FormaPagamento.Debito]),
                    Formato.Reais(t.PorForma[FormaPagamento.Credito]),
                }));
            }
        }

        void MaisVendidos()
        {
            var produtos = servico.ComBanco(c => Relatorios.MaisVendidos(c, de.Value, ate.Value));
            lista.DefinirColunas(("#", 4, true), ("Produto", 34, false), ("Quantidade", 14, true),
                ("Em quantas vendas", 14, true), ("Valor", 14, true), ("% do valor", 10, true));
            nota.Text = "Do maior valor vendido para o menor. Valor dos itens antes do desconto dado na venda.";
            vazio.Text = "Nenhum produto vendido no período.";
            var total = Math.Max(1, produtos.Sum(p => p.ValorCentavos));
            var posicao = 0;
            foreach (var p in produtos)
                lista.Items.Add(new ListViewItem(new[]
                {
                    (++posicao).ToString(PtBr),
                    p.Nome,
                    Formato.Quantidade(p.Quantidade, p.Venda),
                    p.Vendas.ToString(PtBr),
                    Formato.Reais(p.ValorCentavos),
                    (p.ValorCentavos * 100m / total).ToString("0.0", PtBr) + "%",
                }));
        }

        void Caixas()
        {
            var caixas = servico.ComBanco(c => Relatorios.CaixasDoPeriodo(c, de.Value, ate.Value));
            lista.DefinirColunas(("Aberto em", 13, false), ("Fechado em", 13, false), ("Vendas", 7, true),
                ("Vendido", 11, true), ("Dinheiro esperado", 12, true), ("Contado", 10, true), ("Diferença", 11, true),
                ("Observação", 23, false));
            nota.Text = "Dinheiro esperado = fundo de troco + vendas em dinheiro (sem o troco). Diferença = contado − esperado.";
            vazio.Text = "Nenhum caixa aberto no período.";
            foreach (var x in caixas)
            {
                var r = x.Resumo;
                var dif = x.DiferencaCentavos;
                var item = new ListViewItem(new[]
                {
                    Formato.DataHora(r.Caixa.AbertoEm),
                    r.Caixa.FechadoEm is DateTime f ? Formato.DataHora(f) : "aberto agora",
                    r.Vendas.ToString(PtBr),
                    Formato.Reais(r.TotalVendidoCentavos),
                    Formato.Reais(r.DinheiroEsperadoCentavos),
                    r.Caixa.FechamentoContadoCentavos is long contado ? Formato.Reais(contado) : "—",
                    dif is long d ? (d > 0 ? "+" : d < 0 ? "-" : "") + Formato.Reais(Math.Abs(d)) : "—",
                    r.Caixa.Observacao ?? "",
                }) { UseItemStyleForSubItems = false };
                if (dif is long dd) item.SubItems[6].ForeColor = dd == 0 ? Ui.Verde : dd < 0 ? Ui.Vermelho : Ui.Amarelo;
                if (r.Caixa.FechadoEm == null) item.SubItems[1].ForeColor = Ui.Verde;
                item.SubItems[7].ForeColor = Ui.TextoSuave;
                lista.Items.Add(item);
            }
        }

        void EstoqueBaixo()
        {
            var produtos = servico.ComBanco(c => Relatorios.EstoqueBaixo(c));
            lista.DefinirColunas(("Produto", 40, false), ("Saldo agora", 18, true), ("Avisar quando chegar a", 20, true),
                ("Situação", 22, false));
            nota.Text = "Situação de agora (não depende do período). Produtos sem controle de estoque não aparecem.";
            vazio.Text = "Nenhum produto com estoque baixo.";
            foreach (var p in produtos)
            {
                var critico = p.Saldo <= 0;
                var item = new ListViewItem(new[]
                {
                    p.Nome,
                    Formato.Quantidade(p.Saldo, p.Venda),
                    p.EstoqueMinimo > 0 ? Formato.Quantidade(p.EstoqueMinimo, p.Venda) : "—",
                    p.Saldo < 0 ? "Negativo: confira o estoque" : p.Saldo == 0 ? "Acabou" : "Comprar mais",
                }) { UseItemStyleForSubItems = false };
                item.SubItems[3].ForeColor = critico ? Ui.Vermelho : Ui.Amarelo;
                if (p.Saldo < 0) item.SubItems[1].ForeColor = Ui.Vermelho;
                lista.Items.Add(item);
            }
        }

        string NomeArquivo()
        {
            var nome = secao switch
            {
                Secao.PorDia => "vendas-por-dia",
                Secao.MaisVendidos => "mais-vendidos",
                Secao.Caixas => "caixas",
                _ => "estoque-baixo",
            };
            if (secao == Secao.EstoqueBaixo) return $"{nome}-{DateTime.Today:yyyy-MM-dd}.csv";
            var (a, b) = (de.Value.Date <= ate.Value.Date) ? (de.Value, ate.Value) : (ate.Value, de.Value);
            return a.Date == b.Date ? $"{nome}-{a:yyyy-MM-dd}.csv" : $"{nome}-{a:yyyy-MM-dd}-a-{b:yyyy-MM-dd}.csv";
        }

        /// <summary>Salva a lista como CSV com ";" (abre direto no Excel em português).</summary>
        void Exportar()
        {
            using var dialogo = new SaveFileDialog
            {
                Title = "Salvar planilha",
                Filter = "Planilha (*.csv)|*.csv",
                FileName = NomeArquivo(),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                OverwritePrompt = true,
            };
            if (dialogo.ShowDialog(FindForm()) == DialogResult.OK) SalvarPlanilha(dialogo.FileName);
        }

        /// <summary>Separado da escolha do arquivo porque os testes não operam o "Salvar como" do Windows.</summary>
        internal void SalvarPlanilha(string arquivo)
        {
            try
            {
                File.WriteAllText(arquivo, Csv(), new UTF8Encoding(true));
                aviso.Ok($"Planilha salva em {arquivo}");
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        string Csv()
        {
            static string Campo(string s) =>
                s.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", lista.Columns.Cast<ColumnHeader>().Select(c => Campo(c.Text))));
            foreach (ListViewItem i in lista.Items)
                sb.AppendLine(string.Join(";", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => Campo(s.Text))));
            return sb.ToString();
        }
    }
}
