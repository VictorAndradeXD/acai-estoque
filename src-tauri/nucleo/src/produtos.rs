use rusqlite::{Connection, OptionalExtension, Row, params};
use serde::{Deserialize, Serialize};

use crate::erro::violou_unicidade;
use crate::{Erro, Resultado};

/// Como o produto é vendido, o que define a unidade das quantidades.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum TipoVenda {
    /// Preço por kg; quantidades em gramas.
    Peso,
    /// Preço por unidade; quantidades em unidades.
    Unidade,
}

impl TipoVenda {
    fn como_str(self) -> &'static str {
        match self {
            TipoVenda::Peso => "peso",
            TipoVenda::Unidade => "unidade",
        }
    }

    fn de_str(s: &str) -> rusqlite::Result<Self> {
        match s {
            "peso" => Ok(TipoVenda::Peso),
            "unidade" => Ok(TipoVenda::Unidade),
            outro => Err(rusqlite::Error::InvalidColumnType(
                0,
                format!("tipo de venda desconhecido: {outro}"),
                rusqlite::types::Type::Text,
            )),
        }
    }
}

/// Valor em centavos de `quantidade` de um produto com `preco_centavos`.
/// Para peso, arredonda meio centavo para cima (ex.: 385 g a R$ 59,90/kg = R$ 23,06).
pub fn valor_centavos(venda: TipoVenda, preco_centavos: i64, quantidade: i64) -> i64 {
    match venda {
        TipoVenda::Unidade => preco_centavos * quantidade,
        TipoVenda::Peso => (preco_centavos * quantidade + 500) / 1000,
    }
}

#[derive(Debug, Clone, Serialize)]
pub struct Produto {
    pub id: i64,
    pub nome: String,
    pub venda: TipoVenda,
    pub preco_centavos: i64,
    pub controla_estoque: bool,
    pub estoque_minimo: i64,
    pub codigo_barras: Option<String>,
    pub ncm: Option<String>,
    pub cfop: Option<String>,
    pub ativo: bool,
    pub saldo: i64,
}

/// Dados vindos do formulário. Sem `id` cria; com `id` atualiza.
#[derive(Debug, Clone, Deserialize)]
pub struct DadosProduto {
    pub id: Option<i64>,
    pub nome: String,
    pub venda: TipoVenda,
    pub preco_centavos: i64,
    pub controla_estoque: bool,
    pub estoque_minimo: i64,
    pub codigo_barras: Option<String>,
    pub ncm: Option<String>,
    pub cfop: Option<String>,
}

const SELECT: &str = "
    SELECT p.id, p.nome, p.venda, p.preco_centavos, p.controla_estoque, p.estoque_minimo,
           p.codigo_barras, p.ncm, p.cfop, p.ativo, s.saldo
    FROM produtos p
    JOIN estoque_saldos s ON s.produto_id = p.id";

fn de_linha(r: &Row) -> rusqlite::Result<Produto> {
    Ok(Produto {
        id: r.get(0)?,
        nome: r.get(1)?,
        venda: TipoVenda::de_str(&r.get::<_, String>(2)?)?,
        preco_centavos: r.get(3)?,
        controla_estoque: r.get(4)?,
        estoque_minimo: r.get(5)?,
        codigo_barras: r.get(6)?,
        ncm: r.get(7)?,
        cfop: r.get(8)?,
        ativo: r.get(9)?,
        saldo: r.get(10)?,
    })
}

pub fn listar(conn: &Connection, incluir_inativos: bool) -> Resultado<Vec<Produto>> {
    let sql = format!(
        "{SELECT} WHERE p.ativo = 1 OR ?1 ORDER BY p.ativo DESC, p.nome_chave"
    );
    let mut stmt = conn.prepare(&sql)?;
    let produtos = stmt
        .query_map([incluir_inativos], de_linha)?
        .collect::<rusqlite::Result<Vec<_>>>()?;
    Ok(produtos)
}

pub fn buscar(conn: &Connection, id: i64) -> Resultado<Produto> {
    conn.query_row(&format!("{SELECT} WHERE p.id = ?1"), [id], de_linha)
        .optional()?
        .ok_or(Erro::NaoEncontrado)
}

/// Texto vazio vira `None`; o resto perde espaços nas pontas.
fn opcional(texto: Option<String>) -> Option<String> {
    texto
        .map(|t| t.trim().to_string())
        .filter(|t| !t.is_empty())
}

fn so_digitos(valor: &Option<String>, tamanho: usize, campo: &str) -> Resultado<()> {
    match valor {
        Some(v) if v.len() != tamanho || !v.bytes().all(|b| b.is_ascii_digit()) => Err(
            Erro::validacao(format!("{campo} deve ter {tamanho} dígitos, só números.")),
        ),
        _ => Ok(()),
    }
}

/// "  Açaí   Tradicional " -> "açaí tradicional".
fn chave_do_nome(nome: &str) -> String {
    nome.split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
        .to_lowercase()
}

pub fn salvar(conn: &Connection, dados: DadosProduto) -> Resultado<Produto> {
    let nome = dados.nome.split_whitespace().collect::<Vec<_>>().join(" ");
    let nome_chave = chave_do_nome(&nome);
    if nome.is_empty() {
        return Err(Erro::validacao("Informe o nome do produto."));
    }
    if dados.preco_centavos < 0 {
        return Err(Erro::validacao("O preço não pode ser negativo."));
    }
    if dados.estoque_minimo < 0 {
        return Err(Erro::validacao("O estoque mínimo não pode ser negativo."));
    }
    let codigo_barras = opcional(dados.codigo_barras);
    let ncm = opcional(dados.ncm);
    let cfop = opcional(dados.cfop);
    so_digitos(&ncm, 8, "O NCM")?;
    so_digitos(&cfop, 4, "O CFOP")?;

    let resultado = match dados.id {
        None => conn
            .execute(
                "INSERT INTO produtos (nome, nome_chave, venda, preco_centavos, controla_estoque,
                                       estoque_minimo, codigo_barras, ncm, cfop)
                 VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9)",
                params![
                    nome,
                    nome_chave,
                    dados.venda.como_str(),
                    dados.preco_centavos,
                    dados.controla_estoque,
                    dados.estoque_minimo,
                    codigo_barras,
                    ncm,
                    cfop
                ],
            )
            .map(|_| conn.last_insert_rowid()),
        Some(id) => conn
            .execute(
                "UPDATE produtos
                 SET nome = ?2, nome_chave = ?3, venda = ?4, preco_centavos = ?5,
                     controla_estoque = ?6, estoque_minimo = ?7, codigo_barras = ?8,
                     ncm = ?9, cfop = ?10,
                     atualizado_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
                 WHERE id = ?1",
                params![
                    id,
                    nome,
                    nome_chave,
                    dados.venda.como_str(),
                    dados.preco_centavos,
                    dados.controla_estoque,
                    dados.estoque_minimo,
                    codigo_barras,
                    ncm,
                    cfop
                ],
            )
            .map(|alteradas| if alteradas == 0 { -1 } else { id }),
    };

    match resultado {
        Ok(-1) => Err(Erro::NaoEncontrado),
        Ok(id) => buscar(conn, id),
        Err(e) if violou_unicidade(&e) => Err(Erro::validacao(
            "Já existe um produto ativo com esse nome ou com esse código de barras.",
        )),
        Err(e) => Err(e.into()),
    }
}

/// Desativar esconde o produto do caixa sem apagar o histórico de vendas.
pub fn definir_ativo(conn: &Connection, id: i64, ativo: bool) -> Resultado<()> {
    let alteradas = conn
        .execute(
            "UPDATE produtos SET ativo = ?2, atualizado_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
             WHERE id = ?1",
            params![id, ativo],
        )
        .map_err(|e| {
            if violou_unicidade(&e) {
                Erro::validacao("Já existe outro produto ativo com esse nome.")
            } else {
                e.into()
            }
        })?;
    if alteradas == 0 {
        return Err(Erro::NaoEncontrado);
    }
    Ok(())
}

#[cfg(test)]
pub(crate) mod testes {
    use super::*;
    use crate::banco::abrir_em_memoria;

    pub(crate) fn acai_kg() -> DadosProduto {
        DadosProduto {
            id: None,
            nome: "Açaí tradicional".into(),
            venda: TipoVenda::Peso,
            preco_centavos: 5990,
            controla_estoque: true,
            estoque_minimo: 2000,
            codigo_barras: None,
            ncm: None,
            cfop: None,
        }
    }

    #[test]
    fn calcula_valor_por_peso_e_por_unidade() {
        assert_eq!(valor_centavos(TipoVenda::Peso, 5990, 385), 2306);
        assert_eq!(valor_centavos(TipoVenda::Peso, 5990, 1000), 5990);
        assert_eq!(valor_centavos(TipoVenda::Peso, 1000, 0), 0);
        assert_eq!(valor_centavos(TipoVenda::Unidade, 300, 3), 900);
    }

    #[test]
    fn cria_lista_e_atualiza() {
        let conn = abrir_em_memoria().unwrap();
        let criado = salvar(&conn, acai_kg()).unwrap();
        assert_eq!(criado.saldo, 0);
        assert!(criado.ativo);

        let mut dados = acai_kg();
        dados.id = Some(criado.id);
        dados.preco_centavos = 6490;
        dados.ncm = Some(" 20079990 ".into());
        dados.codigo_barras = Some("   ".into());
        let atualizado = salvar(&conn, dados).unwrap();
        assert_eq!(atualizado.preco_centavos, 6490);
        assert_eq!(atualizado.ncm.as_deref(), Some("20079990"));
        assert_eq!(atualizado.codigo_barras, None);

        assert_eq!(listar(&conn, false).unwrap().len(), 1);
    }

    #[test]
    fn recusa_nome_repetido_entre_ativos() {
        let conn = abrir_em_memoria().unwrap();
        let primeiro = salvar(&conn, acai_kg()).unwrap();

        // Mesmo nome com outra caixa (inclusive nos acentos) e espaços sobrando.
        let mut repetido = acai_kg();
        repetido.nome = "  AÇAÍ   Tradicional ".into();
        assert!(matches!(salvar(&conn, repetido), Err(Erro::Validacao(_))));

        // Desativado, o nome fica livre de novo.
        definir_ativo(&conn, primeiro.id, false).unwrap();
        let segundo = salvar(&conn, acai_kg()).unwrap();
        assert_eq!(segundo.nome, "Açaí tradicional");
        assert_eq!(listar(&conn, false).unwrap().len(), 1);
        assert_eq!(listar(&conn, true).unwrap().len(), 2);

        // Reativar o antigo colidiria com o novo.
        assert!(matches!(
            definir_ativo(&conn, primeiro.id, true),
            Err(Erro::Validacao(_))
        ));
    }

    #[test]
    fn valida_campos() {
        let conn = abrir_em_memoria().unwrap();
        let mut sem_nome = acai_kg();
        sem_nome.nome = "  ".into();
        assert!(matches!(salvar(&conn, sem_nome), Err(Erro::Validacao(_))));

        let mut ncm_ruim = acai_kg();
        ncm_ruim.ncm = Some("2007.99".into());
        assert!(matches!(salvar(&conn, ncm_ruim), Err(Erro::Validacao(_))));

        let mut inexistente = acai_kg();
        inexistente.id = Some(42);
        assert!(matches!(salvar(&conn, inexistente), Err(Erro::NaoEncontrado)));
    }
}
