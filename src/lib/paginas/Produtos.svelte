<script lang="ts">
  import { onMount } from "svelte";
  import { api, mensagemDeErro, type Produto, type TipoVenda } from "../api";
  import {
    centavosParaCampo,
    formatarQuantidade,
    formatarReais,
    lerQuantidade,
    lerReais,
    quantidadeParaCampo,
  } from "../formato";

  interface Formulario {
    id: number | null;
    nome: string;
    venda: TipoVenda;
    preco: string;
    controla_estoque: boolean;
    estoque_minimo: string;
    codigo_barras: string;
    ncm: string;
    cfop: string;
  }

  let produtos = $state<Produto[]>([]);
  let mostrarInativos = $state(false);
  let form = $state<Formulario | null>(null);
  let erro = $state("");
  let sucesso = $state("");
  let salvando = $state(false);

  async function carregar() {
    try {
      produtos = await api.produtosListar(mostrarInativos);
      erro = "";
    } catch (e) {
      erro = mensagemDeErro(e);
    }
  }

  onMount(carregar);

  function novo() {
    sucesso = "";
    erro = "";
    form = {
      id: null,
      nome: "",
      venda: "peso",
      preco: "",
      controla_estoque: true,
      estoque_minimo: "",
      codigo_barras: "",
      ncm: "",
      cfop: "",
    };
  }

  function editar(p: Produto) {
    sucesso = "";
    erro = "";
    form = {
      id: p.id,
      nome: p.nome,
      venda: p.venda,
      preco: centavosParaCampo(p.preco_centavos),
      controla_estoque: p.controla_estoque,
      estoque_minimo: p.estoque_minimo ? quantidadeParaCampo(p.estoque_minimo, p.venda) : "",
      codigo_barras: p.codigo_barras ?? "",
      ncm: p.ncm ?? "",
      cfop: p.cfop ?? "",
    };
  }

  async function salvar(evento: SubmitEvent) {
    evento.preventDefault();
    if (!form) return;
    const preco = lerReais(form.preco);
    if (preco === null) {
      erro = "Preço inválido. Use, por exemplo, 59,90.";
      return;
    }
    const minimo = form.estoque_minimo.trim() === "" ? 0 : lerQuantidade(form.estoque_minimo, form.venda);
    if (minimo === null) {
      erro = form.venda === "peso" ? "Estoque mínimo inválido. Use kg, por exemplo 2,5." : "Estoque mínimo deve ser um número inteiro.";
      return;
    }
    salvando = true;
    try {
      const salvo = await api.produtoSalvar({
        id: form.id,
        nome: form.nome,
        venda: form.venda,
        preco_centavos: preco,
        controla_estoque: form.controla_estoque,
        estoque_minimo: minimo,
        codigo_barras: form.codigo_barras || null,
        ncm: form.ncm || null,
        cfop: form.cfop || null,
      });
      sucesso = `"${salvo.nome}" salvo.`;
      erro = "";
      form = null;
      await carregar();
    } catch (e) {
      erro = mensagemDeErro(e);
    } finally {
      salvando = false;
    }
  }

  async function alternarAtivo(p: Produto) {
    try {
      await api.produtoDefinirAtivo(p.id, !p.ativo);
      sucesso = `"${p.nome}" ${p.ativo ? "desativado" : "reativado"}.`;
      await carregar();
    } catch (e) {
      erro = mensagemDeErro(e);
    }
  }

  function seloEstoque(p: Produto): { classe: string; texto: string } | null {
    if (!p.controla_estoque) return { classe: "cinza", texto: "sem controle" };
    if (p.saldo < 0) return { classe: "negativo", texto: "negativo" };
    if (p.estoque_minimo > 0 && p.saldo <= p.estoque_minimo) return { classe: "baixo", texto: "baixo" };
    return null;
  }
</script>

<div class="linha">
  <h1>Produtos</h1>
  <div class="espaco"></div>
  <label class="inline">
    <input type="checkbox" bind:checked={mostrarInativos} onchange={carregar} />
    Mostrar desativados
  </label>
  <button class="primario" onclick={novo} disabled={form !== null}>Novo produto</button>
</div>

{#if erro}<div class="aviso erro">{erro}</div>{/if}
{#if sucesso}<div class="aviso ok">{sucesso}</div>{/if}

{#if form}
  <form class="cartao formulario" onsubmit={salvar}>
    <h2>{form.id ? "Editar produto" : "Novo produto"}</h2>
    <div class="grade duas">
      <label>
        Nome
        <!-- svelte-ignore a11y_autofocus -->
        <input bind:value={form.nome} required autofocus placeholder="Ex.: Açaí tradicional" />
      </label>
      <fieldset>
        <legend>Como é vendido</legend>
        <label class="inline"><input type="radio" bind:group={form.venda} value="peso" /> Por peso (kg)</label>
        <label class="inline"><input type="radio" bind:group={form.venda} value="unidade" /> Por unidade</label>
      </fieldset>
      <label>
        Preço {form.venda === "peso" ? "por kg" : "por unidade"} (R$)
        <input bind:value={form.preco} required inputmode="decimal" placeholder="59,90" />
      </label>
      <label>
        Código de barras (opcional)
        <input bind:value={form.codigo_barras} />
      </label>
    </div>

    <div class="grade duas estoque">
      <label class="inline">
        <input type="checkbox" bind:checked={form.controla_estoque} />
        Controlar estoque deste produto
      </label>
      {#if form.controla_estoque}
        <label>
          Avisar quando o estoque chegar a ({form.venda === "peso" ? "kg" : "un"})
          <input bind:value={form.estoque_minimo} inputmode="decimal" placeholder={form.venda === "peso" ? "2,000" : "10"} />
        </label>
      {/if}
    </div>

    <details>
      <summary>Dados fiscais (opcional, para nota fiscal no futuro)</summary>
      <div class="grade duas">
        <label>NCM (8 dígitos)<input bind:value={form.ncm} inputmode="numeric" maxlength="8" /></label>
        <label>CFOP (4 dígitos)<input bind:value={form.cfop} inputmode="numeric" maxlength="4" /></label>
      </div>
    </details>

    <div class="linha fim">
      <button type="button" onclick={() => (form = null)}>Cancelar</button>
      <button type="submit" class="primario" disabled={salvando}>Salvar</button>
    </div>
  </form>
{/if}

<div class="cartao tabela">
  {#if produtos.length === 0}
    <div class="vazio">Nenhum produto cadastrado ainda.</div>
  {:else}
    <table>
      <thead>
        <tr>
          <th>Nome</th>
          <th>Venda</th>
          <th class="num">Preço</th>
          <th class="num">Estoque</th>
          <th></th>
        </tr>
      </thead>
      <tbody>
        {#each produtos as p (p.id)}
          {@const selo = seloEstoque(p)}
          <tr class:inativo={!p.ativo}>
            <td>{p.nome}{#if !p.ativo} <span class="selo cinza">desativado</span>{/if}</td>
            <td>{p.venda === "peso" ? "Por kg" : "Por unidade"}</td>
            <td class="num">{formatarReais(p.preco_centavos)}{p.venda === "peso" ? "/kg" : ""}</td>
            <td class="num">
              {#if p.controla_estoque}{formatarQuantidade(p.saldo, p.venda)}{/if}
              {#if selo}<span class="selo {selo.classe}">{selo.texto}</span>{/if}
            </td>
            <td class="num acoes">
              <button class="pequeno" onclick={() => editar(p)} disabled={form !== null}>Editar</button>
              <button class="pequeno" onclick={() => alternarAtivo(p)}>{p.ativo ? "Desativar" : "Reativar"}</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</div>

<style>
  .formulario { margin-bottom: 1.25rem; display: flex; flex-direction: column; gap: 1rem; }
  fieldset { border: none; padding: 0; margin: 0; display: flex; gap: 1.25rem; align-items: flex-end; flex-wrap: wrap; }
  legend { font-weight: 600; font-size: 0.92rem; margin-bottom: 0.3rem; padding: 0; }
  .estoque { align-items: end; }
  .tabela { padding: 0; overflow: hidden; }
  .acoes { white-space: nowrap; }
  .acoes button + button { margin-left: 0.4rem; }
</style>
