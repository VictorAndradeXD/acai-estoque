using System;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo.Nuvem
{
    public sealed class Situacao
    {
        public bool Configurado { get; set; }
        /// <summary>Preenchido pelo app: um envio está acontecendo agora.</summary>
        public bool Enviando { get; set; }
        public DateTime? UltimoSucessoEm { get; set; }
        public string? UltimoObjeto { get; set; }
        /// <summary>Só quando a última tentativa falhou (depois do último sucesso).</summary>
        public DateTime? UltimaFalhaEm { get; set; }
        public string? UltimoErro { get; set; }
        /// <summary>Nulo quando não está configurado. UTC.</summary>
        public DateTime? ProximaTentativaEm { get; set; }

        /// <summary>A última tentativa falhou e ainda não houve sucesso depois dela.</summary>
        public bool Falhando => UltimoErro != null;
    }

    /// <summary>Histórico de envios e a agenda: quando tentar o próximo. Sobrevive a reinícios.</summary>
    public static class HistoricoEnvios
    {
        /// <summary>Com tudo em dia, um backup novo a cada tantas horas (enquanto o app estiver aberto).</summary>
        public const int IntervaloHoras = 4;
        /// <summary>Depois de uma falha (sem internet, por exemplo), tenta de novo em tantas horas.</summary>
        public const int NovaTentativaHoras = 1;
        internal const int HistoricoMaximo = 500;

        /// <summary>UTC, formato fixo AAAA-MM-DDTHH:MM:SS.mmmZ (ordem alfabética = cronológica).</summary>
        public static string Formatar(DateTime utc) =>
            utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        public static DateTime? Ler(string? texto) =>
            texto != null && DateTime.TryParse(texto, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
                ? d : (DateTime?)null;

        /// <summary>Quando deve acontecer a próxima tentativa.</summary>
        public static DateTime ProximaTentativa(DateTime? ultimoSucesso, DateTime? ultimaFalha, DateTime agora)
        {
            if (ultimaFalha is DateTime f && (ultimoSucesso is null || f > ultimoSucesso))
                return f.AddHours(NovaTentativaHoras);
            if (ultimoSucesso is DateTime s)
                return s.AddHours(IntervaloHoras);
            return agora;
        }

        /// <summary>Registra uma tentativa: objeto e tamanho se enviou, erro se falhou.</summary>
        public static void Registrar(SqliteConnection c, DateTime quando, string? objeto, long? tamanho, string? erro)
        {
            Sql.Executar(c, @"
                INSERT INTO envios_nuvem (tentado_em, sucesso, objeto, tamanho_bytes, erro)
                VALUES ($quando, $sucesso, $objeto, $tamanho, $erro)",
                ("$quando", Formatar(quando)), ("$sucesso", erro == null), ("$objeto", objeto),
                ("$tamanho", tamanho), ("$erro", erro));
            Sql.Executar(c, @"
                DELETE FROM envios_nuvem WHERE id <= (
                    SELECT id FROM envios_nuvem ORDER BY id DESC LIMIT 1 OFFSET $max)",
                ("$max", HistoricoMaximo));
        }

        public static Situacao Consultar(SqliteConnection c, bool configurado, DateTime agora)
        {
            var sucesso = Sql.Listar(c, @"
                SELECT tentado_em, objeto FROM envios_nuvem WHERE sucesso = 1
                ORDER BY tentado_em DESC LIMIT 1",
                r => (Quando: Ler(r.GetString(0)), Objeto: Sql.TextoOuNulo(r, 1))).FirstOrDefault();
            var falha = Sql.Listar(c, @"
                SELECT tentado_em, erro FROM envios_nuvem WHERE sucesso = 0
                ORDER BY tentado_em DESC LIMIT 1",
                r => (Quando: Ler(r.GetString(0)), Erro: Sql.TextoOuNulo(r, 1))).FirstOrDefault();

            // Falha antiga, já superada por um sucesso, não interessa.
            if (falha.Quando is DateTime f && sucesso.Quando is DateTime s && f <= s)
                falha = default;

            return new Situacao
            {
                Configurado = configurado,
                UltimoSucessoEm = sucesso.Quando,
                UltimoObjeto = sucesso.Objeto,
                UltimaFalhaEm = falha.Quando,
                UltimoErro = falha.Erro,
                ProximaTentativaEm = configurado ? ProximaTentativa(sucesso.Quando, falha.Quando, agora) : (DateTime?)null,
            };
        }

        /// <summary>Já passou da hora de tentar?</summary>
        public static bool EstaNaHora(Situacao s, DateTime agora) =>
            s.ProximaTentativaEm is DateTime proxima && proxima <= agora;
    }
}
