import type { TipoVenda } from "./api";

const reais = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

export function formatarReais(centavos: number): string {
  return reais.format(centavos / 100);
}

/** Lê "12,50", "R$ 1.234,5" ou "12.5" e devolve centavos; `null` se inválido. */
export function lerReais(texto: string): number | null {
  let t = texto.replace(/R\$|\s/g, "");
  if (t === "") return null;
  // Com vírgula, o ponto é separador de milhar (padrão brasileiro).
  if (t.includes(",")) t = t.replace(/\./g, "").replace(",", ".");
  if (!/^\d+(\.\d{0,2})?$/.test(t)) return null;
  return Math.round(Number(t) * 100);
}

/** Centavos para o texto de um campo de edição: 1250 -> "12,50". */
export function centavosParaCampo(centavos: number): string {
  return (centavos / 100).toFixed(2).replace(".", ",");
}

/** Quantidade interna (gramas ou unidades) para exibição. */
export function formatarQuantidade(quantidade: number, venda: TipoVenda): string {
  if (venda === "peso") {
    const kg = quantidade / 1000;
    return `${kg.toLocaleString("pt-BR", { minimumFractionDigits: 3, maximumFractionDigits: 3 })} kg`;
  }
  return `${quantidade.toLocaleString("pt-BR")} un`;
}

/** Peso digitado em kg ("0,385") vira gramas; unidade vira inteiro. `null` se inválido. */
export function lerQuantidade(texto: string, venda: TipoVenda): number | null {
  let t = texto.replace(/\s|kg|un/gi, "");
  if (t === "") return null;
  if (venda === "unidade") return /^\d+$/.test(t) ? Number(t) : null;
  if (t.includes(",")) t = t.replace(/\./g, "").replace(",", ".");
  if (!/^\d+(\.\d{0,3})?$/.test(t)) return null;
  return Math.round(Number(t) * 1000);
}

/** Quantidade interna para o texto de um campo de edição. */
export function quantidadeParaCampo(quantidade: number, venda: TipoVenda): string {
  return venda === "peso" ? (quantidade / 1000).toFixed(3).replace(".", ",") : String(quantidade);
}

/** Data UTC do banco para o horário local, ex.: "14/12/2026 15:30". */
export function formatarDataHora(iso: string): string {
  return new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });
}

export function formatarBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toLocaleString("pt-BR", { maximumFractionDigits: 1 })} KB`;
  return `${(bytes / 1024 / 1024).toLocaleString("pt-BR", { maximumFractionDigits: 1 })} MB`;
}
