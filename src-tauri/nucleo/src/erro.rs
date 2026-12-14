use serde::{Serialize, Serializer};

#[derive(Debug, thiserror::Error)]
pub enum Erro {
    #[error("Erro no banco de dados: {0}")]
    Banco(#[from] rusqlite::Error),
    #[error("Erro ao acessar arquivo: {0}")]
    Arquivo(#[from] std::io::Error),
    /// Mensagem pronta para mostrar ao usuário.
    #[error("{0}")]
    Validacao(String),
    #[error("Registro não encontrado.")]
    NaoEncontrado,
}

impl Erro {
    pub fn validacao(msg: impl Into<String>) -> Self {
        Erro::Validacao(msg.into())
    }
}

/// A interface recebe o erro como texto.
impl Serialize for Erro {
    fn serialize<S: Serializer>(&self, s: S) -> Result<S::Ok, S::Error> {
        s.serialize_str(&self.to_string())
    }
}

pub type Resultado<T> = Result<T, Erro>;

/// Verdadeiro se o erro do SQLite é violação de UNIQUE.
pub(crate) fn violou_unicidade(e: &rusqlite::Error) -> bool {
    matches!(
        e,
        rusqlite::Error::SqliteFailure(f, _)
            if f.extended_code.get() == rusqlite::ffi::SQLITE_CONSTRAINT_UNIQUE
    )
}
