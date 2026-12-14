//! Núcleo do sistema: banco SQLite, migrações e regras de negócio.
//!
//! Não depende do Tauri, então roda e é testado com `cargo test -p nucleo`
//! em qualquer sistema, sem interface gráfica.

pub mod backup;
pub mod banco;
pub mod erro;
pub mod nuvem;
pub mod estoque;
pub mod produtos;

pub use erro::{Erro, Resultado};
pub use chrono;
pub use rusqlite;
