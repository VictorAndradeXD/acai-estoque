<script lang="ts">
  import { onMount } from "svelte";
  import { api, type AppInfo } from "./lib/api";
  import IndicadorNuvem from "./lib/IndicadorNuvem.svelte";
  import { nuvem } from "./lib/nuvem.svelte";
  import Backup from "./lib/paginas/Backup.svelte";
  import EmBreve from "./lib/paginas/EmBreve.svelte";
  import Estoque from "./lib/paginas/Estoque.svelte";
  import Produtos from "./lib/paginas/Produtos.svelte";

  type Pagina = "caixa" | "produtos" | "estoque" | "relatorios" | "backup";

  const menu: { id: Pagina; rotulo: string }[] = [
    { id: "caixa", rotulo: "Caixa" },
    { id: "produtos", rotulo: "Produtos" },
    { id: "estoque", rotulo: "Estoque" },
    { id: "relatorios", rotulo: "Relatórios" },
    { id: "backup", rotulo: "Backup" },
  ];

  let pagina = $state<Pagina>("produtos");
  let info = $state<AppInfo | null>(null);

  onMount(async () => {
    nuvem.iniciar();
    try {
      info = await api.appInfo();
    } catch {
      // Só informativo; a falha real aparece na página que usar o banco.
    }
  });
</script>

<div class="layout">
  <nav>
    <div class="marca">Açaí<span>Estoque e Vendas</span></div>
    {#each menu as item (item.id)}
      <button class:ativo={pagina === item.id} onclick={() => (pagina = item.id)}>
        {item.rotulo}
      </button>
    {/each}
    <div class="espaco"></div>
    <IndicadorNuvem onclick={() => (pagina = "backup")} />
    {#if info}
      <div class="versao">v{info.versao}</div>
    {/if}
  </nav>

  <main>
    {#if pagina === "caixa"}
      <EmBreve
        titulo="Caixa"
        descricao="Abertura e fechamento de caixa e registro de vendas (por peso ou por unidade, com várias formas de pagamento). Próxima etapa."
      />
    {:else if pagina === "produtos"}
      <Produtos />
    {:else if pagina === "estoque"}
      <Estoque />
    {:else if pagina === "relatorios"}
      <EmBreve
        titulo="Relatórios"
        descricao="Vendas por dia e por período, produtos mais vendidos e estoque baixo. Depende do caixa."
      />
    {:else if pagina === "backup"}
      <Backup pastaDados={info?.pasta_dados ?? null} />
    {/if}
  </main>
</div>

<style>
  .layout { display: grid; grid-template-columns: 220px 1fr; height: 100%; }
  nav {
    background: var(--roxo);
    color: var(--branco);
    display: flex;
    flex-direction: column;
    gap: 0.25rem;
    padding: 1rem 0.75rem;
  }
  .marca { font-size: 1.5rem; font-weight: 700; padding: 0.25rem 0.75rem 1.25rem; }
  .marca span { display: block; font-size: 0.85rem; font-weight: 400; opacity: 0.8; }
  nav button {
    text-align: left;
    background: transparent;
    border: none;
    color: var(--branco);
    font-size: 1.05rem;
    padding: 0.65rem 0.75rem;
  }
  nav button:hover:not(:disabled) { background: rgba(255, 255, 255, 0.1); }
  nav button.ativo { background: var(--branco); color: var(--roxo); font-weight: 600; }
  .espaco { flex: 1; }
  .versao { font-size: 0.8rem; opacity: 0.7; padding: 0 0.75rem; }
  main { overflow: auto; padding: 1.5rem 2rem; }
</style>
