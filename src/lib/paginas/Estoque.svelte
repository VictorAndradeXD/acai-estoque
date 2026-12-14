<script lang="ts">
  import { onMount } from "svelte";
  import { api, mensagemDeErro, type Movimentacao, type Produto, type TipoLancamento } from "../api";
  import { formatarDataHora, formatarQuantidade, formatarReais, lerQuantidade, lerReais } from "../formato";

  const rotulosTipo: Record<Movimentacao["tipo"], string> = {
    entrada: "Entrada",
    venda: "Venda",
    perda: "Perda",
    ajuste: "Ajuste",
    cancelamento: "Cancelamento",
  };

  let produtos = $state<Produto[]>([]);
  let historico = $state<Movimentacao[]>([]);
  let filtroProduto = $state<number | null>(null);

  let produtoId = $state<number | null>(null);
  let tipo = $state<TipoLancamento>("entrada");
  let quantidade = $state("");
  let custo = $state("");
  let observacao = $state("");

  let erro = $state("");
  let sucesso = $state("");
  let salvando = $state(false);

  let produto = $derived(produtos.find((p) => p.id === produtoId) ?? null);
  let unidade = $derived(produto?.venda === "unidade" ? "un" : "kg");

  async function carregar() {
    try {
      const todos = await api.produtosListar(false);
      produtos = todos.filter((p) => p.controla_estoque);
      historico = await api.estoqueHistorico(filtroProduto);
      erro = "";
    } catch (e) {
      erro = mensagemDeErro(e);
    }
  }

  onMount(carregar);

  async function lancar(evento: SubmitEvent) {
    evento.preventDefault();
    if (!produto) {
      erro = "Escolha o produto.";
      return;
    }
    const qtd = lerQuantidade(quantidade, produto.venda);
    if (qtd === null) {
      erro = produto.venda === "peso" ? "Quantidade inválida. Use kg, por exemplo 10 ou 0,500." : "A quantidade deve ser um número inteiro.";
      return;
    }
    let custoCentavos: number | null = null;
    if (tipo === "entrada" && custo.trim() !== "") {
      custoCentavos = lerReais(custo);
      if (custoCentavos === null) {
        erro = "Custo inválido. Use, por exemplo, 180,00.";
        return;
      }
    }
    salvando = true;
    try {
      const saldo = await api.estoqueLancar({
        produto_id: produto.id,
        tipo,
        quantidade: qtd,
        custo_centavos: custoCentavos,
        observacao: observacao || null,
      });
      sucesso = `${produto.nome}: saldo agora é ${formatarQuantidade(saldo, produto.venda)}.`;
      erro = "";
      quantidade = "";
      custo = "";
      observacao = "";
      await carregar();
    } catch (e) {
      erro = mensagemDeErro(e);
      sucesso = "";
    } finally {
      salvando = false;
    }
  }
</script>

<h1>Estoque</h1>

{#if erro}<div class="aviso erro">{erro}</div>{/if}
{#if sucesso}<div class="aviso ok">{sucesso}</div>{/if}

<form class="cartao formulario" onsubmit={lancar}>
  <h2>Lançar movimentação</h2>
  {#if produtos.length === 0}
    <p class="suave">Cadastre um produto com controle de estoque para lançar movimentações.</p>
  {:else}
    <div class="grade duas">
      <label>
        Produto
        <select bind:value={produtoId} required>
          <option value={null} disabled>Escolha…</option>
          {#each produtos as p (p.id)}
            <option value={p.id}>{p.nome} — {formatarQuantidade(p.saldo, p.venda)}</option>
          {/each}
        </select>
      </label>
      <fieldset>
        <legend>Tipo</legend>
        <label class="inline"><input type="radio" bind:group={tipo} value="entrada" /> Entrada</label>
        <label class="inline"><input type="radio" bind:group={tipo} value="perda" /> Perda</label>
        <label class="inline"><input type="radio" bind:group={tipo} value="ajuste" /> Contagem</label>
      </fieldset>
      <label>
        {tipo === "ajuste" ? "Quantidade contada" : "Quantidade"} ({unidade})
        <input bind:value={quantidade} required inputmode="decimal" placeholder={unidade === "kg" ? "10,000" : "50"} />
      </label>
      {#if tipo === "entrada"}
        <label>
          Custo total pago (R$, opcional)
          <input bind:value={custo} inputmode="decimal" placeholder="180,00" />
        </label>
      {:else}
        <label>
          Observação (opcional)
          <input bind:value={observacao} placeholder={tipo === "perda" ? "Ex.: venceu" : "Ex.: contagem de segunda"} />
        </label>
      {/if}
    </div>
    {#if tipo === "ajuste"}
      <p class="suave">Informe o total que você contou. O sistema lança a diferença em relação ao saldo atual.</p>
    {/if}
    <div class="linha fim">
      <button type="submit" class="primario" disabled={salvando}>Lançar</button>
    </div>
  {/if}
</form>

<div class="linha cabecalho">
  <h2>Histórico</h2>
  <div class="espaco"></div>
  <select class="filtro" bind:value={filtroProduto} onchange={carregar}>
    <option value={null}>Todos os produtos</option>
    {#each produtos as p (p.id)}
      <option value={p.id}>{p.nome}</option>
    {/each}
  </select>
</div>

<div class="cartao tabela">
  {#if historico.length === 0}
    <div class="vazio">Nenhuma movimentação ainda.</div>
  {:else}
    <table>
      <thead>
        <tr>
          <th>Data</th>
          <th>Produto</th>
          <th>Tipo</th>
          <th class="num">Quantidade</th>
          <th class="num">Custo</th>
          <th>Observação</th>
        </tr>
      </thead>
      <tbody>
        {#each historico as m (m.id)}
          <tr>
            <td>{formatarDataHora(m.criado_em)}</td>
            <td>{m.produto_nome}</td>
            <td>{rotulosTipo[m.tipo]}</td>
            <td class="num" class:saida={m.quantidade < 0}>
              {m.quantidade > 0 ? "+" : "−"}{formatarQuantidade(Math.abs(m.quantidade), m.venda)}
            </td>
            <td class="num">{m.custo_centavos !== null ? formatarReais(m.custo_centavos) : ""}</td>
            <td class="suave">{m.observacao ?? ""}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</div>

<style>
  .formulario { margin-bottom: 1.5rem; display: flex; flex-direction: column; gap: 1rem; }
  fieldset { border: none; padding: 0; margin: 0; display: flex; gap: 1.25rem; align-items: flex-end; flex-wrap: wrap; }
  legend { font-weight: 600; font-size: 0.92rem; margin-bottom: 0.3rem; padding: 0; }
  .cabecalho { margin-bottom: 0.75rem; }
  .cabecalho h2 { margin: 0; }
  .filtro { width: 280px; }
  .tabela { padding: 0; overflow: hidden; }
  .saida { color: var(--vermelho); }
</style>
