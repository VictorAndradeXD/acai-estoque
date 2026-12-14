// Sem janela de console no Windows em release.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod comandos;
mod nuvem;

use std::path::PathBuf;
use std::sync::Mutex;
use std::sync::atomic::AtomicBool;

use nucleo::rusqlite::Connection;
use tauri::Manager;

/// Estado compartilhado: uma única conexão, já que só um computador usa o banco.
pub struct Estado {
    pub conn: Mutex<Connection>,
    pub pasta_dados: PathBuf,
    /// Um envio para a nuvem está em andamento.
    pub enviando: AtomicBool,
}

fn main() {
    tauri::Builder::default()
        .setup(|app| {
            // Windows: %APPDATA%\dev.victorandrade.acaiestoque
            let pasta_dados = app.path().app_data_dir()?;
            std::fs::create_dir_all(&pasta_dados)?;
            let conn = nucleo::banco::abrir_com_backup_antes_de_migrar(
                &pasta_dados.join("acai.db"),
                &pasta_dados.join("backups"),
                comandos::BACKUPS_LOCAIS,
            )?;
            app.manage(Estado {
                conn: Mutex::new(conn),
                pasta_dados,
                enviando: AtomicBool::new(false),
            });
            nuvem::iniciar_agendador(app.handle().clone());
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            comandos::app_info,
            comandos::produtos_listar,
            comandos::produto_salvar,
            comandos::produto_definir_ativo,
            comandos::estoque_lancar,
            comandos::estoque_historico,
            comandos::backup_criar_local,
            comandos::backup_listar_locais,
            comandos::nuvem_situacao,
            comandos::nuvem_config,
            comandos::nuvem_salvar_config,
            comandos::nuvem_remover_config,
            comandos::nuvem_enviar_agora,
        ])
        .run(tauri::generate_context!())
        .expect("erro ao iniciar o aplicativo");
}
