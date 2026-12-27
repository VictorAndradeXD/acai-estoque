-- Venda passada: registrada depois, com a data em que aconteceu (criado_em).
-- lancada_em guarda quando ela foi digitada. NULL = registrada na hora.
ALTER TABLE vendas ADD COLUMN lancada_em TEXT;