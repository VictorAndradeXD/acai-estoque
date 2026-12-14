// Ponte tipada com os comandos Rust (src-tauri/src/comandos.rs).
// Os nomes dos argumentos vão em camelCase: o Tauri converte para snake_case.
import { invoke } from "@tauri-apps/api/core";

export type TipoVenda = "peso" | "unidade";
export type TipoLancamento = "entrada" | "perda" | "ajuste";

export interface Produto {
  id: number;
  nome: string;
  venda: TipoVenda;
  preco_centavos: number;
  controla_estoque: boolean;
  estoque_minimo: number;
  codigo_barras: string | null;
  ncm: string | null;
  cfop: string | null;
  ativo: boolean;
  saldo: number;
}

export interface DadosProduto {
  id: number | null;
  nome: string;
  venda: TipoVenda;
  preco_centavos: number;
  controla_estoque: boolean;
  estoque_minimo: number;
  codigo_barras: string | null;
  ncm: string | null;
  cfop: string | null;
}

export interface Lancamento {
  produto_id: number;
  tipo: TipoLancamento;
  quantidade: number;
  custo_centavos: number | null;
  observacao: string | null;
}

export interface Movimentacao {
  id: number;
  produto_id: number;
  produto_nome: string;
  venda: TipoVenda;
  tipo: "entrada" | "venda" | "perda" | "ajuste" | "cancelamento";
  quantidade: number;
  custo_centavos: number | null;
  venda_id: number | null;
  observacao: string | null;
  criado_em: string;
}

export interface ArquivoBackup {
  nome: string;
  caminho: string;
  tamanho_bytes: number;
}

export interface SituacaoNuvem {
  configurado: boolean;
  enviando: boolean;
  ultimo_sucesso_em: string | null;
  ultimo_objeto: string | null;
  ultima_falha_em: string | null;
  ultimo_erro: string | null;
  proxima_tentativa_em: string | null;
}

export interface ConfigNuvem {
  conta_id: string;
  bucket: string;
  chave_acesso: string;
  chave_secreta_definida: boolean;
}

export interface DadosConfigNuvem {
  conta_id: string;
  bucket: string;
  chave_acesso: string;
  /** Vazio mantém a chave já salva. */
  chave_secreta: string | null;
}

export interface AppInfo {
  versao: string;
  versao_schema: number;
  pasta_dados: string;
}

export const api = {
  appInfo: () => invoke<AppInfo>("app_info"),
  produtosListar: (incluirInativos = false) =>
    invoke<Produto[]>("produtos_listar", { incluirInativos }),
  produtoSalvar: (dados: DadosProduto) => invoke<Produto>("produto_salvar", { dados }),
  produtoDefinirAtivo: (id: number, ativo: boolean) =>
    invoke<void>("produto_definir_ativo", { id, ativo }),
  estoqueLancar: (lancamento: Lancamento) => invoke<number>("estoque_lancar", { lancamento }),
  estoqueHistorico: (produtoId: number | null = null) =>
    invoke<Movimentacao[]>("estoque_historico", { produtoId }),
  backupCriarLocal: () => invoke<string>("backup_criar_local"),
  backupListarLocais: () => invoke<ArquivoBackup[]>("backup_listar_locais"),
  nuvemSituacao: () => invoke<SituacaoNuvem>("nuvem_situacao"),
  nuvemConfig: () => invoke<ConfigNuvem | null>("nuvem_config"),
  nuvemSalvarConfig: (dados: DadosConfigNuvem) => invoke<ConfigNuvem>("nuvem_salvar_config", { dados }),
  nuvemRemoverConfig: () => invoke<void>("nuvem_remover_config"),
  nuvemEnviarAgora: () => invoke<void>("nuvem_enviar_agora"),
};

/** Evento emitido pelo Rust quando a situação do backup na nuvem muda. */
export const EVENTO_NUVEM = "backup-nuvem";

/** O Rust devolve o erro como texto; outros erros viram mensagem genérica. */
export function mensagemDeErro(e: unknown): string {
  if (typeof e === "string") return e;
  if (e instanceof Error) return e.message;
  return "Erro inesperado.";
}
