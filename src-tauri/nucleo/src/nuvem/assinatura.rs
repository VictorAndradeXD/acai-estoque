//! Assinatura AWS Signature Version 4, a autenticação da API S3 (que o R2 implementa).
//! Feita à mão para não trazer o SDK da AWS inteiro por causa de um único PUT.

use hmac::{Hmac, KeyInit, Mac};
use sha2::{Digest, Sha256};

pub struct Chaves<'a> {
    pub chave_acesso: &'a str,
    pub chave_secreta: &'a str,
    pub regiao: &'a str,
}

pub fn sha256_hex(dados: &[u8]) -> String {
    hex::encode(Sha256::digest(dados))
}

fn hmac(chave: &[u8], dados: &str) -> Vec<u8> {
    let mut m = <Hmac<Sha256> as KeyInit>::new_from_slice(chave).expect("HMAC aceita chave de qualquer tamanho");
    m.update(dados.as_bytes());
    m.finalize().into_bytes().to_vec()
}

/// Codifica um caminho como o S3 espera: tudo fora de `A-Z a-z 0-9 - _ . ~ /` vira `%XX`.
pub fn codificar_caminho(caminho: &str) -> String {
    let mut saida = String::with_capacity(caminho.len());
    for b in caminho.bytes() {
        if b.is_ascii_alphanumeric() || matches!(b, b'-' | b'_' | b'.' | b'~' | b'/') {
            saida.push(b as char);
        } else {
            saida.push_str(&format!("%{b:02X}"));
        }
    }
    saida
}

/// Monta o cabeçalho `Authorization`.
///
/// `cabecalhos`: nome em minúsculas e valor, incluindo `host`, `x-amz-date` e
/// `x-amz-content-sha256`. `data_hora` no formato `AAAAMMDDTHHMMSSZ`.
pub fn autorizacao(
    chaves: &Chaves,
    metodo: &str,
    caminho_codificado: &str,
    cabecalhos: &[(&str, &str)],
    hash_corpo: &str,
    data_hora: &str,
) -> String {
    let mut ordenados: Vec<(&str, &str)> = cabecalhos.to_vec();
    ordenados.sort_by(|a, b| a.0.cmp(b.0));
    let canonicos: String = ordenados
        .iter()
        .map(|(n, v)| format!("{n}:{}\n", v.trim()))
        .collect();
    let assinados = ordenados.iter().map(|(n, _)| *n).collect::<Vec<_>>().join(";");

    let requisicao_canonica =
        format!("{metodo}\n{caminho_codificado}\n\n{canonicos}\n{assinados}\n{hash_corpo}");

    let data = &data_hora[..8];
    let escopo = format!("{data}/{}/s3/aws4_request", chaves.regiao);
    let texto_a_assinar = format!(
        "AWS4-HMAC-SHA256\n{data_hora}\n{escopo}\n{}",
        sha256_hex(requisicao_canonica.as_bytes())
    );

    let k_data = hmac(format!("AWS4{}", chaves.chave_secreta).as_bytes(), data);
    let k_regiao = hmac(&k_data, chaves.regiao);
    let k_servico = hmac(&k_regiao, "s3");
    let k_assinatura = hmac(&k_servico, "aws4_request");
    let assinatura = hex::encode(hmac(&k_assinatura, &texto_a_assinar));

    format!(
        "AWS4-HMAC-SHA256 Credential={}/{escopo}, SignedHeaders={assinados}, Signature={assinatura}",
        chaves.chave_acesso
    )
}

#[cfg(test)]
mod testes {
    use super::*;

    /// Exemplo "GET Object" da documentação oficial da AWS (Signature Version 4, S3).
    #[test]
    fn confere_com_o_exemplo_da_documentacao_da_aws() {
        let chaves = Chaves {
            chave_acesso: "AKIAIOSFODNN7EXAMPLE",
            chave_secreta: "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY",
            regiao: "us-east-1",
        };
        let hash_vazio = sha256_hex(b"");
        assert_eq!(hash_vazio, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        let auth = autorizacao(
            &chaves,
            "GET",
            "/test.txt",
            &[
                ("host", "examplebucket.s3.amazonaws.com"),
                ("range", "bytes=0-9"),
                ("x-amz-content-sha256", &hash_vazio),
                ("x-amz-date", "20130524T000000Z"),
            ],
            &hash_vazio,
            "20130524T000000Z",
        );
        assert_eq!(
            auth,
            "AWS4-HMAC-SHA256 Credential=AKIAIOSFODNN7EXAMPLE/20130524/us-east-1/s3/aws4_request, \
             SignedHeaders=host;range;x-amz-content-sha256;x-amz-date, \
             Signature=f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41"
        );
    }

    #[test]
    fn codifica_caminho() {
        assert_eq!(codificar_caminho("/b/backups/acai-1.db.gz"), "/b/backups/acai-1.db.gz");
        assert_eq!(codificar_caminho("/test$file.text"), "/test%24file.text");
        assert_eq!(codificar_caminho("/a b"), "/a%20b");
    }
}
