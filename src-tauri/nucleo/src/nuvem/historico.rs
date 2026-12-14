//! Histórico de envios e a agenda: quando tentar o próximo.

use chrono::{DateTime, Duration, Utc};
use rusqlite::{Connection, OptionalExtension, params};
use serde::Serialize;

use crate::Resultado;

/// Com tudo em dia, um backup novo a cada tantas horas (enquanto o app estiver aberto).
pub const INTERVALO_HORAS: i64 = 4;
/// Depois de uma falha (sem internet, por exemplo), tenta de novo em tantas horas.
pub const NOVA_TENTATIVA_HORAS: i64 = 1;
/// Quantas linhas de histórico guardar.
const HISTORICO_MAXIMO: i64 = 500;

pub fn formatar(dt: DateTime<Utc>) -> String {
    dt.format("%Y-%m-%dT%H:%M:%S%.3fZ").to_string()
}

fn ler(texto: &str) -> Option<DateTime<Utc>> {
    DateTime::parse_from_rfc3339(texto).ok().map(|d| d.with_timezone(&Utc))
}

/// Quando deve acontecer a próxima tentativa.
pub fn proxima_tentativa(
    ultimo_sucesso: Option<DateTime<Utc>>,
    ultima_falha: Option<DateTime<Utc>>,
    agora: DateTime<Utc>,
) -> DateTime<Utc> {
    match (ultimo_sucesso, ultima_falha) {
        (Some(s), Some(f)) if f > s => f + Duration::hours(NOVA_TENTATIVA_HORAS),
        (None, Some(f)) => f + Duration::hours(NOVA_TENTATIVA_HORAS),
        (Some(s), _) => s + Duration::hours(INTERVALO_HORAS),
        (None, None) => agora,
    }
}

/// Registra uma tentativa. `Ok((objeto, tamanho))` se enviou, `Err(mensagem)` se falhou.
pub fn registrar(
    conn: &Connection,
    quando: DateTime<Utc>,
    resultado: Result<(&str, i64), &str>,
) -> Resultado<()> {
    let (sucesso, objeto, tamanho, erro) = match resultado {
        Ok((objeto, tamanho)) => (true, Some(objeto), Some(tamanho), None),
        Err(erro) => (false, None, None, Some(erro)),
    };
    conn.execute(
        "INSERT INTO envios_nuvem (tentado_em, sucesso, objeto, tamanho_bytes, erro)
         VALUES (?1, ?2, ?3, ?4, ?5)",
        params![formatar(quando), sucesso, objeto, tamanho, erro],
    )?;
    conn.execute(
        "DELETE FROM envios_nuvem WHERE id <= (
             SELECT id FROM envios_nuvem ORDER BY id DESC LIMIT 1 OFFSET ?1)",
        [HISTORICO_MAXIMO],
    )?;
    Ok(())
}

#[derive(Debug, Clone, Serialize)]
pub struct Situacao {
    pub configurado: bool,
    /// Preenchido pelo app: um envio está acontecendo agora.
    pub enviando: bool,
    pub ultimo_sucesso_em: Option<String>,
    pub ultimo_objeto: Option<String>,
    /// Só quando a última tentativa falhou (depois do último sucesso).
    pub ultima_falha_em: Option<String>,
    pub ultimo_erro: Option<String>,
    /// `None` quando não está configurado.
    pub proxima_tentativa_em: Option<String>,
}

pub fn situacao(conn: &Connection, configurado: bool, agora: DateTime<Utc>) -> Resultado<Situacao> {
    let sucesso: Option<(String, String)> = conn
        .query_row(
            "SELECT tentado_em, objeto FROM envios_nuvem WHERE sucesso = 1
             ORDER BY tentado_em DESC LIMIT 1",
            [],
            |r| Ok((r.get(0)?, r.get(1)?)),
        )
        .optional()?;
    let falha: Option<(String, String)> = conn
        .query_row(
            "SELECT tentado_em, erro FROM envios_nuvem WHERE sucesso = 0
             ORDER BY tentado_em DESC LIMIT 1",
            [],
            |r| Ok((r.get(0)?, r.get(1)?)),
        )
        .optional()?;

    let quando_sucesso = sucesso.as_ref().and_then(|(t, _)| ler(t));
    // Falha antiga, já superada por um sucesso, não interessa.
    let falha = falha.filter(|(t, _)| match (ler(t), quando_sucesso) {
        (Some(f), Some(s)) => f > s,
        _ => true,
    });
    let quando_falha = falha.as_ref().and_then(|(t, _)| ler(t));

    Ok(Situacao {
        configurado,
        enviando: false,
        proxima_tentativa_em: configurado
            .then(|| formatar(proxima_tentativa(quando_sucesso, quando_falha, agora))),
        ultimo_sucesso_em: sucesso.as_ref().map(|(t, _)| t.clone()),
        ultimo_objeto: sucesso.map(|(_, o)| o),
        ultima_falha_em: falha.as_ref().map(|(t, _)| t.clone()),
        ultimo_erro: falha.map(|(_, e)| e),
    })
}

/// Já passou da hora de tentar?
pub fn esta_na_hora(situacao: &Situacao, agora: DateTime<Utc>) -> bool {
    situacao
        .proxima_tentativa_em
        .as_deref()
        .and_then(ler)
        .is_some_and(|proxima| proxima <= agora)
}

#[cfg(test)]
mod testes {
    use super::*;
    use crate::banco::abrir_em_memoria;

    fn hora(h: i64) -> DateTime<Utc> {
        DateTime::parse_from_rfc3339("2026-12-14T08:00:00Z").unwrap().with_timezone(&Utc)
            + Duration::hours(h)
    }

    #[test]
    fn calcula_a_proxima_tentativa() {
        // Nunca tentou: agora.
        assert_eq!(proxima_tentativa(None, None, hora(0)), hora(0));
        // Último deu certo: daqui a 4 h.
        assert_eq!(proxima_tentativa(Some(hora(0)), None, hora(1)), hora(4));
        // Falhou depois do último sucesso: 1 h depois da falha.
        assert_eq!(proxima_tentativa(Some(hora(0)), Some(hora(5)), hora(5)), hora(6));
        // Nunca deu certo e falhou: 1 h depois da falha.
        assert_eq!(proxima_tentativa(None, Some(hora(2)), hora(2)), hora(3));
        // Falha antiga, superada por sucesso: segue o intervalo normal.
        assert_eq!(proxima_tentativa(Some(hora(5)), Some(hora(2)), hora(5)), hora(9));
    }

    #[test]
    fn sem_internet_tenta_de_hora_em_hora_ate_conseguir() {
        let conn = abrir_em_memoria().unwrap();

        let s = situacao(&conn, true, hora(0)).unwrap();
        assert!(esta_na_hora(&s, hora(0)), "primeira vez: tenta já");

        registrar(&conn, hora(0), Err("Sem conexão com a internet ou com o Cloudflare.")).unwrap();
        let s = situacao(&conn, true, hora(0)).unwrap();
        assert_eq!(s.proxima_tentativa_em.as_deref(), Some("2026-12-14T09:00:00.000Z"));
        assert!(s.ultimo_erro.is_some());
        assert!(!esta_na_hora(&s, hora(0) + Duration::minutes(59)));
        assert!(esta_na_hora(&s, hora(1)));

        registrar(&conn, hora(1), Err("Sem conexão com a internet ou com o Cloudflare.")).unwrap();
        let s = situacao(&conn, true, hora(1)).unwrap();
        assert_eq!(s.proxima_tentativa_em.as_deref(), Some("2026-12-14T10:00:00.000Z"));

        registrar(&conn, hora(2), Ok(("backups/a.db.gz", 1234))).unwrap();
        let s = situacao(&conn, true, hora(2)).unwrap();
        assert_eq!(s.ultimo_erro, None);
        assert_eq!(s.ultimo_objeto.as_deref(), Some("backups/a.db.gz"));
        assert_eq!(s.proxima_tentativa_em.as_deref(), Some("2026-12-14T14:00:00.000Z"));
    }

    #[test]
    fn sem_configuracao_nao_agenda() {
        let conn = abrir_em_memoria().unwrap();
        let s = situacao(&conn, false, hora(0)).unwrap();
        assert_eq!(s.proxima_tentativa_em, None);
        assert!(!esta_na_hora(&s, hora(100)));
    }

    #[test]
    fn poda_o_historico() {
        let conn = abrir_em_memoria().unwrap();
        for i in 0..(HISTORICO_MAXIMO + 20) {
            registrar(&conn, hora(i), Err("x")).unwrap();
        }
        let total: i64 = conn.query_row("SELECT count(*) FROM envios_nuvem", [], |r| r.get(0)).unwrap();
        assert_eq!(total, HISTORICO_MAXIMO);
    }
}
