using System;
using AcaiEstoque.Nucleo;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class FormatoTestes
    {
        [Theory]
        [InlineData("12,50", 1250L)]
        [InlineData("R$ 1.234,5", 123450L)]
        [InlineData("12.5", 1250L)]
        [InlineData("59,90", 5990L)]
        [InlineData("0", 0L)]
        [InlineData("", null)]
        [InlineData("abc", null)]
        [InlineData("1,234", null)]
        [InlineData("-5", null)]
        public void Le_reais(string texto, long? centavos) => Assert.Equal(centavos, Formato.LerReais(texto));

        [Theory]
        [InlineData("0,385", TipoVenda.Peso, 385L)]
        [InlineData("10", TipoVenda.Peso, 10000L)]
        [InlineData("2,5 kg", TipoVenda.Peso, 2500L)]
        [InlineData("1.234,5", TipoVenda.Peso, 1234500L)]
        [InlineData("50", TipoVenda.Unidade, 50L)]
        [InlineData("2,5", TipoVenda.Unidade, null)]
        [InlineData("0,0001", TipoVenda.Peso, null)]
        public void Le_quantidade(string texto, TipoVenda venda, long? quantidade) =>
            Assert.Equal(quantidade, Formato.LerQuantidade(texto, venda));

        [Fact]
        public void Formata_para_a_tela()
        {
            Assert.Equal("12,50", Formato.CentavosParaCampo(1250));
            Assert.Equal("1.234,500 kg", Formato.Quantidade(1234500, TipoVenda.Peso));
            Assert.Equal("0,385 kg", Formato.Quantidade(385, TipoVenda.Peso));
            Assert.Equal("1.200 un", Formato.Quantidade(1200, TipoVenda.Unidade));
            Assert.Equal("0,385", Formato.QuantidadeParaCampo(385, TipoVenda.Peso));
            Assert.Contains("59,90", Formato.Reais(5990));
            Assert.Equal("3:59:12", Formato.Contagem(TimeSpan.FromSeconds(3 * 3600 + 59 * 60 + 12)));
            Assert.Equal("0:05", Formato.Contagem(TimeSpan.FromSeconds(4.2)));
            Assert.Equal("1,5 KB", Formato.Bytes(1536));
            var agora = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal("agora há pouco", Formato.HaQuanto(agora.AddSeconds(-30), agora));
            Assert.Equal("há 5 min", Formato.HaQuanto(agora.AddMinutes(-5), agora));
            Assert.Equal("há 1 dia", Formato.HaQuanto(agora.AddHours(-30), agora));
        }
    }
}
