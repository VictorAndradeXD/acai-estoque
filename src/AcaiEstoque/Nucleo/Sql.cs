using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Atalhos finos sobre o Microsoft.Data.Sqlite.</summary>
    internal static class Sql
    {
        public static SqliteCommand Comando(SqliteConnection c, string sql, params (string Nome, object? Valor)[] parametros)
        {
            var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (nome, valor) in parametros)
                cmd.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
            return cmd;
        }

        public static int Executar(SqliteConnection c, string sql, params (string, object?)[] p)
        {
            using var cmd = Comando(c, sql, p);
            return cmd.ExecuteNonQuery();
        }

        public static object? Escalar(SqliteConnection c, string sql, params (string, object?)[] p)
        {
            using var cmd = Comando(c, sql, p);
            var v = cmd.ExecuteScalar();
            return v is DBNull ? null : v;
        }

        public static List<T> Listar<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> ler, params (string, object?)[] p)
        {
            using var cmd = Comando(c, sql, p);
            using var r = cmd.ExecuteReader();
            var lista = new List<T>();
            while (r.Read()) lista.Add(ler(r));
            return lista;
        }

        /// <summary>
        /// Transação por SQL puro (como o unchecked_transaction da versão anterior):
        /// os comandos de dentro não precisam receber o objeto da transação.
        /// </summary>
        public static T EmTransacao<T>(SqliteConnection c, Func<T> corpo)
        {
            Executar(c, "BEGIN IMMEDIATE");
            try
            {
                var resultado = corpo();
                Executar(c, "COMMIT");
                return resultado;
            }
            catch
            {
                try { Executar(c, "ROLLBACK"); } catch { /* a transação já pode ter sido desfeita */ }
                throw;
            }
        }

        public static string? TextoOuNulo(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
        public static long? LongOuNulo(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);

        /// <summary>SQLITE_CONSTRAINT_UNIQUE</summary>
        public static bool ViolouUnicidade(SqliteException e) => e.SqliteExtendedErrorCode == 2067;
    }
}
