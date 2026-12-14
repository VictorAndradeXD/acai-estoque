use rusqlite::{Connection, params};
use serde::{Deserialize, Serialize};

use crate::{Erro, Resultado, produtos};

/// Lançamentos manuais. Vendas e cancelamentos movimentam o estoque pelo caixa.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum TipoLancamento {
    /// Mercadoria que chegou. `quantidade` é o que entrou.
    Entrada,
    /// Mercadoria perdida (venceu, derreteu, caiu). `quantidade` é o que saiu.
    Perda,
    /// Contagem física. `quantidade` é o total contado; o sistema lança a diferença.
    Ajuste,
}

#[derive(Debug, Clone, Deserialize)]
pub struct Lancamento {
    pub produto_id: i64,
    pub tipo: TipoLancamento,
    /// Sempre positiva (ou zero no ajuste), na unidade do produto: gramas ou unidades.
    pub quantidade: i64,
    /// Custo total da entrada, opcional.
    pub custo_centavos: Option<i64>,
    pub observacao: Option<String>,
}

#[derive(Debug, Clone, Serialize)]
pub struct Movimentacao {
    pub id: i64,
    pub produto_id: i64,
    pub produto_nome: String,
    pub venda: produtos::TipoVenda,
    pub tipo: String,
    pub quantidade: i64,
    pub custo_centavos: Option<i64>,
    pub venda_id: Option<i64>,
    pub observacao: Option<String>,
    pub criado_em: String,
}

pub fn saldo(conn: &Connection, produto_id: i64) -> Resultado<i64> {
    Ok(conn.query_row(
        "SELECT saldo FROM estoque_saldos WHERE produto_id = ?1",
        [produto_id],
        |r| r.get(0),
    )?)
}

/// Registra o lançamento e devolve o saldo novo.
pub fn lancar(conn: &Connection, l: Lancamento) -> Resultado<i64> {
    let tx = conn.unchecked_transaction()?;

    let produto = produtos::buscar(&tx, l.produto_id)?;
    if !produto.controla_estoque {
        return Err(Erro::validacao(format!(
            "O produto \"{}\" não controla estoque.",
            produto.nome
        )));
    }
    if l.quantidade < 0 {
        return Err(Erro::validacao("A quantidade não pode ser negativa."));
    }
    if l.custo_centavos.is_some_and(|c| c < 0) {
        return Err(Erro::validacao("O custo não pode ser negativo."));
    }

    let (tipo, delta) = match l.tipo {
        TipoLancamento::Entrada | TipoLancamento::Perda if l.quantidade == 0 => {
            return Err(Erro::validacao("Informe uma quantidade maior que zero."));
        }
        TipoLancamento::Entrada => ("entrada", l.quantidade),
        TipoLancamento::Perda => ("perda", -l.quantidade),
        TipoLancamento::Ajuste => {
            let diferenca = l.quantidade - produto.saldo;
            if diferenca == 0 {
                return Err(Erro::validacao(
                    "A contagem bate com o saldo atual; nada a ajustar.",
                ));
            }
            ("ajuste", diferenca)
        }
    };
    let custo = if l.tipo == TipoLancamento::Entrada {
        l.custo_centavos
    } else {
        None
    };
    let observacao = l
        .observacao
        .map(|o| o.trim().to_string())
        .filter(|o| !o.is_empty());

    tx.execute(
        "INSERT INTO movimentacoes_estoque (produto_id, tipo, quantidade, custo_centavos, observacao)
         VALUES (?1, ?2, ?3, ?4, ?5)",
        params![l.produto_id, tipo, delta, custo, observacao],
    )?;
    let novo = saldo(&tx, l.produto_id)?;
    tx.commit()?;
    Ok(novo)
}

/// Movimentações mais recentes primeiro, de um produto ou de todos.
pub fn historico(
    conn: &Connection,
    produto_id: Option<i64>,
    limite: i64,
) -> Resultado<Vec<Movimentacao>> {
    let mut stmt = conn.prepare(
        "SELECT m.id, m.produto_id, p.nome, p.venda, m.tipo, m.quantidade, m.custo_centavos,
                m.venda_id, m.observacao, m.criado_em
         FROM movimentacoes_estoque m
         JOIN produtos p ON p.id = m.produto_id
         WHERE ?1 IS NULL OR m.produto_id = ?1
         ORDER BY m.id DESC
         LIMIT ?2",
    )?;
    let linhas = stmt
        .query_map(params![produto_id, limite], |r| {
            Ok(Movimentacao {
                id: r.get(0)?,
                produto_id: r.get(1)?,
                produto_nome: r.get(2)?,
                venda: if r.get::<_, String>(3)? == "peso" {
                    produtos::TipoVenda::Peso
                } else {
                    produtos::TipoVenda::Unidade
                },
                tipo: r.get(4)?,
                quantidade: r.get(5)?,
                custo_centavos: r.get(6)?,
                venda_id: r.get(7)?,
                observacao: r.get(8)?,
                criado_em: r.get(9)?,
            })
        })?
        .collect::<rusqlite::Result<Vec<_>>>()?;
    Ok(linhas)
}

#[cfg(test)]
mod testes {
    use super::*;
    use crate::banco::abrir_em_memoria;
    use crate::produtos::testes::acai_kg;

    fn lanc(produto_id: i64, tipo: TipoLancamento, quantidade: i64) -> Lancamento {
        Lancamento {
            produto_id,
            tipo,
            quantidade,
            custo_centavos: None,
            observacao: None,
        }
    }

    #[test]
    fn entrada_perda_e_ajuste_movimentam_o_saldo() {
        let conn = abrir_em_memoria().unwrap();
        let acai = produtos::salvar(&conn, acai_kg()).unwrap();

        let mut entrada = lanc(acai.id, TipoLancamento::Entrada, 10_000);
        entrada.custo_centavos = Some(18_000);
        assert_eq!(lancar(&conn, entrada).unwrap(), 10_000);
        assert_eq!(lancar(&conn, lanc(acai.id, TipoLancamento::Perda, 500)).unwrap(), 9_500);
        // Contou 9,2 kg: o sistema lança -300 g.
        assert_eq!(lancar(&conn, lanc(acai.id, TipoLancamento::Ajuste, 9_200)).unwrap(), 9_200);

        let h = historico(&conn, Some(acai.id), 10).unwrap();
        let quantidades: Vec<_> = h.iter().map(|m| (m.tipo.as_str(), m.quantidade)).collect();
        assert_eq!(quantidades, [("ajuste", -300), ("perda", -500), ("entrada", 10_000)]);
        assert_eq!(h[2].custo_centavos, Some(18_000));
    }

    #[test]
    fn recusa_lancamentos_invalidos() {
        let conn = abrir_em_memoria().unwrap();
        let acai = produtos::salvar(&conn, acai_kg()).unwrap();

        for l in [
            lanc(acai.id, TipoLancamento::Entrada, 0),
            lanc(acai.id, TipoLancamento::Perda, -1),
            lanc(acai.id, TipoLancamento::Ajuste, 0), // saldo já é zero
        ] {
            assert!(matches!(lancar(&conn, l), Err(Erro::Validacao(_))));
        }
        assert!(matches!(
            lancar(&conn, lanc(999, TipoLancamento::Entrada, 1)),
            Err(Erro::NaoEncontrado)
        ));

        let mut sem_estoque = acai_kg();
        sem_estoque.nome = "Taxa de entrega".into();
        sem_estoque.controla_estoque = false;
        let taxa = produtos::salvar(&conn, sem_estoque).unwrap();
        assert!(matches!(
            lancar(&conn, lanc(taxa.id, TipoLancamento::Entrada, 1)),
            Err(Erro::Validacao(_))
        ));
        assert!(historico(&conn, None, 10).unwrap().is_empty());
    }
}
