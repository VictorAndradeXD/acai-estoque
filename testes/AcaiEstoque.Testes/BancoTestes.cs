using System.Linq;
using AcaiEstoque.Nucleo;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class BancoTestes
    {
        [Fact]
        public void Aplica_todas_as_migracoes()
        {
            using var c = Banco.AbrirEmMemoria();
            Assert.Equal(3, Banco.Migracoes.Length);
            Assert.Equal(Banco.Migracoes.Length, Banco.VersaoSchema(c));
        }

        [Fact]
        public void Reabrir_nao_reaplica_migracoes()
        {
            using var pasta = new PastaTemporaria();
            Banco.Abrir(pasta["teste.db"]).Dispose();
            using var c = Banco.Abrir(pasta["teste.db"]);
            Assert.Equal(Banco.Migracoes.Length, Banco.VersaoSchema(c));
        }

        [Fact]
        public void Decide_quando_copiar_antes_de_migrar()
        {
            Assert.False(Banco.DeveCopiarAntesDeMigrar(0, 3)); // banco novo
            Assert.True(Banco.DeveCopiarAntesDeMigrar(1, 3));  // atualização
            Assert.True(Banco.DeveCopiarAntesDeMigrar(2, 3));
            Assert.False(Banco.DeveCopiarAntesDeMigrar(3, 3)); // já atualizado
        }

        [Fact]
        public void Copia_o_banco_antes_de_migrar_so_quando_ha_migracao_pendente()
        {
            using var pasta = new PastaTemporaria();
            var backups = pasta["backups"];

            // Banco novo: nada a preservar.
            Banco.AbrirComBackupAntesDeMigrar(pasta["novo.db"], backups, 5).Dispose();
            Assert.Empty(Backup.ListarLocais(backups));

            // Simula um banco criado por uma versão anterior do app (sem a última migração).
            using (var antigo = new SqliteConnection($"Data Source={pasta["antigo.db"]};Pooling=False"))
            {
                antigo.Open();
                foreach (var sql in Banco.Migracoes.Take(Banco.Migracoes.Length - 1)) Sql.Executar(antigo, sql);
                Sql.Executar(antigo, $"PRAGMA user_version = {Banco.Migracoes.Length - 1}");
            }
            using (var c = Banco.AbrirComBackupAntesDeMigrar(pasta["antigo.db"], backups, 5))
                Assert.Equal(Banco.Migracoes.Length, Banco.VersaoSchema(c));
            Assert.Single(Backup.ListarLocais(backups));

            // Já atualizado: abrir de novo não cria cópia.
            Banco.AbrirComBackupAntesDeMigrar(pasta["antigo.db"], backups, 5).Dispose();
            Banco.AbrirComBackupAntesDeMigrar(pasta["novo.db"], backups, 5).Dispose();
            Assert.Single(Backup.ListarLocais(backups));
        }

        [Fact]
        public void Recusa_banco_de_versao_mais_nova()
        {
            using var c = Banco.AbrirEmMemoria();
            Sql.Executar(c, "PRAGMA user_version = 999");
            Assert.Throws<ErroValidacao>(() => Banco.Migrar(c));
        }

        [Fact]
        public void Permite_so_um_caixa_aberto()
        {
            using var c = Banco.AbrirEmMemoria();
            Sql.Executar(c, "INSERT INTO caixas DEFAULT VALUES");
            Assert.Throws<SqliteException>(() => Sql.Executar(c, "INSERT INTO caixas DEFAULT VALUES"));
        }

        [Fact]
        public void Backup_cria_copia_integra_e_poda_as_antigas()
        {
            using var pasta = new PastaTemporaria();
            using var c = Banco.Abrir(pasta["principal.db"]);
            Produtos.Salvar(c, ProdutosTestes.AcaiKg());

            var destino = pasta["backups"];
            for (var i = 0; i < 4; i++)
            {
                Backup.CriarLocal(c, destino, 3);
                System.Threading.Thread.Sleep(5);
            }
            var lista = Backup.ListarLocais(destino);
            Assert.Equal(3, lista.Count);
            Assert.True(string.CompareOrdinal(lista[0].Nome, lista[1].Nome) > 0);

            // A cópia abre como banco normal e tem os dados.
            using var copia = Banco.Abrir(lista[0].Caminho);
            Assert.Single(Produtos.Listar(copia, true));
        }
    }
}
