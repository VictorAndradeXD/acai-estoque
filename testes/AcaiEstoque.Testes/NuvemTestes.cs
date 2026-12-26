using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class NuvemTestes
    {
        /// <summary>Exemplo "GET Object" da documentação oficial da AWS (Signature Version 4, S3).</summary>
        [Fact]
        public void Assinatura_confere_com_o_exemplo_da_documentacao_da_aws()
        {
            var hashVazio = Assinatura.Sha256Hex(new byte[0]);
            Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", hashVazio);
            var auth = Assinatura.Autorizacao(
                "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "us-east-1",
                "GET", "/test.txt",
                new[]
                {
                    ("host", "examplebucket.s3.amazonaws.com"),
                    ("range", "bytes=0-9"),
                    ("x-amz-content-sha256", hashVazio),
                    ("x-amz-date", "20130524T000000Z"),
                },
                hashVazio, "20130524T000000Z");
            Assert.Equal(
                "AWS4-HMAC-SHA256 Credential=AKIAIOSFODNN7EXAMPLE/20130524/us-east-1/s3/aws4_request, " +
                "SignedHeaders=host;range;x-amz-content-sha256;x-amz-date, " +
                "Signature=f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41",
                auth);
        }

        [Fact]
        public void Codifica_caminho()
        {
            Assert.Equal("/b/backups/acai-1.db.gz", Assinatura.CodificarCaminho("/b/backups/acai-1.db.gz"));
            Assert.Equal("/test%24file.text", Assinatura.CodificarCaminho("/test$file.text"));
            Assert.Equal("/a%20b", Assinatura.CodificarCaminho("/a b"));
        }

        static DadosConfig DadosValidos() => new DadosConfig
        {
            ContaId = " 0123456789ABCDEF0123456789abcdef ",
            Bucket = "acai-backups",
            ChaveAcesso = "chave",
            ChaveSecreta = "segredo",
        };

        [Fact]
        public void Salva_carrega_e_mantem_segredo_quando_vazio()
        {
            using var pasta = new PastaTemporaria();
            Assert.Null(Configuracao.Carregar(pasta.Caminho));

            var publica = Configuracao.Salvar(pasta.Caminho, DadosValidos());
            Assert.True(publica.ChaveSecretaDefinida);
            Assert.Equal("0123456789abcdef0123456789abcdef", publica.ContaId);

            var semSegredo = DadosValidos();
            semSegredo.ChaveSecreta = "";
            semSegredo.Bucket = "outro-bucket";
            Configuracao.Salvar(pasta.Caminho, semSegredo);
            var salvo = Configuracao.Carregar(pasta.Caminho)!;
            Assert.Equal("segredo", salvo.ChaveSecreta);
            Assert.Null(salvo.Endpoint);
            Assert.Equal("outro-bucket", salvo.Bucket);

            Configuracao.Remover(pasta.Caminho);
            Configuracao.Remover(pasta.Caminho); // remover de novo não é erro
            Assert.Null(Configuracao.Carregar(pasta.Caminho));
        }

        [Fact]
        public void Le_o_nuvem_json_da_versao_anterior()
        {
            using var pasta = new PastaTemporaria();
            File.WriteAllText(pasta["nuvem.json"],
                "{\n  \"conta_id\": \"0123456789abcdef0123456789abcdef\",\n  \"bucket\": \"acai\",\n" +
                "  \"chave_acesso\": \"a\",\n  \"chave_secreta\": \"b\"\n}");
            var c = Configuracao.Carregar(pasta.Caminho)!;
            Assert.Equal("acai", c.Bucket);
            Assert.Equal("b", c.ChaveSecreta);
            Assert.Equal("https://0123456789abcdef0123456789abcdef.r2.cloudflarestorage.com", c.UrlBase);
            Assert.Equal("auto", c.Regiao);

            // Ao ler o formato antigo, o arquivo é regravado com a chave cifrada.
            var texto = File.ReadAllText(pasta["nuvem.json"]);
            Assert.DoesNotContain("\"chave_secreta\"", texto);
            Assert.Contains("\"chave_secreta_dpapi\"", texto);
            Assert.Equal("b", Configuracao.Carregar(pasta.Caminho)!.ChaveSecreta);
        }

        [Fact]
        public void Chave_secreta_nunca_fica_aberta_no_arquivo()
        {
            using var pasta = new PastaTemporaria();
            var dados = DadosValidos();
            dados.ChaveSecreta = "SegredoBemReconhecivel123";
            Configuracao.Salvar(pasta.Caminho, dados);

            var texto = File.ReadAllText(pasta["nuvem.json"]);
            Assert.DoesNotContain("SegredoBemReconhecivel123", texto);
            Assert.Equal("SegredoBemReconhecivel123", Configuracao.Carregar(pasta.Caminho)!.ChaveSecreta);
            Assert.DoesNotContain(Directory.GetFiles(pasta.Caminho), f => !f.EndsWith("nuvem.json"));
        }

        [Fact]
        public void Importa_credenciais_do_instalador_cifra_e_apaga_o_arquivo()
        {
            using var pasta = new PastaTemporaria();
            var origem = pasta["provisionar.json"];
            File.WriteAllText(origem,
                "{\"conta_id\":\"0123456789abcdef0123456789abcdef\",\"bucket\":\"acai-loja\"," +
                "\"chave_acesso\":\"a\",\"chave_secreta\":\"SegredoDoInstalador\"}");
            var dados = Path.Combine(pasta.Caminho, "dados");

            Configuracao.Importar(dados, origem);

            Assert.False(File.Exists(origem));
            Assert.DoesNotContain("SegredoDoInstalador", File.ReadAllText(Path.Combine(dados, "nuvem.json")));
            var c = Configuracao.Carregar(dados)!;
            Assert.Equal("acai-loja", c.Bucket);
            Assert.Equal("SegredoDoInstalador", c.ChaveSecreta);

            // Arquivo inválido também é apagado, e nada é salvo.
            var ruim = pasta["ruim.json"];
            File.WriteAllText(ruim, "{\"conta_id\":\"123\",\"bucket\":\"x\",\"chave_acesso\":\"a\",\"chave_secreta\":\"s\"}");
            var outra = Path.Combine(pasta.Caminho, "outra");
            Assert.Throws<ErroValidacao>(() => Configuracao.Importar(outra, ruim));
            Assert.False(File.Exists(ruim));
            Assert.False(Configuracao.Existe(outra));
        }

        [Fact]
        public void Chave_que_nao_decifra_pede_nova_configuracao()
        {
            using var pasta = new PastaTemporaria();
            // Como um nuvem.json copiado de outro PC: o DPAPI deste usuário não decifra.
            File.WriteAllText(pasta["nuvem.json"],
                "{\"conta_id\":\"0123456789abcdef0123456789abcdef\",\"bucket\":\"acai\",\"chave_acesso\":\"a\"," +
                "\"chave_secreta_dpapi\":\"" + Convert.ToBase64String(new byte[64]) + "\"}");
            Assert.True(Configuracao.Existe(pasta.Caminho));
            Assert.Throws<ErroValidacao>(() => Configuracao.Carregar(pasta.Caminho));

            // Sem digitar a chave de novo não dá para salvar; digitando, sobrescreve.
            var semSegredo = DadosValidos();
            semSegredo.ChaveSecreta = "";
            Assert.Throws<ErroValidacao>(() => Configuracao.Salvar(pasta.Caminho, semSegredo));
            Configuracao.Salvar(pasta.Caminho, DadosValidos());
            Assert.Equal("segredo", Configuracao.Carregar(pasta.Caminho)!.ChaveSecreta);
        }

        [Fact]
        public void Valida_config()
        {
            using var pasta = new PastaTemporaria();
            var semSegredo = DadosValidos();
            semSegredo.ChaveSecreta = null;
            Assert.Throws<ErroValidacao>(() => Configuracao.Salvar(pasta.Caminho, semSegredo));

            var contaRuim = DadosValidos();
            contaRuim.ContaId = "123";
            Assert.Throws<ErroValidacao>(() => Configuracao.Salvar(pasta.Caminho, contaRuim));

            foreach (var bucket in new[] { "AB", "Acai", "-acai", "acai_backups" })
            {
                var d = DadosValidos();
                d.Bucket = bucket;
                Assert.Throws<ErroValidacao>(() => Configuracao.Salvar(pasta.Caminho, d));
            }
            Assert.Null(Configuracao.Carregar(pasta.Caminho));
        }

        [Fact]
        public async Task Sem_conexao_vira_falha_de_conexao()
        {
            var config = new ConfigNuvem
            {
                ContaId = new string('0', 32),
                Bucket = "acai",
                ChaveAcesso = "a",
                ChaveSecreta = "b",
                // Porta 9 (discard) em localhost: conexão recusada na hora.
                Endpoint = "http://127.0.0.1:9",
            };
            var falha = await Assert.ThrowsAsync<FalhaEnvio>(() => Envio.EnviarAsync(config, "backups/x.db.gz", new byte[] { 1, 2 }));
            Assert.Equal(FalhaEnvio.MensagemSemConexao, falha.Message);
        }

        [Fact]
        public void Compacta_e_nomeia()
        {
            using var pasta = new PastaTemporaria();
            var arquivo = pasta["acai-20261214-153012-123.db"];
            File.WriteAllBytes(arquivo, Enumerable.Repeat((byte)7, 10_000).ToArray());
            var gz = Envio.Compactar(arquivo);
            Assert.True(gz.Length < 200);
            using var volta = new MemoryStream();
            using (var d = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress)) d.CopyTo(volta);
            Assert.Equal(Enumerable.Repeat((byte)7, 10_000), volta.ToArray());
            Assert.Equal("backups/acai-20261214-153012-123.db.gz", Envio.NomeObjeto(arquivo));
        }

        static DateTime Hora(int h) => new DateTime(2026, 12, 14, 8, 0, 0, DateTimeKind.Utc).AddHours(h);

        [Fact]
        public void Calcula_a_proxima_tentativa()
        {
            Assert.Equal(Hora(0), HistoricoEnvios.ProximaTentativa(null, null, Hora(0)));            // nunca tentou: agora
            Assert.Equal(Hora(4), HistoricoEnvios.ProximaTentativa(Hora(0), null, Hora(1)));         // deu certo: +4 h
            Assert.Equal(Hora(6), HistoricoEnvios.ProximaTentativa(Hora(0), Hora(5), Hora(5)));      // falhou depois: +1 h
            Assert.Equal(Hora(3), HistoricoEnvios.ProximaTentativa(null, Hora(2), Hora(2)));         // nunca deu certo
            Assert.Equal(Hora(9), HistoricoEnvios.ProximaTentativa(Hora(5), Hora(2), Hora(5)));      // falha antiga
        }

        [Fact]
        public void Sem_internet_tenta_de_hora_em_hora_ate_conseguir()
        {
            using var c = Banco.AbrirEmMemoria();

            var s = HistoricoEnvios.Consultar(c, true, Hora(0));
            Assert.True(HistoricoEnvios.EstaNaHora(s, Hora(0)), "primeira vez: tenta já");

            HistoricoEnvios.Registrar(c, Hora(0), null, null, FalhaEnvio.MensagemSemConexao);
            s = HistoricoEnvios.Consultar(c, true, Hora(0));
            Assert.Equal(Hora(1), s.ProximaTentativaEm);
            Assert.NotNull(s.UltimoErro);
            Assert.False(HistoricoEnvios.EstaNaHora(s, Hora(0).AddMinutes(59)));
            Assert.True(HistoricoEnvios.EstaNaHora(s, Hora(1)));

            HistoricoEnvios.Registrar(c, Hora(1), null, null, FalhaEnvio.MensagemSemConexao);
            s = HistoricoEnvios.Consultar(c, true, Hora(1));
            Assert.Equal(Hora(2), s.ProximaTentativaEm);

            HistoricoEnvios.Registrar(c, Hora(2), "backups/a.db.gz", 1234, null);
            s = HistoricoEnvios.Consultar(c, true, Hora(2));
            Assert.Null(s.UltimoErro);
            Assert.Equal("backups/a.db.gz", s.UltimoObjeto);
            Assert.Equal(Hora(6), s.ProximaTentativaEm);
        }

        [Fact]
        public void Le_datas_gravadas_pela_versao_anterior()
        {
            Assert.Equal(Hora(1), HistoricoEnvios.Ler("2026-12-14T09:00:00.000Z"));
            Assert.Equal("2026-12-14T09:00:00.000Z", HistoricoEnvios.Formatar(Hora(1)));
        }

        [Fact]
        public void Sem_configuracao_nao_agenda()
        {
            using var c = Banco.AbrirEmMemoria();
            var s = HistoricoEnvios.Consultar(c, false, Hora(0));
            Assert.Null(s.ProximaTentativaEm);
            Assert.False(HistoricoEnvios.EstaNaHora(s, Hora(100)));
        }

        [Fact]
        public void Poda_o_historico()
        {
            using var c = Banco.AbrirEmMemoria();
            for (var i = 0; i < HistoricoEnvios.HistoricoMaximo + 20; i++)
                HistoricoEnvios.Registrar(c, Hora(i), null, null, "x");
            Assert.Equal((long)HistoricoEnvios.HistoricoMaximo, Sql.Escalar(c, "SELECT count(*) FROM envios_nuvem"));
        }
    }
}
