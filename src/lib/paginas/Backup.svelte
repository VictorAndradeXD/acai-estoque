<script lang="ts">
  import { onMount } from "svelte";
  import { api, mensagemDeErro, type ArquivoBackup, type ConfigNuvem } from "../api";
  import { formatarBytes, formatarContagem, formatarDataHora, formatarHaQuanto } from "../formato";
  import { nuvem } from "../nuvem.svelte";

  let { pastaDados }: { pastaDados: string | null } = $props();

  let arquivos = $state<ArquivoBackup[]>([]);
  let config = $state<ConfigNuvem | null>(null);
  let editando = $state(false);
  let form = $state({ conta_id: "", bucket: "", chave_acesso: "", chave_secreta: "" });

  let erro = $state("");
  let sucesso = $state("");
  let ocupado = $state(false);

  let s = $derived(nuvem.situacao);
  let restante = $derived(nuvem.restanteMs);

  async function carregar() {
    try {
      arquivos = await api.backupListarLocais();
      config = await api.nuvemConfig();
    } catch (e) {
      erro = mensagemDeErro(e);
    }
  }

  onMount(carregar);

  // Envios automáticos também criam cópias locais: recarrega a lista quando terminam.
  $effect(() => {
    if (s && !s.enviando) void api.backupListarLocais().then((a) => (arquivos = a));
  });

  function abrirFormulario() {
    form = {
      conta_id: config?.conta_id ?? "",
      bucket: config?.bucket ?? "",
      chave_acesso: config?.chave_acesso ?? "",
      chave_secreta: "",
    };
    erro = "";
    sucesso = "";
    editando = true;
  }

  async function executar(acao: () => Promise<void>, mensagemOk: string) {
    ocupado = true;
    erro = "";
    sucesso = "";
    try {
      await acao();
      sucesso = mensagemOk;
    } catch (e) {
      erro = mensagemDeErro(e);
    } finally {
      ocupado = false;
      await Promise.all([carregar(), nuvem.atualizar()]);
    }
  }

  async function salvar(evento: SubmitEvent) {
    evento.preventDefault();
    await executar(async () => {
      config = await api.nuvemSalvarConfig({ ...form, chave_secreta: form.chave_secreta || null });
      editando = false;
      await api.nuvemEnviarAgora();
    }, "Configuração salva e backup enviado para a nuvem.");
  }

  async function remover() {
    if (!confirm("Parar de enviar backups para a nuvem? As cópias já enviadas continuam no Cloudflare.")) return;
    await executar(async () => {
      await api.nuvemRemoverConfig();
      editando = false;
    }, "Envio para a nuvem desativado.");
  }

  const enviarAgora = () => executar(() => api.nuvemEnviarAgora(), "Backup enviado para a nuvem.");
  const criarLocal = () => executar(async () => void (await api.backupCriarLocal()), "Cópia local criada e verificada.");

  /** acai-20261214-153012-123.db -> 14/12/2026 15:30:12 */
  function dataDoNome(nome: string): string {
    const m = nome.match(/(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})/);
    return m ? `${m[3]}/${m[2]}/${m[1]} ${m[4]}:${m[5]}:${m[6]}` : nome;
  }
</script>

<h1>Backup</h1>

{#if erro}<div class="aviso erro">{erro}</div>{/if}
{#if sucesso}<div class="aviso ok">{sucesso}</div>{/if}

<section class="cartao bloco">
  <div class="linha">
    <h2>Nuvem (Cloudflare R2)</h2>
    <div class="espaco"></div>
    {#if config && !editando}
      <button onclick={abrirFormulario} disabled={ocupado}>Alterar</button>
      <button class="primario" onclick={enviarAgora} disabled={ocupado || s?.enviando}>
        {s?.enviando ? "Enviando…" : "Enviar agora"}
      </button>
    {/if}
  </div>

  {#if !config && !editando}
    <p>
      O backup ainda não vai para fora deste computador. Depois de criar a conta no Cloudflare,
      configure aqui: o app envia uma cópia a cada 4 horas e, se estiver sem internet, tenta de
      novo a cada 1 hora até conseguir.
    </p>
    <button class="primario" onclick={abrirFormulario}>Configurar</button>
  {:else if config && s && !editando}
    <dl>
      <dt>Último envio</dt>
      <dd>
        {#if s.ultimo_sucesso_em}
          {formatarDataHora(s.ultimo_sucesso_em)} ({formatarHaQuanto(s.ultimo_sucesso_em, nuvem.agora)})
        {:else}
          Nenhum ainda
        {/if}
      </dd>
      {#if s.ultimo_erro && s.ultima_falha_em}
        <dt>Última tentativa</dt>
        <dd class="falha">{formatarDataHora(s.ultima_falha_em)}: {s.ultimo_erro}</dd>
      {/if}
      <dt>{nuvem.falhando ? "Nova tentativa" : "Próximo envio"}</dt>
      <dd class="contagem" class:falha={nuvem.falhando}>
        {#if s.enviando}
          Enviando agora…
        {:else if restante !== null && restante > 0}
          em {formatarContagem(restante)}
        {:else}
          em instantes
        {/if}
      </dd>
      <dt>Destino</dt>
      <dd class="suave">bucket <strong>{config.bucket}</strong>, pasta <code>backups/</code></dd>
    </dl>
  {/if}

  {#if editando}
    <form class="formulario" onsubmit={salvar}>
      <p class="suave">
        No painel do Cloudflare: crie um bucket em <strong>R2</strong> e, em
        <strong>R2 → Manage API tokens</strong>, um token com permissão
        <em>Object Read &amp; Write</em> só para esse bucket. A tela do token mostra as duas chaves.
      </p>
      <div class="grade duas">
        <label>
          ID da conta (Account ID)
          <input bind:value={form.conta_id} required maxlength="32" placeholder="32 caracteres" spellcheck="false" />
        </label>
        <label>
          Nome do bucket
          <input bind:value={form.bucket} required placeholder="acai-backups" spellcheck="false" />
        </label>
        <label>
          Access Key ID
          <input bind:value={form.chave_acesso} required spellcheck="false" autocomplete="off" />
        </label>
        <label>
          Secret Access Key
          <input
            type="password"
            bind:value={form.chave_secreta}
            required={!config?.chave_secreta_definida}
            placeholder={config?.chave_secreta_definida ? "Deixe vazio para manter a atual" : ""}
            autocomplete="off"
          />
        </label>
      </div>
      <div class="linha fim">
        {#if config}
          <button type="button" class="perigo" onclick={remover} disabled={ocupado}>Desativar envio</button>
          <div class="espaco"></div>
        {/if}
        <button type="button" onclick={() => (editando = false)} disabled={ocupado}>Cancelar</button>
        <button type="submit" class="primario" disabled={ocupado}>
          {ocupado ? "Testando…" : "Salvar e enviar agora"}
        </button>
      </div>
    </form>
  {/if}
</section>

<div class="linha cabecalho">
  <h2>Cópias neste computador</h2>
  <div class="espaco"></div>
  <button onclick={criarLocal} disabled={ocupado}>Fazer cópia local agora</button>
</div>
<p class="suave">
  Ficam as 30 mais recentes. Cada envio para a nuvem também gera uma.
  {#if pastaDados}Pasta: {pastaDados}{/if}
</p>

<div class="cartao tabela">
  {#if arquivos.length === 0}
    <div class="vazio">Nenhuma cópia ainda.</div>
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
  .bloco { margin-bottom: 1.5rem; display: flex; flex-direction: column; gap: 0.75rem; }
  .bloco h2 { margin: 0; }
  .bloco p { margin: 0; }
  dl { display: grid; grid-template-columns: max-content 1fr; gap: 0.4rem 1.25rem; margin: 0; }
  dt { font-weight: 600; color: var(--texto-suave); }
  dd { margin: 0; }
  .contagem { font-variant-numeric: tabular-nums; font-weight: 600; }
  .falha { color: var(--amarelo); }
  .formulario { display: flex; flex-direction: column; gap: 1rem; }
  .cabecalho { margin-bottom: 0.25rem; }
  .cabecalho h2 { margin: 0; }
  .tabela { padding: 0; overflow: hidden; }
  button.perigo { color: var(--vermelho); border-color: var(--vermelho-claro); }
  code { font-size: 0.9em; }
</style>
