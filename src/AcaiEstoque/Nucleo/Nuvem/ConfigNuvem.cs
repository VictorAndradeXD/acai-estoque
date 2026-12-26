using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace AcaiEstoque.Nucleo.Nuvem
{
    /// <summary>
    /// Credenciais do Cloudflare R2, já decifradas (só em memória). No disco ficam em nuvem.json,
    /// na pasta de dados e FORA do banco (assim não vão parar dentro dos próprios backups), com a
    /// chave secreta cifrada pelo Windows (veja <see cref="Configuracao"/>).
    /// </summary>
    public sealed class ConfigNuvem
    {
        /// <summary>ID da conta Cloudflare (32 caracteres hexadecimais).</summary>
        public string ContaId { get; set; } = "";
        public string Bucket { get; set; } = "";
        /// <summary>Access Key ID do token R2.</summary>
        public string ChaveAcesso { get; set; } = "";
        /// <summary>Secret Access Key do token R2.</summary>
        public string ChaveSecreta { get; set; } = "";
        /// <summary>Outro serviço S3 no lugar do R2 (testes com MinIO). Nulo = R2 da conta.</summary>
        public string? Endpoint { get; set; }

        internal string UrlBase =>
            (string.IsNullOrEmpty(Endpoint) ? $"https://{ContaId}.r2.cloudflarestorage.com" : Endpoint!).TrimEnd('/');

        /// <summary>O R2 usa "auto"; serviços S3 genéricos aceitam "us-east-1".</summary>
        internal string Regiao => string.IsNullOrEmpty(Endpoint) ? "auto" : "us-east-1";
    }

    /// <summary>O que a tela vê: nunca a chave secreta.</summary>
    public sealed class ConfigPublica
    {
        public string ContaId { get; set; } = "";
        public string Bucket { get; set; } = "";
        public string ChaveAcesso { get; set; } = "";
        public bool ChaveSecretaDefinida { get; set; }

        internal static ConfigPublica De(ConfigNuvem c) => new ConfigPublica
        {
            ContaId = c.ContaId,
            Bucket = c.Bucket,
            ChaveAcesso = c.ChaveAcesso,
            ChaveSecretaDefinida = c.ChaveSecreta.Length > 0,
        };
    }

    /// <summary>Formulário. Chave secreta vazia mantém a que já estava salva.</summary>
    public sealed class DadosConfig
    {
        public string ContaId { get; set; } = "";
        public string Bucket { get; set; } = "";
        public string ChaveAcesso { get; set; } = "";
        public string? ChaveSecreta { get; set; }
    }

    /// <summary>Formato do nuvem.json no disco.</summary>
    [DataContract]
    sealed class ArquivoNuvem
    {
        [DataMember(Name = "conta_id", Order = 1)] public string ContaId { get; set; } = "";
        [DataMember(Name = "bucket", Order = 2)] public string Bucket { get; set; } = "";
        [DataMember(Name = "chave_acesso", Order = 3)] public string ChaveAcesso { get; set; } = "";
        /// <summary>Versões até 0.5.0: chave secreta em texto puro. Só é lida, e o arquivo é regravado cifrado.</summary>
        [DataMember(Name = "chave_secreta", Order = 4, EmitDefaultValue = false)] public string? ChaveSecretaAberta { get; set; }
        /// <summary>Chave secreta cifrada com DPAPI (usuário atual do Windows), em base64.</summary>
        [DataMember(Name = "chave_secreta_dpapi", Order = 5, EmitDefaultValue = false)] public string? ChaveSecretaCifrada { get; set; }
        [DataMember(Name = "endpoint", Order = 6, EmitDefaultValue = false)] public string? Endpoint { get; set; }
    }

    /// <summary>
    /// Lê e grava o nuvem.json. A chave secreta é cifrada com o DPAPI do Windows no escopo do usuário:
    /// só o mesmo usuário do Windows, no mesmo computador, consegue decifrá-la. Um nuvem.json copiado
    /// (pendrive, outro PC, backup do disco, outra conta do Windows) não revela a chave.
    /// Limite: um programa malicioso rodando como esse mesmo usuário consegue decifrar, como o próprio
    /// app faz. Por isso o token deve ter permissão só no bucket da loja (veja o README).
    /// </summary>
    public static class Configuracao
    {
        const string Arquivo = "nuvem.json";
        static readonly DataContractJsonSerializer Serializador = new DataContractJsonSerializer(typeof(ArquivoNuvem));

        /// <summary>Entropia extra do DPAPI: outro programa que chame o DPAPI sem ela não decifra.</summary>
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("dev.victorandrade.acaiestoque/nuvem/v1");

        public static ConfigNuvem? Carregar(string pasta)
        {
            var caminho = Path.Combine(pasta, Arquivo);
            if (!File.Exists(caminho)) return null;
            ArquivoNuvem a;
            try
            {
                using var s = File.OpenRead(caminho);
                a = (ArquivoNuvem)Serializador.ReadObject(s);
            }
            catch (SerializationException e)
            {
                throw new ErroValidacao($"O arquivo {Arquivo} está inválido: {e.Message}");
            }

            var config = new ConfigNuvem
            {
                ContaId = a.ContaId ?? "",
                Bucket = a.Bucket ?? "",
                ChaveAcesso = a.ChaveAcesso ?? "",
                Endpoint = a.Endpoint,
            };

            if (!string.IsNullOrEmpty(a.ChaveSecretaCifrada))
            {
                config.ChaveSecreta = Decifrar(a.ChaveSecretaCifrada!);
            }
            else
            {
                // Arquivo antigo, com a chave em texto puro: regrava já cifrado.
                config.ChaveSecreta = a.ChaveSecretaAberta ?? "";
                if (config.ChaveSecreta.Length > 0) Gravar(pasta, config);
            }
            return config;
        }

        public static bool Existe(string pasta) => File.Exists(Path.Combine(pasta, Arquivo));

        public static ConfigPublica? Publica(string pasta)
        {
            var c = Carregar(pasta);
            return c == null ? null : ConfigPublica.De(c);
        }

        public static ConfigPublica Salvar(string pasta, DadosConfig dados)
        {
            ConfigNuvem? atual;
            try
            {
                atual = Carregar(pasta);
            }
            catch (ErroValidacao) when (!string.IsNullOrWhiteSpace(dados.ChaveSecreta))
            {
                // Arquivo ilegível (ex.: veio de outro PC), mas a chave foi digitada de novo: sobrescreve.
                atual = null;
            }
            var segredo = dados.ChaveSecreta?.Trim();
            if (string.IsNullOrEmpty(segredo))
                segredo = atual?.ChaveSecreta ?? throw new ErroValidacao("Informe a Secret Access Key.");

            var config = new ConfigNuvem
            {
                ContaId = (dados.ContaId ?? "").Trim().ToLowerInvariant(),
                Bucket = (dados.Bucket ?? "").Trim(),
                ChaveAcesso = (dados.ChaveAcesso ?? "").Trim(),
                ChaveSecreta = segredo!,
                // Pelo formulário o destino é sempre o R2 da conta; outro endpoint só editando o arquivo.
                Endpoint = null,
            };
            Validar(config);
            Gravar(pasta, config);
            return ConfigPublica.De(config);
        }

        /// <summary>
        /// Usado pelo instalador de uma loja: lê um arquivo no formato do nuvem.json com a chave aberta
        /// (chave_secreta), salva cifrado na pasta de dados e APAGA o arquivo, mesmo se for inválido.
        /// Roda no PC da loja, como o usuário da loja: o DPAPI cifra para esse usuário.
        /// </summary>
        public static ConfigPublica Importar(string pasta, string arquivo)
        {
            try
            {
                ArquivoNuvem a;
                try
                {
                    using var s = File.OpenRead(arquivo);
                    a = (ArquivoNuvem)Serializador.ReadObject(s);
                }
                catch (SerializationException e)
                {
                    throw new ErroValidacao($"Arquivo de credenciais inválido: {e.Message}");
                }
                if (string.IsNullOrWhiteSpace(a.ChaveSecretaAberta))
                    throw new ErroValidacao("O arquivo de credenciais não tem a chave_secreta.");
                return Salvar(pasta, new DadosConfig
                {
                    ContaId = a.ContaId ?? "",
                    Bucket = a.Bucket ?? "",
                    ChaveAcesso = a.ChaveAcesso ?? "",
                    ChaveSecreta = a.ChaveSecretaAberta,
                });
            }
            finally
            {
                if (File.Exists(arquivo)) File.Delete(arquivo);
            }
        }

        public static void Remover(string pasta)
        {
            var caminho = Path.Combine(pasta, Arquivo);
            if (File.Exists(caminho)) File.Delete(caminho);
        }

        static void Gravar(string pasta, ConfigNuvem config)
        {
            var arquivo = new ArquivoNuvem
            {
                ContaId = config.ContaId,
                Bucket = config.Bucket,
                ChaveAcesso = config.ChaveAcesso,
                ChaveSecretaCifrada = Cifrar(config.ChaveSecreta),
                Endpoint = string.IsNullOrEmpty(config.Endpoint) ? null : config.Endpoint,
            };

            Directory.CreateDirectory(pasta);
            var destino = Path.Combine(pasta, Arquivo);
            var temporario = destino + ".parcial";
            using (var s = File.Create(temporario))
            using (var escritor = JsonReaderWriterFactory.CreateJsonWriter(s, Encoding.UTF8, true, true, "  "))
            {
                Serializador.WriteObject(escritor, arquivo);
            }
            // File.Replace sem cópia de segurança: não sobra nenhum arquivo com a versão antiga (aberta).
            if (File.Exists(destino)) File.Replace(temporario, destino, null);
            else File.Move(temporario, destino);
        }

        internal static string Cifrar(string segredo)
        {
            var aberto = Encoding.UTF8.GetBytes(segredo);
            try
            {
                return Convert.ToBase64String(ProtectedData.Protect(aberto, Entropia, DataProtectionScope.CurrentUser));
            }
            finally
            {
                Array.Clear(aberto, 0, aberto.Length);
            }
        }

        internal static string Decifrar(string cifrado)
        {
            try
            {
                var aberto = ProtectedData.Unprotect(Convert.FromBase64String(cifrado), Entropia, DataProtectionScope.CurrentUser);
                try
                {
                    return Encoding.UTF8.GetString(aberto);
                }
                finally
                {
                    Array.Clear(aberto, 0, aberto.Length);
                }
            }
            catch (Exception e) when (e is CryptographicException || e is FormatException)
            {
                throw new ErroValidacao(
                    "Não foi possível ler a chave do Cloudflare salva neste computador (o arquivo pode ter vindo " +
                    "de outro PC ou de outro usuário do Windows). Configure o backup na nuvem de novo.");
            }
        }

        static bool Hex(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

        internal static void Validar(ConfigNuvem c)
        {
            if (c.ContaId.Length != 32 || !c.ContaId.All(Hex))
                throw new ErroValidacao("O ID da conta Cloudflare tem 32 caracteres (letras de a-f e números).");

            var b = c.Bucket;
            var bucketOk = b.Length >= 3 && b.Length <= 63
                && b.All(x => (x >= 'a' && x <= 'z') || (x >= '0' && x <= '9') || x == '-')
                && b[0] != '-' && b[b.Length - 1] != '-';
            if (!bucketOk)
                throw new ErroValidacao("Nome de bucket inválido: de 3 a 63 caracteres, só letras minúsculas, números e hífen.");

            if (c.ChaveAcesso.Length == 0 || c.ChaveAcesso.Any(char.IsWhiteSpace))
                throw new ErroValidacao("Informe a Access Key ID (sem espaços).");
            if (c.ChaveSecreta.Any(char.IsWhiteSpace))
                throw new ErroValidacao("A Secret Access Key não pode ter espaços.");
        }
    }
}
