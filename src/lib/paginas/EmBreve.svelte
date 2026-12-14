<script lang="ts">
  let { titulo, descricao }: { titulo: string; descricao: string } = $props();
</script>

<h1>{titulo}</h1>
<div class="cartao">
  <p class="suave">Em construção.</p>
  <p>{descricao}</p>
</div>
