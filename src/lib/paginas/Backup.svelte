<script lang="ts">
  import { onMount } from "svelte";
  import { api, mensagemDeErro, type ArquivoBackup } from "../api";
  import { formatarBytes } from "../formato";

  let { pastaDados }: { pastaDados: string | null } = $props();

  let arquivos = $state<ArquivoBackup[]>([]);
  let erro = $state("");
  let sucesso = $state("");
  let criando = $state(false);

  async function carregar() {
    try {
      arquivos = await api.backupListarLocais();
    } catch (e) {
      erro = mensagemDeErro(e);
    }
  }

  onMount(carregar);

  async function criar() {
    criando = true;
    erro = "";
    sucesso = "";
    try {
      await api.backupCriarLocal();
      sucesso = "Backup criado e verificado.";
      await carregar();
    } catch (e) {
      erro = mensagemDeErro(e);
    } finally {
      criando = false;
    }
  }

  /** acai-20261214-153012-123.db -> 14/12/2026 15:30:12 */
  function dataDoNome(nome: string): string {
    const m = nome.match(/(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})/);
    return m ? `${m[3]}/${m[2]}/${m[1]} ${m[4]}:${m[5]}:${m[6]}` : nome;
  }
</script>

<div class="linha">
  <h1>Backup</h1>
  <div class="espaco"></div>
  <button class="primario" onclick={criar} disabled={criando}>
    {criando ? "Criando…" : "Fazer backup agora"}
  </button>
</div>

{#if erro}<div class="aviso erro">{erro}</div>{/if}
{#if sucesso}<div class="aviso ok">{sucesso}</div>{/if}

<div class="aviso info">
  Por enquanto as cópias ficam só neste computador (as 30 mais recentes). O envio automático
  para a nuvem (Cloudflare R2) entra numa próxima etapa.
</div>

{#if pastaDados}
  <p class="suave">Pasta dos dados: {pastaDados}</p>
{/if}

<div class="cartao tabela">
  {#if arquivos.length === 0}
    <div class="vazio">Nenhum backup ainda.</div>
  {:else}
    <table>
      <thead>
        <tr>
          <th>Data</th>
          <th>Arquivo</th>
          <th class="num">Tamanho</th>
        </tr>
      </thead>
      <tbody>
        {#each arquivos as a (a.nome)}
          <tr>
            <td>{dataDoNome(a.nome)}</td>
            <td class="suave">{a.nome}</td>
            <td class="num">{formatarBytes(a.tamanho_bytes)}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</div>

<style>
  .tabela { padding: 0; overflow: hidden; }
</style>
