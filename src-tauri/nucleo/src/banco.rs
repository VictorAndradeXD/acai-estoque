use std::path::Path;

use rusqlite::Connection;

use crate::{Erro, Resultado, backup};

/// Migrações em ordem. A posição + 1 é a versão gravada em `PRAGMA user_version`.
/// Nunca altere uma migração já publicada: crie uma nova no fim da lista.
const MIGRACOES: &[&str] = &[
    include_str!("../migracoes/001_inicial.sql"),
    include_str!("../migracoes/002_envios_nuvem.sql"),
];

/// Abre (ou cria) o banco no caminho dado e aplica as migrações pendentes.
pub fn abrir(caminho: &Path) -> Resultado<Connection> {
    let conn = Connection::open(caminho)?;
    configurar(&conn)?;
    migrar(&conn)?;
    Ok(conn)
}

/// Como `abrir`, mas antes de migrar um banco que já tem dados (a primeira
/// abertura depois de instalar uma versão nova) guarda uma cópia em `pasta_backups`.
/// Se a migração der errado, os dados de antes da atualização estão lá.
pub fn abrir_com_backup_antes_de_migrar(
    caminho: &Path,
    pasta_backups: &Path,
    manter_backups: usize,
) -> Resultado<Connection> {
    let conn = Connection::open(caminho)?;
    configurar(&conn)?;
    let atual = versao_schema(&conn)?;
    if deve_copiar_antes_de_migrar(atual, MIGRACOES.len() as i64) {
        backup::criar_local(&conn, pasta_backups, manter_backups)?;
    }
    migrar(&conn)?;
    Ok(conn)
}

/// Banco em memória, para testes.
pub fn abrir_em_memoria() -> Resultado<Connection> {
    let conn = Connection::open_in_memory()?;
    configurar(&conn)?;
    migrar(&conn)?;
    Ok(conn)
}

/// Banco com dados (schema > 0) e migração pendente: é uma atualização do app.
fn deve_copiar_antes_de_migrar(atual: i64, total: i64) -> bool {
    atual > 0 && atual < total
}

fn configurar(conn: &Connection) -> Resultado<()> {
    // WAL: leituras não bloqueiam escrita e o arquivo resiste melhor a falhas.
    conn.pragma_update_and_check(None, "journal_mode", "WAL", |_| Ok(()))?;
    // FULL: cada venda confirmada sobrevive a uma queda de energia.
    // O custo de desempenho é irrelevante no volume de uma loja.
    conn.pragma_update(None, "synchronous", "FULL")?;
    conn.pragma_update(None, "foreign_keys", "ON")?;
    conn.pragma_update(None, "busy_timeout", 5000)?;
    Ok(())
}

fn migrar(conn: &Connection) -> Resultado<()> {
    let atual = versao_schema(conn)?;
    let total = MIGRACOES.len() as i64;
    if atual > total {
        return Err(Erro::validacao(format!(
            "O banco de dados é de uma versão mais nova do aplicativo \
             (schema {atual}, este aplicativo conhece até {total}). Atualize o aplicativo."
        )));
    }
    for (indice, sql) in MIGRACOES.iter().enumerate().skip(atual as usize) {
        let tx = conn.unchecked_transaction()?;
        tx.execute_batch(sql)?;
        tx.pragma_update(None, "user_version", indice as i64 + 1)?;
        tx.commit()?;
    }
    Ok(())
}

pub fn versao_schema(conn: &Connection) -> Resultado<i64> {
    Ok(conn.pragma_query_value(None, "user_version", |r| r.get(0))?)
}

#[cfg(test)]
mod testes {
    use super::*;

    #[test]
    fn aplica_todas_as_migracoes() {
        let conn = abrir_em_memoria().unwrap();
        assert_eq!(versao_schema(&conn).unwrap(), MIGRACOES.len() as i64);
    }

    #[test]
    fn reabrir_nao_reaplica_migracoes() {
        let pasta = std::env::temp_dir().join(format!("acai-teste-banco-{}", std::process::id()));
        std::fs::create_dir_all(&pasta).unwrap();
        let caminho = pasta.join("teste.db");
        drop(abrir(&caminho).unwrap());
        let conn = abrir(&caminho).unwrap();
        assert_eq!(versao_schema(&conn).unwrap(), MIGRACOES.len() as i64);
        drop(conn);
        std::fs::remove_dir_all(&pasta).unwrap();
    }

    #[test]
    fn decide_quando_copiar_antes_de_migrar() {
        assert!(!deve_copiar_antes_de_migrar(0, 3)); // banco novo
        assert!(deve_copiar_antes_de_migrar(1, 3)); // atualização
        assert!(deve_copiar_antes_de_migrar(2, 3));
        assert!(!deve_copiar_antes_de_migrar(3, 3)); // já atualizado
    }

    #[test]
    fn copia_o_banco_antes_de_migrar_so_quando_ha_migracao_pendente() {
        let pasta = std::env::temp_dir().join(format!("acai-teste-migra-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&pasta);
        std::fs::create_dir_all(&pasta).unwrap();
        let caminho = pasta.join("teste.db");
        let backups = pasta.join("backups");

        // Banco novo: nada a preservar.
        drop(abrir_com_backup_antes_de_migrar(&caminho, &backups, 5).unwrap());
        assert!(backup::listar_locais(&backups).unwrap().is_empty());

        // Simula um banco criado por uma versão anterior do app (sem a última migração).
        let antigo = pasta.join("antigo.db");
        let conn = Connection::open(&antigo).unwrap();
        for sql in &MIGRACOES[..MIGRACOES.len() - 1] {
            conn.execute_batch(sql).unwrap();
        }
        conn.pragma_update(None, "user_version", MIGRACOES.len() as i64 - 1).unwrap();
        drop(conn);
        let conn = abrir_com_backup_antes_de_migrar(&antigo, &backups, 5).unwrap();
        assert_eq!(versao_schema(&conn).unwrap(), MIGRACOES.len() as i64);
        drop(conn);
        assert_eq!(backup::listar_locais(&backups).unwrap().len(), 1);

        // Já atualizado: abrir de novo não cria cópia.
        drop(abrir_com_backup_antes_de_migrar(&antigo, &backups, 5).unwrap());
        drop(abrir_com_backup_antes_de_migrar(&caminho, &backups, 5).unwrap());
        assert_eq!(backup::listar_locais(&backups).unwrap().len(), 1);

        std::fs::remove_dir_all(&pasta).unwrap();
    }

    #[test]
    fn recusa_banco_de_versao_mais_nova() {
        let conn = abrir_em_memoria().unwrap();
        conn.pragma_update(None, "user_version", 999).unwrap();
        assert!(matches!(migrar(&conn), Err(Erro::Validacao(_))));
    }

    #[test]
    fn permite_so_um_caixa_aberto() {
        let conn = abrir_em_memoria().unwrap();
        conn.execute("INSERT INTO caixas DEFAULT VALUES", []).unwrap();
        assert!(conn.execute("INSERT INTO caixas DEFAULT VALUES", []).is_err());
    }
}
