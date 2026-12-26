using System;
using System.Globalization;
using System.Text.RegularExpressions;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque
{
    /// <summary>Conversões entre o que a tela mostra/recebe e o que o banco guarda (centavos, gramas).</summary>
    public static class Formato
    {
        public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static string Reais(long centavos) => (centavos / 100m).ToString("C2", PtBr);

        /// <summary>Lê "12,50", "R$ 1.234,5" ou "12.5" e devolve centavos; null se inválido.</summary>
        public static long? LerReais(string? texto)
        {
            var t = Regex.Replace(texto ?? "", @"R\$|\s", "");
            if (t.Length == 0) return null;
            // Com vírgula, o ponto é separador de milhar (padrão brasileiro).
            if (t.Contains(",")) t = t.Replace(".", "").Replace(",", ".");
            if (!Regex.IsMatch(t, @"^\d+(\.\d{0,2})?$")) return null;
            return (long)Math.Round(decimal.Parse(t, CultureInfo.InvariantCulture) * 100m);
        }

        /// <summary>Centavos para o texto de um campo de edição: 1250 -> "12,50".</summary>
        public static string CentavosParaCampo(long centavos) => (centavos / 100m).ToString("0.00", PtBr);

        /// <summary>Quantidade interna (gramas ou unidades) para exibição.</summary>
        public static string Quantidade(long quantidade, TipoVenda venda) =>
            venda == TipoVenda.Peso
                ? (quantidade / 1000m).ToString("#,##0.000", PtBr) + " kg"
                : quantidade.ToString("#,##0", PtBr) + " un";

        /// <summary>Peso digitado em kg ("0,385") vira gramas; unidade vira inteiro. null se inválido.</summary>
        public static long? LerQuantidade(string? texto, TipoVenda venda)
        {
            var t = Regex.Replace(texto ?? "", @"\s|kg|un", "", RegexOptions.IgnoreCase);
            if (t.Length == 0) return null;
            if (venda == TipoVenda.Unidade)
                return Regex.IsMatch(t, @"^\d{1,15}$") ? long.Parse(t, CultureInfo.InvariantCulture) : (long?)null;
            if (t.Contains(",")) t = t.Replace(".", "").Replace(",", ".");
            if (!Regex.IsMatch(t, @"^\d{1,12}(\.\d{0,3})?$")) return null;
            return (long)Math.Round(decimal.Parse(t, CultureInfo.InvariantCulture) * 1000m);
        }

        /// <summary>Quantidade interna para o texto de um campo de edição.</summary>
        public static string QuantidadeParaCampo(long quantidade, TipoVenda venda) =>
            venda == TipoVenda.Peso ? (quantidade / 1000m).ToString("0.000", PtBr) : quantidade.ToString(CultureInfo.InvariantCulture);

        /// <summary>Data UTC do banco para o horário local, ex.: "14/12/2026 15:30".</summary>
        public static string DataHora(DateTime utc) =>
            DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", PtBr);

        public static string DataHora(string isoUtc)
        {
            var d = Nucleo.Nuvem.HistoricoEnvios.Ler(isoUtc);
            return d == null ? isoUtc : DataHora(d.Value);
        }

        public static string Bytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return (bytes / 1024d).ToString("#,##0.#", PtBr) + " KB";
            return (bytes / 1024d / 1024d).ToString("#,##0.#", PtBr) + " MB";
        }

        /// <summary>Contagem regressiva: 3:59:12 ou 59:12.</summary>
        public static string Contagem(TimeSpan restante)
        {
            var total = Math.Max(0, (long)Math.Ceiling(restante.TotalSeconds));
            var h = total / 3600;
            var m = total % 3600 / 60;
            var s = total % 60;
            return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
        }

        /// <summary>"agora há pouco", "há 5 min", "há 3 h", "há 2 dias".</summary>
        public static string HaQuanto(DateTime utc, DateTime agoraUtc)
        {
            var minutos = (long)Math.Floor((agoraUtc - utc).TotalMinutes);
            if (minutos < 1) return "agora há pouco";
            if (minutos < 60) return $"há {minutos} min";
            var horas = minutos / 60;
            if (horas < 24) return $"há {horas} h";
            var dias = horas / 24;
            return $"há {dias} {(dias == 1 ? "dia" : "dias")}";
        }
    }
}
