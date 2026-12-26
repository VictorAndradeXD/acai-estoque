using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;

namespace AcaiEstoque.Telas
{
    internal sealed class PaginaBackup : Pagina
    {
        readonly Servico servico;
        readonly EstadoNuvem nuvem;
        ConfigPublica? config;
        bool editando, ocupado;

        readonly Aviso aviso = new Aviso();

        // Nuvem
        readonly Button alterar = Ui.Botao("Alterar");
        readonly Button enviarAgora = Ui.Botao("Enviar agora", primario: true);
        readonly TableLayoutPanel naoConfigurado;
        readonly Button configurar = Ui.Botao("Configurar", primario: true);
        readonly TableLayoutPanel situacao;
        readonly Label ultimoEnvio = Ui.Rotulo("");
        readonly Label rotuloFalha = Ui.Rotulo("Última tentativa", Ui.Negrito, Ui.TextoSuave);
        readonly Label ultimaFalha = Ui.Rotulo("", cor: Ui.Amarelo, larguraMaxima: 700);
        readonly Label rotuloProximo = Ui.Rotulo("Próximo envio", Ui.Negrito, Ui.TextoSuave);
        readonly Label proximo = Ui.Rotulo("", Ui.Negrito);
        readonly Label destino = Ui.Rotulo("", cor: Ui.TextoSuave);
        readonly TableLayoutPanel formulario;
        readonly TextBox contaId = Ui.CaixaTexto(32);
        readonly TextBox bucket = Ui.CaixaTexto(63);
        readonly TextBox chaveAcesso = Ui.CaixaTexto(200);
        readonly TextBox chaveSecreta = Ui.CaixaTexto(200);
        readonly Label dicaSegredo = Ui.Rotulo("", Ui.Pequena, Ui.TextoSuave);
        readonly Button desativar = Ui.Botao("Desativar envio");
        readonly Button cancelar = Ui.Botao("Cancelar");
        readonly Button salvar = Ui.Botao("Salvar e enviar agora", primario: true);

        // Local
        readonly Button abrirPasta = Ui.Botao("Abrir pasta");
        readonly Button copiaLocal = Ui.Botao("Fazer cópia local agora");
        readonly Label vazio = Ui.Rotulo("Nenhuma cópia ainda.", cor: Ui.TextoSuave);
        readonly Lista lista = new Lista();

        public PaginaBackup(Servico servico, EstadoNuvem nuvem)
        {
            this.servico = servico;
            this.nuvem = nuvem;

            Linha(Ui.TituloPagina("Backup"));
            Linha(aviso);

            naoConfigurado = Ui.Coluna(
                Ui.Rotulo("O backup ainda não vai para fora deste computador. Depois de criar a conta no " +
                          "Cloudflare, configure aqui: o app envia uma cópia a cada 4 horas e, se estiver sem " +
                          "internet, tenta de novo a cada 1 hora até conseguir.", larguraMaxima: 900),
                Ui.Linha(configurar));
            configurar.Margin = Ui.Pad(0, 6, 0, 0);

            situacao = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = Ui.Pad(0),
            };
            situacao.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            situacao.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            void Par(Label rotulo, Label valor)
            {
                rotulo.Margin = Ui.Pad(0, 0, 20, 6);
                valor.Margin = Ui.Pad(0, 0, 0, 6);
                situacao.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                situacao.RowCount = situacao.RowStyles.Count;
                situacao.Controls.Add(rotulo, 0, situacao.RowCount - 1);
                situacao.Controls.Add(valor, 1, situacao.RowCount - 1);
            }
            Par(Ui.Rotulo("Último envio", Ui.Negrito, Ui.TextoSuave), ultimoEnvio);
            Par(rotuloFalha, ultimaFalha);
            Par(rotuloProximo, proximo);
            Par(Ui.Rotulo("Destino", Ui.Negrito, Ui.TextoSuave), destino);

            chaveSecreta.UseSystemPasswordChar = true;
            formulario = Ui.Coluna(
                Ui.Rotulo("No painel do Cloudflare: crie um bucket em R2 e, em R2 → Manage API tokens, um token " +
                          "com permissão \"Object Read & Write\" só para esse bucket. A tela do token mostra as duas chaves.",
                          Ui.Pequena, Ui.TextoSuave, 900),
                Ui.Grade(
                    Ui.ComRotulo("ID da conta (Account ID, 32 caracteres)", contaId),
                    Ui.ComRotulo("Nome do bucket", bucket),
                    Ui.ComRotulo("Access Key ID", chaveAcesso),
                    Ui.Coluna(Ui.ComRotulo("Secret Access Key", chaveSecreta), dicaSegredo)),
                Ui.Cabecalho(desativar, cancelar, salvar));
            desativar.ForeColor = Ui.Vermelho;
            desativar.FlatAppearance.BorderColor = Ui.VermelhoClaro;
            desativar.Margin = Ui.Pad(0);

            Linha(Ui.Cartao(
                Ui.Cabecalho(Ui.TituloSecao("Nuvem (Cloudflare R2)"), alterar, enviarAgora),
                naoConfigurado, situacao, formulario));

            Linha(Ui.Cabecalho(Ui.TituloSecao("Cópias neste computador"), abrirPasta, copiaLocal));
            Linha(Ui.Rotulo($"Ficam as {Servico.BackupsLocais} mais recentes. Cada envio para a nuvem também gera uma. " +
                            $"Pasta: {servico.PastaBackups}", Ui.Pequena, Ui.TextoSuave, 1000));
            Linha(vazio);
            lista.DefinirColunas(("Data", 25, false), ("Arquivo", 55, false), ("Tamanho", 20, true));
            Linha(lista, ocupaResto: true);

            configurar.Click += (s, e) => AbrirFormulario();
            alterar.Click += (s, e) => AbrirFormulario();
            cancelar.Click += (s, e) => { editando = false; AtualizarTela(); };
            salvar.Click += async (s, e) => await Salvar();
            desativar.Click += (s, e) => Desativar();
            enviarAgora.Click += async (s, e) =>
                await Executar(() => servico.EnviarAgoraAsync(), "Backup enviado para a nuvem.");
            copiaLocal.Click += async (s, e) =>
                await Executar(() => Task.Run(() => servico.CriarBackupLocal()), "Cópia local criada e verificada.");
            abrirPasta.Click += (s, e) => AbrirPasta();

            var estavaEnviando = false;
            nuvem.Atualizou += () =>
            {
                // Envios automáticos também criam cópias locais: recarrega a lista quando terminam.
                var enviando = nuvem.Situacao?.Enviando == true;
                if (estavaEnviando && !enviando && Visible) CarregarLocais();
                estavaEnviando = enviando;
                if (Visible) AtualizarTela();
            };
        }

        public override void AoMostrar()
        {
            CarregarConfig();
            CarregarLocais();
            AtualizarTela();
        }

        public override void Tique() => AtualizarSituacao();

        void CarregarConfig()
        {
            try
            {
                config = Configuracao.Publica(servico.PastaDados);
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void CarregarLocais()
        {
            try
            {
                var arquivos = Backup.ListarLocais(servico.PastaBackups);
                lista.BeginUpdate();
                lista.Items.Clear();
                foreach (var a in arquivos)
                    lista.Items.Add(new ListViewItem(new[] { DataDoNome(a.Nome), a.Nome, Formato.Bytes(a.TamanhoBytes) }));
                lista.EndUpdate();
                lista.AjustarColunas();
                vazio.Visible = arquivos.Count == 0;
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        /// <summary>acai-20261214-153012-123.db -> 14/12/2026 15:30:12</summary>
        static string DataDoNome(string nome)
        {
            var m = System.Text.RegularExpressions.Regex.Match(nome, @"(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})");
            return m.Success
                ? $"{m.Groups[3]}/{m.Groups[2]}/{m.Groups[1]} {m.Groups[4]}:{m.Groups[5]}:{m.Groups[6]}"
                : nome;
        }

        void AtualizarTela()
        {
            var s = nuvem.Situacao;
            var temConfig = config != null;
            naoConfigurado.Visible = !temConfig && !editando;
            situacao.Visible = temConfig && !editando && s != null;
            formulario.Visible = editando;
            alterar.Visible = enviarAgora.Visible = temConfig && !editando;
            desativar.Visible = temConfig;

            var enviando = s?.Enviando == true;
            alterar.Enabled = !ocupado;
            enviarAgora.Enabled = !ocupado && !enviando;
            enviarAgora.Text = enviando ? "Enviando…" : "Enviar agora";
            configurar.Enabled = desativar.Enabled = cancelar.Enabled = salvar.Enabled = copiaLocal.Enabled = !ocupado;
            salvar.Text = ocupado ? "Testando…" : "Salvar e enviar agora";
            if (config != null) destino.Text = $"bucket {config.Bucket}, pasta backups/";
            AtualizarSituacao();
        }

        /// <summary>Textos que mudam com o relógio (contagem regressiva, "há 5 min").</summary>
        void AtualizarSituacao()
        {
            var s = nuvem.Situacao;
            if (s == null || !situacao.Visible) return;
            var agora = DateTime.UtcNow;

            Definir(ultimoEnvio, s.UltimoSucessoEm is DateTime u
                ? $"{Formato.DataHora(u)} ({Formato.HaQuanto(u, agora)})"
                : "Nenhum ainda");

            var falhou = s.UltimoErro != null && s.UltimaFalhaEm != null;
            rotuloFalha.Visible = ultimaFalha.Visible = falhou;
            if (falhou) Definir(ultimaFalha, $"{Formato.DataHora(s.UltimaFalhaEm!.Value)}: {s.UltimoErro}");

            Definir(rotuloProximo, s.Falhando ? "Nova tentativa" : "Próximo envio");
            proximo.ForeColor = s.Falhando ? Ui.Amarelo : Ui.Texto;
            var restante = nuvem.Restante;
            Definir(proximo, s.Enviando ? "Enviando agora…"
                : restante is TimeSpan r && r > TimeSpan.Zero ? $"em {Formato.Contagem(r)}"
                : "em instantes");
        }

        static void Definir(Label l, string texto)
        {
            if (l.Text != texto) l.Text = texto;
        }

        void AbrirFormulario()
        {
            contaId.Text = config?.ContaId ?? "";
            bucket.Text = config?.Bucket ?? "";
            chaveAcesso.Text = config?.ChaveAcesso ?? "";
            chaveSecreta.Text = "";
            dicaSegredo.Text = config?.ChaveSecretaDefinida == true ? "Deixe vazio para manter a atual." : "";
            dicaSegredo.Visible = dicaSegredo.Text.Length > 0;
            aviso.Limpar();
            editando = true;
            AtualizarTela();
            contaId.Focus();
        }

        async Task Executar(Func<Task> acao, string mensagemOk)
        {
            ocupado = true;
            aviso.Limpar();
            AtualizarTela();
            try
            {
                await acao();
                aviso.Ok(mensagemOk);
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
            finally
            {
                ocupado = false;
                CarregarConfig();
                CarregarLocais();
                nuvem.Atualizar();
                AtualizarTela();
            }
        }

        Task Salvar() => Executar(async () =>
        {
            config = Configuracao.Salvar(servico.PastaDados, new DadosConfig
            {
                ContaId = contaId.Text,
                Bucket = bucket.Text,
                ChaveAcesso = chaveAcesso.Text,
                ChaveSecreta = chaveSecreta.Text,
            });
            editando = false;
            servico.AvisarNuvemMudou();
            await servico.EnviarAgoraAsync();
        }, "Configuração salva e backup enviado para a nuvem.");

        void Desativar()
        {
            var resposta = MessageBox.Show(
                "Parar de enviar backups para a nuvem? As cópias já enviadas continuam no Cloudflare.",
                "Backup na nuvem", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (resposta != DialogResult.Yes) return;
            _ = Executar(() =>
            {
                Configuracao.Remover(servico.PastaDados);
                editando = false;
                servico.AvisarNuvemMudou();
                return Task.CompletedTask;
            }, "Envio para a nuvem desativado.");
        }

        void AbrirPasta()
        {
            try
            {
                System.IO.Directory.CreateDirectory(servico.PastaBackups);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{servico.PastaBackups}\"") { UseShellExecute = true });
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }
    }
}
