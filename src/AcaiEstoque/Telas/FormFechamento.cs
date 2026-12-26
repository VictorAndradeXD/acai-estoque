using System;
using System.Drawing;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque.Telas
{
    /// <summary>Resumo do caixa e conferência do dinheiro da gaveta antes de fechar.</summary>
    internal sealed class FormFechamento : Form
    {
        readonly ResumoCaixa resumo;
        readonly TextBox contado = Ui.CaixaTexto(15);
        readonly TextBox observacao = Ui.CaixaTexto(300);
        readonly Label diferenca = Ui.Rotulo("", Ui.Subtitulo);
        readonly Button confirmar = Ui.Botao("Fechar caixa", primario: true);

        public long ContadoCentavos { get; private set; }
        public string Observacao => observacao.Text;

        public FormFechamento(ResumoCaixa resumo)
        {
            this.resumo = resumo;
            Text = "Fechar caixa";
            Font = Ui.Fonte;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var tabela = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Ui.Pad(0, 0, 0, 12) };
            void Par(string rotulo, string valor, bool forte = false)
            {
                var l = Ui.Rotulo(rotulo, forte ? Ui.Negrito : Ui.Fonte, forte ? Ui.Texto : Ui.TextoSuave);
                var v = Ui.Rotulo(valor, forte ? Ui.Negrito : Ui.Fonte);
                l.Margin = Ui.Pad(0, 0, 24, 6);
                v.Anchor = AnchorStyles.Right;
                tabela.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                tabela.RowCount = tabela.RowStyles.Count;
                tabela.Controls.Add(l, 0, tabela.RowCount - 1);
                tabela.Controls.Add(v, 1, tabela.RowCount - 1);
            }
            Par("Aberto em", Formato.DataHora(resumo.Caixa.AbertoEm));
            Par("Vendas", resumo.Vendas + (resumo.Canceladas > 0 ? $" ({resumo.Canceladas} cancelada(s), fora da conta)" : ""));
            Par("Total vendido", Formato.Reais(resumo.TotalVendidoCentavos), forte: true);
            if (resumo.DescontosCentavos > 0) Par("Descontos dados", Formato.Reais(resumo.DescontosCentavos));
            foreach (FormaPagamento f in Enum.GetValues(typeof(FormaPagamento)))
                Par("   " + Caixas.Nome(f), Formato.Reais(resumo.PorForma[f]));
            Par("Fundo de troco", Formato.Reais(resumo.Caixa.AberturaCentavos));
            Par("Dinheiro que deve ter na gaveta", Formato.Reais(resumo.DinheiroEsperadoCentavos), forte: true);

            contado.Width = Ui.Px(200);
            Ui.Dica(contado, "0,00");
            var campoContado = Ui.ComRotulo("Dinheiro contado na gaveta (R$)", contado);
            var campoObs = Ui.ComRotulo("Observação (opcional)", observacao);
            var cancelar = Ui.Botao("Voltar");
            cancelar.DialogResult = DialogResult.Cancel;

            var corpo = Ui.Coluna(
                Ui.TituloSecao("Resumo do caixa"),
                tabela,
                campoContado,
                diferenca,
                campoObs,
                Ui.Cabecalho(new Label { AutoSize = true }, cancelar, confirmar));
            corpo.Dock = DockStyle.None;
            corpo.Padding = Ui.Pad(20);
            corpo.Width = Ui.Px(460);
            corpo.AutoSize = true;
            Controls.Add(corpo);
            CancelButton = cancelar;
            AcceptButton = confirmar;

            contado.TextChanged += (s, e) => AtualizarDiferenca();
            confirmar.Click += (s, e) => Confirmar();
            AtualizarDiferenca();
        }

        public static string TextoDiferenca(long diferenca) =>
            diferenca == 0 ? "O dinheiro bateu."
            : diferenca > 0 ? $"Sobrou {Formato.Reais(diferenca)} na gaveta."
            : $"Faltou {Formato.Reais(-diferenca)} na gaveta.";

        void AtualizarDiferenca()
        {
            if (contado.Text.Trim().Length == 0)
            {
                diferenca.Text = "Conte o dinheiro da gaveta e digite o valor acima.";
                diferenca.ForeColor = Ui.TextoSuave;
                confirmar.Enabled = false;
                return;
            }
            var valor = Formato.LerReais(contado.Text);
            confirmar.Enabled = valor != null;
            if (valor == null)
            {
                diferenca.Text = "Valor inválido. Use, por exemplo, 152,50.";
                diferenca.ForeColor = Ui.Vermelho;
                return;
            }
            var d = valor.Value - resumo.DinheiroEsperadoCentavos;
            diferenca.Text = TextoDiferenca(d);
            diferenca.ForeColor = d == 0 ? Ui.Verde : Ui.Amarelo;
        }

        void Confirmar()
        {
            var valor = Formato.LerReais(contado.Text);
            if (valor == null) return;
            ContadoCentavos = valor.Value;
            DialogResult = DialogResult.OK;
        }
    }
}
