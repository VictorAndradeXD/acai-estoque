//! Backup na nuvem: Cloudflare R2, pela API compatível com S3.
//!
//! As credenciais ficam em `nuvem.json` na pasta de dados, FORA do banco: assim não vão
//! parar dentro dos próprios backups.

mod assinatura;
pub mod historico;

use std::fs;
use std::io::Write;
use std::path::Path;
use std::time::Duration;

use flate2::Compression;
use flate2::write::GzEncoder;
use serde::{Deserialize, Serialize};

use crate::{Erro, Resultado};
use assinatura::{Chaves, autorizacao, codificar_caminho, sha256_hex};

const ARQUIVO_CONFIG: &str = "nuvem.json";
const TEMPO_LIMITE: Duration = Duration::from_secs(120);

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ConfigNuvem {
    /// ID da conta Cloudflare (32 caracteres hexadecimais).
    pub conta_id: String,
    pub bucket: String,
    /// Access Key ID do token R2.
    pub chave_acesso: String,
    /// Secret Access Key do token R2.
    pub chave_secreta: String,
    /// Outro serviço S3 no lugar do R2 (usado nos testes com MinIO). Vazio = R2 da conta.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub endpoint: Option<String>,
}

impl ConfigNuvem {
    fn url_base(&self) -> String {
        self.endpoint
            .clone()
            .unwrap_or_else(|| format!("https://{}.r2.cloudflarestorage.com", self.conta_id))
            .trim_end_matches('/')
            .to_string()
    }

    fn regiao(&self) -> &str {
        // O R2 usa "auto"; serviços S3 genéricos aceitam "us-east-1".
        if self.endpoint.is_some() { "us-east-1" } else { "auto" }
    }
}

/// O que a interface vê: nunca a chave secreta.
#[derive(Debug, Clone, Serialize)]
pub struct ConfigPublica {
    pub conta_id: String,
    pub bucket: String,
    pub chave_acesso: String,
    pub chave_secreta_definida: bool,
}

/// Formulário. Chave secreta vazia mantém a que já estava salva.
#[derive(Debug, Clone, Deserialize)]
pub struct DadosConfig {
    pub conta_id: String,
    pub bucket: String,
    pub chave_acesso: String,
    pub chave_secreta: Option<String>,
}

impl From<&ConfigNuvem> for ConfigPublica {
    fn from(c: &ConfigNuvem) -> Self {
        ConfigPublica {
            conta_id: c.conta_id.clone(),
            bucket: c.bucket.clone(),
            chave_acesso: c.chave_acesso.clone(),
            chave_secreta_definida: !c.chave_secreta.is_empty(),
        }
    }
}

pub fn carregar_config(pasta: &Path) -> Resultado<Option<ConfigNuvem>> {
    let caminho = pasta.join(ARQUIVO_CONFIG);
    if !caminho.exists() {
        return Ok(None);
    }
    let texto = fs::read_to_string(&caminho)?;
    serde_json::from_str(&texto)
        .map(Some)
        .map_err(|e| Erro::validacao(format!("O arquivo {ARQUIVO_CONFIG} está inválido: {e}")))
}

pub fn config_publica(pasta: &Path) -> Resultado<Option<ConfigPublica>> {
    Ok(carregar_config(pasta)?.as_ref().map(ConfigPublica::from))
}

pub fn salvar_config(pasta: &Path, dados: DadosConfig) -> Resultado<ConfigPublica> {
    let atual = carregar_config(pasta)?;
    let chave_secreta = match dados.chave_secreta.map(|s| s.trim().to_string()) {
        Some(s) if !s.is_empty() => s,
        _ => atual
            .as_ref()
            .map(|c| c.chave_secreta.clone())
            .ok_or_else(|| Erro::validacao("Informe a Secret Access Key."))?,
    };
    let config = ConfigNuvem {
        conta_id: dados.conta_id.trim().to_lowercase(),
        bucket: dados.bucket.trim().to_string(),
        chave_acesso: dados.chave_acesso.trim().to_string(),
        chave_secreta,
        // Pelo formulário o destino é sempre o R2 da conta; outro endpoint só editando o arquivo.
        endpoint: None,
    };
    validar(&config)?;

    fs::create_dir_all(pasta)?;
    let temporario = pasta.join(format!("{ARQUIVO_CONFIG}.parcial"));
    fs::write(&temporario, serde_json::to_string_pretty(&config).expect("config serializa"))?;
    fs::rename(&temporario, pasta.join(ARQUIVO_CONFIG))?;
    Ok(ConfigPublica::from(&config))
}

pub fn remover_config(pasta: &Path) -> Resultado<()> {
    match fs::remove_file(pasta.join(ARQUIVO_CONFIG)) {
        Err(e) if e.kind() != std::io::ErrorKind::NotFound => Err(e.into()),
        _ => Ok(()),
    }
}

fn validar(c: &ConfigNuvem) -> Resultado<()> {
    if c.conta_id.len() != 32 || !c.conta_id.bytes().all(|b| b.is_ascii_hexdigit()) {
        return Err(Erro::validacao(
            "O ID da conta Cloudflare tem 32 caracteres (letras de a-f e números).",
        ));
    }
    let b = c.bucket.as_bytes();
    let bucket_ok = (3..=63).contains(&b.len())
        && b.iter().all(|&x| x.is_ascii_lowercase() || x.is_ascii_digit() || x == b'-')
        && b[0] != b'-'
        && b[b.len() - 1] != b'-';
    if !bucket_ok {
        return Err(Erro::validacao(
            "Nome de bucket inválido: de 3 a 63 caracteres, só letras minúsculas, números e hífen.",
        ));
    }
    if c.chave_acesso.is_empty() || c.chave_acesso.contains(char::is_whitespace) {
        return Err(Erro::validacao("Informe a Access Key ID (sem espaços)."));
    }
    if c.chave_secreta.contains(char::is_whitespace) {
        return Err(Erro::validacao("A Secret Access Key não pode ter espaços."));
    }
    Ok(())
}

/// Por que o envio falhou. Toda falha agenda nova tentativa.
#[derive(Debug, thiserror::Error)]
pub enum FalhaEnvio {
    #[error("Sem conexão com a internet ou com o Cloudflare.")]
    SemConexao(String),
    #[error("{}", mensagem_http(*.0))]
    Http(u16),
    #[error("{0}")]
    Local(#[from] Erro),
}

fn mensagem_http(codigo: u16) -> String {
    match codigo {
        401 | 403 => "O Cloudflare recusou as credenciais. Confira as chaves de acesso.".into(),
        404 => "Bucket não encontrado no Cloudflare. Confira o nome.".into(),
        _ => format!("O Cloudflare respondeu com erro (HTTP {codigo})."),
    }
}

/// Envia `dados` como `objeto` (ex.: `backups/acai-...db.gz`) para o bucket.
pub fn enviar(config: &ConfigNuvem, objeto: &str, dados: &[u8]) -> Result<(), FalhaEnvio> {
    let base = config.url_base();
    let host = base.split_once("://").map_or(base.as_str(), |(_, h)| h).to_string();
    let caminho = codificar_caminho(&format!("/{}/{}", config.bucket, objeto));
    let url = format!("{base}{caminho}");

    let data_hora = chrono::Utc::now().format("%Y%m%dT%H%M%SZ").to_string();
    let hash = sha256_hex(dados);
    let chaves = Chaves {
        chave_acesso: &config.chave_acesso,
        chave_secreta: &config.chave_secreta,
        regiao: config.regiao(),
    };
    let auth = autorizacao(
        &chaves,
        "PUT",
        &caminho,
        &[("host", &host), ("x-amz-content-sha256", &hash), ("x-amz-date", &data_hora)],
        &hash,
        &data_hora,
    );

    let agente: ureq::Agent = ureq::Agent::config_builder()
        .timeout_global(Some(TEMPO_LIMITE))
        .build()
        .into();
    match agente
        .put(&url)
        .header("authorization", &auth)
        .header("x-amz-date", &data_hora)
        .header("x-amz-content-sha256", &hash)
        .header("content-type", "application/gzip")
        .send(dados)
    {
        Ok(_) => Ok(()),
        Err(ureq::Error::StatusCode(codigo)) => Err(FalhaEnvio::Http(codigo)),
        Err(e) => Err(FalhaEnvio::SemConexao(e.to_string())),
    }
}

/// Lê um arquivo de backup e devolve compactado com gzip.
pub fn compactar(caminho: &Path) -> Resultado<Vec<u8>> {
    let dados = fs::read(caminho)?;
    let mut gz = GzEncoder::new(Vec::with_capacity(dados.len() / 3), Compression::best());
    gz.write_all(&dados)?;
    Ok(gz.finish()?)
}

/// Nome do objeto no bucket para um backup local: `backups/<arquivo>.gz`.
pub fn nome_objeto(arquivo_local: &Path) -> String {
    let nome = arquivo_local
        .file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_else(|| "acai.db".into());
    format!("backups/{nome}.gz")
}

#[cfg(test)]
mod testes {
    use super::*;
    use std::io::Read;

    fn pasta_temp(nome: &str) -> std::path::PathBuf {
        let p = std::env::temp_dir().join(format!("acai-teste-nuvem-{nome}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&p);
        fs::create_dir_all(&p).unwrap();
        p
    }

    fn dados_validos() -> DadosConfig {
        DadosConfig {
            conta_id: " 0123456789ABCDEF0123456789abcdef ".into(),
            bucket: "acai-backups".into(),
            chave_acesso: "chave".into(),
            chave_secreta: Some("segredo".into()),
        }
    }

    #[test]
    fn salva_carrega_e_mantem_segredo_quando_vazio() {
        let pasta = pasta_temp("config");
        assert!(carregar_config(&pasta).unwrap().is_none());

        let publica = salvar_config(&pasta, dados_validos()).unwrap();
        assert!(publica.chave_secreta_definida);
        assert_eq!(publica.conta_id, "0123456789abcdef0123456789abcdef");

        let mut sem_segredo = dados_validos();
        sem_segredo.chave_secreta = Some("".into());
        sem_segredo.bucket = "outro-bucket".into();
        salvar_config(&pasta, sem_segredo).unwrap();
        let salvo = carregar_config(&pasta).unwrap().unwrap();
        assert_eq!(salvo.chave_secreta, "segredo");
        assert_eq!(salvo.endpoint, None);
        assert_eq!(salvo.bucket, "outro-bucket");

        remover_config(&pasta).unwrap();
        remover_config(&pasta).unwrap(); // remover de novo não é erro
        assert!(carregar_config(&pasta).unwrap().is_none());
        fs::remove_dir_all(&pasta).unwrap();
    }

    #[test]
    fn valida_config() {
        let pasta = pasta_temp("validacao");
        let mut sem_segredo = dados_validos();
        sem_segredo.chave_secreta = None;
        assert!(matches!(salvar_config(&pasta, sem_segredo), Err(Erro::Validacao(_))));

        let mut conta_ruim = dados_validos();
        conta_ruim.conta_id = "123".into();
        assert!(matches!(salvar_config(&pasta, conta_ruim), Err(Erro::Validacao(_))));

        for bucket in ["AB", "Acai", "-acai", "acai_backups"] {
            let mut d = dados_validos();
            d.bucket = bucket.into();
            assert!(matches!(salvar_config(&pasta, d), Err(Erro::Validacao(_))), "{bucket}");
        }
        assert!(carregar_config(&pasta).unwrap().is_none());
        fs::remove_dir_all(&pasta).unwrap();
    }

    #[test]
    fn sem_conexao_vira_falha_de_conexao() {
        let config = ConfigNuvem {
            conta_id: "0".repeat(32),
            bucket: "acai".into(),
            chave_acesso: "a".into(),
            chave_secreta: "b".into(),
            // Porta 9 (discard) em localhost: conexão recusada na hora.
            endpoint: Some("http://127.0.0.1:9".into()),
        };
        assert!(matches!(
            enviar(&config, "backups/x.db.gz", b"oi"),
            Err(FalhaEnvio::SemConexao(_))
        ));
    }

    #[test]
    fn compacta_e_nomeia() {
        let pasta = pasta_temp("gzip");
        let arquivo = pasta.join("acai-20261214-153012-123.db");
        fs::write(&arquivo, vec![7u8; 10_000]).unwrap();
        let gz = compactar(&arquivo).unwrap();
        assert!(gz.len() < 200);
        let mut volta = Vec::new();
        flate2::read::GzDecoder::new(&gz[..]).read_to_end(&mut volta).unwrap();
        assert_eq!(volta, vec![7u8; 10_000]);
        assert_eq!(nome_objeto(&arquivo), "backups/acai-20261214-153012-123.db.gz");
        fs::remove_dir_all(&pasta).unwrap();
    }

    /// Envio real para um S3 local (MinIO). Rode com:
    /// ACAI_S3_ENDPOINT=http://127.0.0.1:9000 ACAI_S3_BUCKET=acai ACAI_S3_CHAVE=... ACAI_S3_SEGREDO=... \
    ///   cargo test -p nucleo -- --ignored envia_para_s3_de_verdade
    #[test]
    #[ignore]
    fn envia_para_s3_de_verdade() {
        let var = |n: &str| std::env::var(n).unwrap_or_else(|_| panic!("defina {n}"));
        let config = ConfigNuvem {
            conta_id: "0".repeat(32),
            bucket: var("ACAI_S3_BUCKET"),
            chave_acesso: var("ACAI_S3_CHAVE"),
            chave_secreta: var("ACAI_S3_SEGREDO"),
            endpoint: Some(var("ACAI_S3_ENDPOINT")),
        };
        enviar(&config, "backups/teste.db.gz", b"conteudo de teste").unwrap();

        let mut errada = config.clone();
        errada.chave_secreta = "errada".into();
        assert!(matches!(
            enviar(&errada, "backups/teste.db.gz", b"x"),
            Err(FalhaEnvio::Http(403))
        ));
    }
}
