using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Por que o envio falhou. Toda falha agenda nova tentativa.</summary>
    public sealed class FalhaEnvio : Exception
    {
        public const string MensagemSemConexao = "Sem conexão com a internet ou com o Cloudflare.";

        public int? CodigoHttp { get; }

        FalhaEnvio(string mensagem, int? codigo, Exception? causa) : base(mensagem, causa) => CodigoHttp = codigo;

        public static FalhaEnvio SemConexao(Exception causa) => new FalhaEnvio(MensagemSemConexao, null, causa);

        public static FalhaEnvio Http(int codigo) => new FalhaEnvio(codigo switch
        {
            401 or 403 => "O Cloudflare recusou as credenciais. Confira as chaves de acesso.",
            404 => "Bucket não encontrado no Cloudflare. Confira o nome.",
            _ => $"O Cloudflare respondeu com erro (HTTP {codigo}).",
        }, codigo, null);
    }
}

namespace AcaiEstoque.Nucleo.Nuvem
{
    /// <summary>Envio do backup para o Cloudflare R2, pela API compatível com S3.</summary>
    public static class Envio
    {
        static readonly HttpClient Cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };

        /// <summary>Envia dados como objeto (ex.: backups/acai-...db.gz) para o bucket.</summary>
        public static async Task EnviarAsync(ConfigNuvem config, string objeto, byte[] dados)
        {
            var baseUrl = config.UrlBase;
            var separador = baseUrl.IndexOf("://", StringComparison.Ordinal);
            var host = separador >= 0 ? baseUrl.Substring(separador + 3) : baseUrl;
            var caminho = Assinatura.CodificarCaminho($"/{config.Bucket}/{objeto}");

            var dataHora = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            var hash = Assinatura.Sha256Hex(dados);
            var auth = Assinatura.Autorizacao(
                config.ChaveAcesso, config.ChaveSecreta, config.Regiao, "PUT", caminho,
                new[] { ("host", host), ("x-amz-content-sha256", hash), ("x-amz-date", dataHora) },
                hash, dataHora);

            using var pedido = new HttpRequestMessage(HttpMethod.Put, baseUrl + caminho);
            pedido.Headers.TryAddWithoutValidation("Authorization", auth);
            pedido.Headers.TryAddWithoutValidation("x-amz-date", dataHora);
            pedido.Headers.TryAddWithoutValidation("x-amz-content-sha256", hash);
            pedido.Headers.ExpectContinue = false;
            pedido.Content = new ByteArrayContent(dados);
            pedido.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");

            HttpResponseMessage resposta;
            try
            {
                resposta = await Cliente.SendAsync(pedido).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
            {
                throw FalhaEnvio.SemConexao(e);
            }
            using (resposta)
            {
                if (!resposta.IsSuccessStatusCode) throw FalhaEnvio.Http((int)resposta.StatusCode);
            }
        }

        /// <summary>Lê um arquivo de backup e devolve compactado com gzip.</summary>
        public static byte[] Compactar(string caminho)
        {
            using var saida = new MemoryStream();
            using (var entrada = File.OpenRead(caminho))
            using (var gz = new GZipStream(saida, CompressionLevel.Optimal, leaveOpen: true))
            {
                entrada.CopyTo(gz);
            }
            return saida.ToArray();
        }

        /// <summary>Nome do objeto no bucket para um backup local: backups/&lt;arquivo&gt;.gz.</summary>
        public static string NomeObjeto(string arquivoLocal)
        {
            var nome = Path.GetFileName(arquivoLocal);
            return $"backups/{(string.IsNullOrEmpty(nome) ? "acai.db" : nome)}.gz";
        }
    }
}
