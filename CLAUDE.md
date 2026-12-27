# CLAUDE.md

Regras que valem em toda tarefa neste projeto. Aqui só entra regra curta. Arquitetura, convenções do banco, instalador e backup estão explicados no [README.md](README.md).

## Antes de codar

- Leia o código existente e siga o padrão dele. Procure se já existe função pronta antes de criar outra.
- Entenda a causa antes de corrigir. Confirme a hipótese com teste ou consulta, em vez de supor.
- Faça só o que foi pedido. Problema encontrado fora do escopo é avisado, não corrigido junto.
- Se o pedido tiver mais de uma leitura e a escolha mudar o resultado, pergunte antes.

## Definição de pronto

- **Feature:** teste novo ou atualizado, build e testes passando, README atualizado.
- **Bug:** teste de regressão que **falha antes da correção e passa depois**. Corrija a causa, não o sintoma, e procure o mesmo erro em outros lugares.
- **Refatoração:** comportamento igual, com os testes existentes passando sem serem alterados.
- Rode a suíte inteira e diga o que foi testado e o que não foi.

## Testes

- Teste o comportamento, não a implementação. Cubra o caminho feliz, os limites (vazio, zero, máximo) e os erros.
- Cada teste roda sozinho, em qualquer ordem, sem rede e com a própria `PastaTemporaria`.
- Nunca apague, pule ou afrouxe um teste só para a suíte passar.

## Código

- Regra de negócio e banco ficam em `Nucleo/`, sem nada de tela. `Telas/` só mostra e chama. Cada regra mora em um lugar só.
- `Nullable` está ligado: trate o nulo. `!` só quando o valor é garantido (ex.: `PRAGMA user_version`), nunca para calar o compilador.
- Não engula erro: trate, mostre ao usuário ou deixe subir. `catch` que não faz nada só com um comentário dizendo por que é seguro.
- Comentário explica o **porquê**, não o que a linha faz. Sem código morto.
- Dependência nova só com motivo claro: o app precisa continuar leve e rodar em um Windows sem nada instalado.

## Telas

- Tudo precisa caber na janela mínima (`FormPrincipal.MinimumSize`). `TelasTestes` confere; tela ou estado novo entra lá.
- Botão novo ou alterado tem teste em `UsoDasTelasTestes`, que clica e confere o banco. Se mudar o caminho principal, atualize também a demonstração (`ferramentas/`).
- Tamanhos passam por `Ui.Px` ou `Ui.Pad`, por causa da escala do Windows (125%, 150%).
- Evite `FlowLayoutPanel` com quebra automática para botões: ao redimensionar, ele guarda a altura antiga e corta ou estica.
- Quem usa é a pessoa do balcão da loja: texto simples, em português, sem termo técnico.

## Banco de dados

- Dinheiro em centavos, peso em gramas, data e hora em UTC. Converta só na hora de mostrar.
- **Nunca altere uma migração publicada.** Crie a próxima, no mesmo commit do código que a usa.
- Migração tem que funcionar em banco com dados: teste a partir da versão anterior, não só com banco vazio.
- O saldo do estoque é a soma das movimentações. Não grave saldo; lance uma movimentação.
- Escritas que dependem uma da outra ficam na mesma transação. Consultas sempre parametrizadas.

## Segurança

- **O repositório é público.** Chave, `nuvem.json`, banco e dados da loja nunca entram em código, commit, log ou print.
- O instalador gerado com `-Credenciais` **contém a chave da nuvem**: nunca vai para o GitHub.
- Prints usam só dados fictícios.
- Para rodar o app, defina `ACAI_PASTA_DADOS`. Sem ela, ele abre os dados reais da loja.

## Git

- Commits pequenos, de um assunto só, em português, com uma frase que diz o que mudou. O corpo explica o motivo.
- Adicione arquivos pelo nome e revise o diff antes de commitar.
- Não reescreva histórico publicado. Não commite nem envie sem autorização.

## Publicar uma versão

- Release é ação separada do push e precisa de autorização explícita.
- Suba `<Version>` em `src/AcaiEstoque/AcaiEstoque.csproj`, a única fonte da versão.
- Gere o instalador **sem** `-Credenciais`, a partir de um clone limpo do commit publicado.
- Depois de publicar, baixe o arquivo do Release e confira que é o mesmo que foi gerado.
- Voltar atrás não é só reinstalar: a versão antiga não abre um banco já migrado. O caminho é a cópia feita em `backups\` antes da migração.

## Comandos

```powershell
# abrir o app sem tocar nos dados reais
$env:ACAI_PASTA_DADOS = "$env:TEMP\acai-dev"; dotnet run --project src\AcaiEstoque

# build
dotnet build src\AcaiEstoque -c Release

# todos os testes, inclusive os de tela
dotnet test testes\AcaiEstoque.Testes -c Release

# testes + demonstração na tela, com dados fictícios (também pela skill /demonstracao)
.\scripts\demonstracao.ps1

# testes + build + instalador
.\scripts\gerar-instalador.ps1
```
