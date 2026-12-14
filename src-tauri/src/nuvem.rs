//! Envio automático do backup para a nuvem, em segundo plano.
//!
//! Com tudo em dia, envia a cada 4 h. Se falhar (sem internet, por exemplo), tenta de novo
//! 1 h depois, até conseguir. A agenda vem do histórico no banco, então sobrevive a reinícios.

use std::sync::atomic::Ordering;
use std::time::Duration;

use nucleo::chrono::Utc;
use nucleo::nuvem::historico::{self, Situacao};
use nucleo::nuvem::{self, ConfigNuvem, FalhaEnvio};
use nucleo::{Erro, Resultado, backup};
use tauri::{AppHandle, Emitter, Manager};

use crate::Estado;
use crate::comandos::{BACKUPS_LOCAIS, com_banco};

/// Evento avisando a interface que a situação do backup mudou.
pub const EVENTO: &str = "backup-nuvem";

pub fn situacao(estado: &Estado) -> Resultado<Situacao> {
    let configurado = nuvem::carregar_config(&estado.pasta_dados)?.is_some();
    let mut s = com_banco(estado, |c| historico::situacao(c, configurado, Utc::now()))?;
    s.enviando = estado.enviando.load(Ordering::SeqCst);
    Ok(s)
}

/// Faz um backup local verificado, compacta, envia e registra o resultado.
pub fn enviar_agora(app: &AppHandle) -> Resultado<()> {
    let estado = app.state::<Estado>();
    let Some(config) = nuvem::carregar_config(&estado.pasta_dados)? else {
        return Err(Erro::validacao("Configure o Cloudflare R2 primeiro."));
    };
    if estado.enviando.swap(true, Ordering::SeqCst) {
        return Err(Erro::validacao("Já tem um envio em andamento."));
    }
    let _ = app.emit(EVENTO, ());

    let resultado = tentar(&estado, &config);
    let registro = com_banco(&estado, |c| match &resultado {
        Ok((objeto, tamanho)) => historico::registrar(c, Utc::now(), Ok((objeto, *tamanho))),
        Err(falha) => historico::registrar(c, Utc::now(), Err(&falha.to_string())),
    });

    estado.enviando.store(false, Ordering::SeqCst);
    let _ = app.emit(EVENTO, ());
    registro?;
    resultado
        .map(|_| ())
        .map_err(|falha| Erro::validacao(falha.to_string()))
}

fn tentar(estado: &Estado, config: &ConfigNuvem) -> Result<(String, i64), FalhaEnvio> {
    let pasta = estado.pasta_dados.join("backups");
    let arquivo = com_banco(estado, |c| backup::criar_local(c, &pasta, BACKUPS_LOCAIS))?;
    let dados = nuvem::compactar(&arquivo)?;
    let objeto = nuvem::nome_objeto(&arquivo);
    nuvem::enviar(config, &objeto, &dados)?;
    Ok((objeto, dados.len() as i64))
}

/// Confere a agenda a cada 30 s numa thread própria, sem travar a janela.
pub fn iniciar_agendador(app: AppHandle) {
    std::thread::spawn(move || {
        // Deixa o app terminar de abrir antes da primeira tentativa.
        std::thread::sleep(Duration::from_secs(15));
        loop {
            let estado = app.state::<Estado>();
            if let Ok(s) = situacao(&estado)
                && !s.enviando
                && historico::esta_na_hora(&s, Utc::now())
            {
                // O resultado (inclusive a falha) fica no histórico e aparece na tela.
                let _ = enviar_agora(&app);
            }
            std::thread::sleep(Duration::from_secs(30));
        }
    });
}
