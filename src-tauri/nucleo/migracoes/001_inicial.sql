-- Convenções:
--   * Dinheiro sempre em centavos (INTEGER). Nunca REAL.
--   * Produto vendido por 'peso': preço por kg e quantidades em GRAMAS.
--     Produto vendido por 'unidade': preço por unidade e quantidades em UNIDADES.
--   * Datas em UTC, texto ISO-8601. Converter com 'localtime' nos relatórios.
--   * Estoque é um registro de movimentações; o saldo é a soma delas.

CREATE TABLE produtos (
  id                INTEGER PRIMARY KEY,
  nome              TEXT    NOT NULL CHECK (length(trim(nome)) > 0),
  -- Nome em minúsculas e com espaços normalizados (calculado no Rust, que entende
  -- acentos; o NOCASE do SQLite só ignora caixa em ASCII).
  nome_chave        TEXT    NOT NULL,
  venda             TEXT    NOT NULL CHECK (venda IN ('peso', 'unidade')),
  preco_centavos    INTEGER NOT NULL CHECK (preco_centavos >= 0),
  controla_estoque  INTEGER NOT NULL DEFAULT 1 CHECK (controla_estoque IN (0, 1)),
  estoque_minimo    INTEGER NOT NULL DEFAULT 0 CHECK (estoque_minimo >= 0),
  codigo_barras     TEXT,
  -- Dados fiscais opcionais, para uma futura emissão de NFC-e.
  ncm               TEXT CHECK (ncm IS NULL OR (length(ncm) = 8 AND ncm NOT GLOB '*[^0-9]*')),
  cfop              TEXT CHECK (cfop IS NULL OR (length(cfop) = 4 AND cfop NOT GLOB '*[^0-9]*')),
  ativo             INTEGER NOT NULL DEFAULT 1 CHECK (ativo IN (0, 1)),
  criado_em         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  atualizado_em     TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
) STRICT;

CREATE UNIQUE INDEX produtos_nome_ativo ON produtos (nome_chave) WHERE ativo = 1;
CREATE UNIQUE INDEX produtos_codigo_barras ON produtos (codigo_barras) WHERE codigo_barras IS NOT NULL;

-- Sessão de caixa: abertura com fundo de troco, fechamento com valor contado.
CREATE TABLE caixas (
  id                          INTEGER PRIMARY KEY,
  aberto_em                   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  fechado_em                  TEXT,
  abertura_centavos           INTEGER NOT NULL DEFAULT 0 CHECK (abertura_centavos >= 0),
  fechamento_contado_centavos INTEGER CHECK (fechamento_contado_centavos >= 0),
  observacao                  TEXT
) STRICT;

-- No máximo um caixa aberto por vez.
CREATE UNIQUE INDEX caixas_um_aberto ON caixas ((fechado_em IS NULL)) WHERE fechado_em IS NULL;

CREATE TABLE vendas (
  id                  INTEGER PRIMARY KEY,
  caixa_id            INTEGER NOT NULL REFERENCES caixas (id),
  criado_em           TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  subtotal_centavos   INTEGER NOT NULL CHECK (subtotal_centavos >= 0),
  desconto_centavos   INTEGER NOT NULL DEFAULT 0 CHECK (desconto_centavos >= 0),
  total_centavos      INTEGER NOT NULL,
  cpf_cliente         TEXT,
  cancelada_em        TEXT,
  motivo_cancelamento TEXT,
  CHECK (total_centavos = subtotal_centavos - desconto_centavos AND total_centavos >= 0)
) STRICT;

CREATE INDEX vendas_criado_em ON vendas (criado_em);
CREATE INDEX vendas_caixa ON vendas (caixa_id);

CREATE TABLE venda_itens (
  id             INTEGER PRIMARY KEY,
  venda_id       INTEGER NOT NULL REFERENCES vendas (id) ON DELETE CASCADE,
  produto_id     INTEGER NOT NULL REFERENCES produtos (id),
  quantidade     INTEGER NOT NULL CHECK (quantidade > 0),
  -- Preço do produto no momento da venda (o cadastro pode mudar depois).
  preco_centavos INTEGER NOT NULL CHECK (preco_centavos >= 0),
  total_centavos INTEGER NOT NULL CHECK (total_centavos >= 0)
) STRICT;

CREATE INDEX venda_itens_venda ON venda_itens (venda_id);
CREATE INDEX venda_itens_produto ON venda_itens (produto_id);

-- Uma venda pode ser paga com mais de uma forma (ex.: parte Pix, parte dinheiro).
CREATE TABLE venda_pagamentos (
  id             INTEGER PRIMARY KEY,
  venda_id       INTEGER NOT NULL REFERENCES vendas (id) ON DELETE CASCADE,
  forma          TEXT    NOT NULL CHECK (forma IN ('dinheiro', 'pix', 'debito', 'credito')),
  valor_centavos INTEGER NOT NULL CHECK (valor_centavos > 0),
  troco_centavos INTEGER NOT NULL DEFAULT 0 CHECK (troco_centavos >= 0)
) STRICT;

CREATE INDEX venda_pagamentos_venda ON venda_pagamentos (venda_id);

CREATE TABLE movimentacoes_estoque (
  id             INTEGER PRIMARY KEY,
  produto_id     INTEGER NOT NULL REFERENCES produtos (id),
  tipo           TEXT    NOT NULL CHECK (tipo IN ('entrada', 'venda', 'perda', 'ajuste', 'cancelamento')),
  -- Com sinal: positivo entra, negativo sai.
  quantidade     INTEGER NOT NULL,
  -- Custo total pago numa entrada (para calcular margem depois).
  custo_centavos INTEGER CHECK (custo_centavos >= 0),
  venda_id       INTEGER REFERENCES vendas (id),
  observacao     TEXT,
  criado_em      TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  CHECK (
    (tipo IN ('entrada', 'cancelamento') AND quantidade > 0) OR
    (tipo IN ('venda', 'perda') AND quantidade < 0) OR
    (tipo = 'ajuste' AND quantidade <> 0)
  )
) STRICT;

CREATE INDEX movimentacoes_produto ON movimentacoes_estoque (produto_id, criado_em);
CREATE INDEX movimentacoes_venda ON movimentacoes_estoque (venda_id) WHERE venda_id IS NOT NULL;

CREATE VIEW estoque_saldos AS
SELECT p.id AS produto_id, COALESCE(SUM(m.quantidade), 0) AS saldo
FROM produtos p
LEFT JOIN movimentacoes_estoque m ON m.produto_id = p.id
GROUP BY p.id;
