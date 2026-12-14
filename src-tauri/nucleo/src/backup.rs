//! Cópias de segurança locais do banco.
//!
//! A cópia é feita com `VACUUM INTO`, que gera um arquivo consistente mesmo com o
//! aplicativo aberto (copiar o `.db` direto com WAL ativo pode gerar cópia corrompida).
//! O envio para fora da máquina (Cloudflare R2) entra numa próxima etapa e vai
//! reaproveitar esses arquivos.

use std::fs;
use std::path::{Path, PathBuf};

use rusqlite::{Connection, OpenFlags};
use serde::Serialize;

use crate::{Erro, Resultado};

const PREFIXO: &str = "acai-";
const EXTENSAO: &str = ".db";

#[derive(Debug, Clone, Serialize)]
pub struct ArquivoBackup {
    pub nome: String,
    pub caminho: String,
    pub tamanho_bytes: u64,
}

/// Cria uma cópia verificada em `pasta` e mantém só as `manter` mais recentes.
pub fn criar_local(conn: &Connection, pasta: &Path, manter: usize) -> Resultado<PathBuf> {
    fs::create_dir_all(pasta)?;
    let nome = format!(
        "{PREFIXO}{}{EXTENSAO}",
        chrono::Local::now().format("%Y%m%d-%H%M%S-%3f")
    );
    let destino = pasta.join(&nome);
    let temporario = pasta.join(format!("{nome}.parcial"));
    let _ = fs::remove_file(&temporario);

    let caminho_texto = temporario
        .to_str()
        .ok_or_else(|| Erro::validacao("A pasta de backup tem um nome inválido."))?;
    conn.execute("VACUUM INTO ?1", [caminho_texto])?;

    if let Err(e) = verificar(&temporario) {
        let _ = fs::remove_file(&temporario);
        return Err(e);
    }
    // Só ganha o nome definitivo depois de verificado: um arquivo `acai-*.db`
    // na pasta é sempre uma cópia íntegra.
    fs::rename(&temporario, &destino)?;
    podar(pasta, manter)?;
    Ok(destino)
}

/// Abre a cópia só para leitura e roda a checagem de integridade do SQLite.
pub fn verificar(caminho: &Path) -> Resultado<()> {
    let copia = Connection::open_with_flags(caminho, OpenFlags::SQLITE_OPEN_READ_ONLY)?;
    let resultado: String = copia.query_row("PRAGMA integrity_check", [], |r| r.get(0))?;
    if resultado != "ok" {
        return Err(Erro::validacao(format!(
            "A cópia de segurança falhou na verificação: {resultado}"
        )));
    }
    Ok(())
}

/// Backups locais, do mais recente para o mais antigo.
pub fn listar_locais(pasta: &Path) -> Resultado<Vec<ArquivoBackup>> {
    if !pasta.exists() {
        return Ok(Vec::new());
    }
    let mut arquivos = Vec::new();
    for entrada in fs::read_dir(pasta)? {
        let entrada = entrada?;
        let nome = entrada.file_name().to_string_lossy().into_owned();
        if nome.starts_with(PREFIXO) && nome.ends_with(EXTENSAO) {
            arquivos.push(ArquivoBackup {
                caminho: entrada.path().to_string_lossy().into_owned(),
                tamanho_bytes: entrada.metadata()?.len(),
                nome,
            });
        }
    }
    // O nome tem data e hora com zeros à esquerda: ordem alfabética = cronológica.
    arquivos.sort_by(|a, b| b.nome.cmp(&a.nome));
    Ok(arquivos)
}

fn podar(pasta: &Path, manter: usize) -> Resultado<()> {
    for antigo in listar_locais(pasta)?.into_iter().skip(manter) {
        fs::remove_file(antigo.caminho)?;
    }
    Ok(())
}

#[cfg(test)]
mod testes {
    use super::*;
    use crate::banco;
    use crate::produtos::{self, testes::acai_kg};

    #[test]
    fn cria_copia_integra_e_poda_as_antigas() {
        let pasta = std::env::temp_dir().join(format!("acai-teste-backup-{}", std::process::id()));
        let _ = fs::remove_dir_all(&pasta);
        fs::create_dir_all(&pasta).unwrap();

        let conn = banco::abrir(&pasta.join("principal.db")).unwrap();
        produtos::salvar(&conn, acai_kg()).unwrap();

        let destino_backups = pasta.join("backups");
        for _ in 0..4 {
            criar_local(&conn, &destino_backups, 3).unwrap();
            std::thread::sleep(std::time::Duration::from_millis(5));
        }
        let lista = listar_locais(&destino_backups).unwrap();
        assert_eq!(lista.len(), 3);
        assert!(lista[0].nome > lista[1].nome);

        // A cópia abre como banco normal e tem os dados.
        let copia = banco::abrir(Path::new(&lista[0].caminho)).unwrap();
        assert_eq!(produtos::listar(&copia, true).unwrap().len(), 1);

        drop(copia);
        drop(conn);
        fs::remove_dir_all(&pasta).unwrap();
    }
}
