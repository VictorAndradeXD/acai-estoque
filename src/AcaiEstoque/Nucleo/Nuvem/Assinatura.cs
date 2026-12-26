using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AcaiEstoque.Nucleo.Nuvem
{
    /// <summary>
    /// Assinatura AWS Signature Version 4, a autenticação da API S3 (que o R2 implementa).
    /// Feita à mão para não trazer o SDK da AWS inteiro por causa de um único PUT.
    /// </summary>
    internal static class Assinatura
    {
        public static string Sha256Hex(byte[] dados)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(dados));
        }

        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        static byte[] Hmac(byte[] chave, string dados)
        {
            using var h = new HMACSHA256(chave);
            return h.ComputeHash(Encoding.UTF8.GetBytes(dados));
        }

        /// <summary>Codifica um caminho como o S3 espera: tudo fora de A-Z a-z 0-9 - _ . ~ / vira %XX.</summary>
        public static string CodificarCaminho(string caminho)
        {
            var sb = new StringBuilder(caminho.Length);
            foreach (var b in Encoding.UTF8.GetBytes(caminho))
            {
                var ch = (char)b;
                if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')
                    || ch == '-' || ch == '_' || ch == '.' || ch == '~' || ch == '/')
                    sb.Append(ch);
                else
                    sb.Append('%').Append(b.ToString("X2"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Monta o cabeçalho Authorization. cabecalhos: nome em minúsculas e valor, incluindo host,
        /// x-amz-date e x-amz-content-sha256. dataHora no formato AAAAMMDDTHHMMSSZ.
        /// </summary>
        public static string Autorizacao(
            string chaveAcesso, string chaveSecreta, string regiao,
            string metodo, string caminhoCodificado, (string Nome, string Valor)[] cabecalhos,
            string hashCorpo, string dataHora)
        {
            var ordenados = cabecalhos.OrderBy(c => c.Nome, StringComparer.Ordinal).ToArray();
            var canonicos = string.Concat(ordenados.Select(c => $"{c.Nome}:{c.Valor.Trim()}\n"));
            var assinados = string.Join(";", ordenados.Select(c => c.Nome));

            var requisicaoCanonica = $"{metodo}\n{caminhoCodificado}\n\n{canonicos}\n{assinados}\n{hashCorpo}";

            var data = dataHora.Substring(0, 8);
            var escopo = $"{data}/{regiao}/s3/aws4_request";
            var textoAAssinar =
                $"AWS4-HMAC-SHA256\n{dataHora}\n{escopo}\n{Sha256Hex(Encoding.UTF8.GetBytes(requisicaoCanonica))}";

            var kData = Hmac(Encoding.UTF8.GetBytes("AWS4" + chaveSecreta), data);
            var kRegiao = Hmac(kData, regiao);
            var kServico = Hmac(kRegiao, "s3");
            var kAssinatura = Hmac(kServico, "aws4_request");
            var assinatura = Hex(Hmac(kAssinatura, textoAAssinar));

            return $"AWS4-HMAC-SHA256 Credential={chaveAcesso}/{escopo}, SignedHeaders={assinados}, Signature={assinatura}";
        }
    }
}
