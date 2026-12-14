-- Histórico das tentativas de envio do backup para a nuvem (Cloudflare R2).
-- A próxima tentativa é calculada a partir daqui, então sobrevive a reinícios do app.
CREATE TABLE envios_nuvem (
  id            INTEGER PRIMARY KEY,
  -- UTC, formato fixo 'AAAA-MM-DDTHH:MM:SS.mmmZ' (ordem alfabética = cronológica).
  tentado_em    TEXT    NOT NULL,
  sucesso       INTEGER NOT NULL CHECK (sucesso IN (0, 1)),
  objeto        TEXT,
  tamanho_bytes INTEGER,
  erro          TEXT,
  CHECK ((sucesso = 1 AND objeto IS NOT NULL) OR (sucesso = 0 AND erro IS NOT NULL))
) STRICT;

CREATE INDEX envios_nuvem_sucesso ON envios_nuvem (sucesso, tentado_em);
