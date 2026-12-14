// Situação do backup na nuvem, compartilhada entre o menu lateral e a página Backup.
import { listen } from "@tauri-apps/api/event";
import { api, EVENTO_NUVEM, type SituacaoNuvem } from "./api";

class EstadoNuvem {
  situacao = $state<SituacaoNuvem | null>(null);
  /** Relógio de 1 s para a contagem regressiva. */
  agora = $state(Date.now());

  /** Milissegundos até a próxima tentativa; `null` se não configurado. */
  get restanteMs(): number | null {
    const proxima = this.situacao?.proxima_tentativa_em;
    return proxima ? new Date(proxima).getTime() - this.agora : null;
  }

  /** A última tentativa falhou e ainda não houve sucesso depois dela. */
  get falhando(): boolean {
    return !!this.situacao?.ultimo_erro;
  }

  async atualizar() {
    try {
      this.situacao = await api.nuvemSituacao();
    } catch {
      // Mantém a última situação conhecida.
    }
  }

  iniciar() {
    void this.atualizar();
    void listen(EVENTO_NUVEM, () => this.atualizar());
    setInterval(() => (this.agora = Date.now()), 1000);
    // Rede de segurança caso algum evento se perca.
    setInterval(() => this.atualizar(), 30_000);
  }
}

export const nuvem = new EstadoNuvem();
