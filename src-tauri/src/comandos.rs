//! Comandos chamados pela interface. Ficam finos: a regra está no `nucleo`.

use nucleo::backup::{self, ArquivoBackup};
use nucleo::estoque::{self, Lancamento, Movimentacao};
use nucleo::nuvem::historico::Situacao;
use nucleo::nuvem::{self, ConfigPublica, DadosConfig};
use nucleo::produtos::{self, DadosProduto, Produto};
use nucleo::rusqlite::Connection;
use nucleo::{Erro, Resultado};
use serde::Serialize;
use tauri::{AppHandle, State};

use crate::Estado;
use crate::nuvem as envio;

/// Quantos backups locais manter na pasta.
pub const BACKUPS_LOCAIS: usize = 30;

pub fn com_banco<T>(estado: &Estado, f: impl FnOnce(&Connection) -> Resultado<T>) -> Resultado<T> {
    let conn = estado
        .conn
        .lock()
        .map_err(|_| Erro::validacao("O banco ficou indisponível. Reinicie o aplicativo."))?;
    f(&conn)
}

#[derive(Serialize)]
pub struct AppInfo {
    versao: String,
    versao_schema: i64,
    pasta_dados: String,
}

#[tauri::command]
pub fn app_info(app: AppHandle, estado: State<Estado>) -> Resultado<AppInfo> {
    Ok(AppInfo {
        versao: app.package_info().version.to_string(),
        versao_schema: com_banco(&estado, nucleo::banco::versao_schema)?,
        pasta_dados: estado.pasta_dados.to_string_lossy().into_owned(),
    })
}

#[tauri::command]
pub fn produtos_listar(estado: State<Estado>, incluir_inativos: bool) -> Resultado<Vec<Produto>> {
    com_banco(&estado, |c| produtos::listar(c, incluir_inativos))
}

#[tauri::command]
pub fn produto_salvar(estado: State<Estado>, dados: DadosProduto) -> Resultado<Produto> {
    com_banco(&estado, |c| produtos::salvar(c, dados))
}

#[tauri::command]
pub fn produto_definir_ativo(estado: State<Estado>, id: i64, ativo: bool) -> Resultado<()> {
    com_banco(&estado, |c| produtos::definir_ativo(c, id, ativo))
}

#[tauri::command]
pub fn estoque_lancar(estado: State<Estado>, lancamento: Lancamento) -> Resultado<i64> {
    com_banco(&estado, |c| estoque::lancar(c, lancamento))
}

#[tauri::command]
pub fn estoque_historico(
    estado: State<Estado>,
    produto_id: Option<i64>,
) -> Resultado<Vec<Movimentacao>> {
    com_banco(&estado, |c| estoque::historico(c, produto_id, 200))
}

// `async` faz o comando rodar fora da thread principal, sem travar a janela.
#[tauri::command(async)]
pub fn backup_criar_local(estado: State<Estado>) -> Resultado<String> {
    let pasta = estado.pasta_dados.join("backups");
    let caminho = com_banco(&estado, |c| backup::criar_local(c, &pasta, BACKUPS_LOCAIS))?;
    Ok(caminho.to_string_lossy().into_owned())
}

#[tauri::command]
pub fn backup_listar_locais(estado: State<Estado>) -> Resultado<Vec<ArquivoBackup>> {
    backup::listar_locais(&estado.pasta_dados.join("backups"))
}

#[tauri::command]
pub fn nuvem_situacao(estado: State<Estado>) -> Resultado<Situacao> {
    envio::situacao(&estado)
}

#[tauri::command]
pub fn nuvem_config(estado: State<Estado>) -> Resultado<Option<ConfigPublica>> {
    nuvem::config_publica(&estado.pasta_dados)
}

#[tauri::command]
pub fn nuvem_salvar_config(estado: State<Estado>, dados: DadosConfig) -> Resultado<ConfigPublica> {
    nuvem::salvar_config(&estado.pasta_dados, dados)
}

#[tauri::command]
pub fn nuvem_remover_config(app: AppHandle, estado: State<Estado>) -> Resultado<()> {
    nuvem::remover_config(&estado.pasta_dados)?;
    let _ = tauri::Emitter::emit(&app, envio::EVENTO, ());
    Ok(())
}

#[tauri::command(async)]
pub fn nuvem_enviar_agora(app: AppHandle) -> Resultado<()> {
    envio::enviar_agora(&app)
}
