<script lang="ts">
  import { formatarContagem, formatarHaQuanto } from "./formato";
  import { nuvem } from "./nuvem.svelte";

  let { onclick }: { onclick: () => void } = $props();

  let s = $derived(nuvem.situacao);
  let restante = $derived(nuvem.restanteMs);
</script>

{#if s}
  <button class="indicador" class:alerta={nuvem.falhando} class:inativo={!s.configurado} {onclick}>
    <span class="titulo">Backup na nuvem</span>
    {#if !s.configurado}
      <span>Não configurado</span>
    {:else if s.enviando}
      <span>Enviando…</span>
    {:else if nuvem.falhando}
      <span>Sem backup: {s.ultimo_erro?.startsWith("Sem conexão") ? "sem internet" : "erro"}</span>
      <span class="contagem">
        {restante !== null && restante > 0 ? `Nova tentativa em ${formatarContagem(restante)}` : "Tentando…"}
      </span>
    {:else}
      {#if s.ultimo_sucesso_em}<span>Feito {formatarHaQuanto(s.ultimo_sucesso_em, nuvem.agora)}</span>{/if}
      <span class="contagem">
        {restante !== null && restante > 0 ? `Próximo em ${formatarContagem(restante)}` : "Enviando em instantes…"}
      </span>
    {/if}
  </button>
{/if}

<style>
  .indicador {
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 0.1rem;
    text-align: left;
    width: 100%;
    background: rgba(255, 255, 255, 0.08);
    border: 1px solid rgba(255, 255, 255, 0.15);
    color: var(--branco);
    font-size: 0.85rem;
    padding: 0.6rem 0.75rem;
    margin-bottom: 0.75rem;
  }
  .indicador:hover:not(:disabled) { background: rgba(255, 255, 255, 0.15); }
  .indicador.alerta { background: var(--amarelo-claro); color: var(--amarelo); border-color: transparent; }
  .indicador.alerta:hover:not(:disabled) { background: #ffeab0; }
  .indicador.inativo { opacity: 0.75; }
  .titulo { font-weight: 700; }
  .contagem { font-variant-numeric: tabular-nums; }
</style>
