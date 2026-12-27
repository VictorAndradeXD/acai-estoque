# Açaí — Estoque e Vendas

[![CI](https://github.com/VictorAndradeXD/acai-estoque/actions/workflows/ci.yml/badge.svg)](https://github.com/VictorAndradeXD/acai-estoque/actions/workflows/ci.yml)

Aplicativo desktop para controle de estoque e vendas de uma loja de açaí.
Roda em um único computador com Windows 11, sem servidor e sem internet obrigatória.

![Tela do caixa com uma venda em andamento e o troco calculado](docs/prints/caixa.png)

**[Baixar o instalador](https://github.com/VictorAndradeXD/acai-estoque/releases/latest)** (Windows 10/11 de 64 bits, ~3 MB, não pede senha de administrador)

## Telas

Os dados dos prints são fictícios.

| Relatórios: vendas por dia | Relatórios: mais vendidos |
| --- | --- |
| ![Totais do mês, formas de pagamento e vendas por dia](docs/prints/relatorios-dia.png) | ![Produtos do mês, do maior valor vendido para o menor](docs/prints/relatorios-vendidos.png) |

| Produtos, com aviso de estoque baixo | Estoque, com o histórico de movimentações |
| --- | --- |
| ![Lista de produtos por peso e por unidade](docs/prints/produtos.png) | ![Lançamento de entrada, perda ou contagem e o histórico](docs/prints/estoque.png) |

| Backup local e na nuvem | Fechamento do caixa |
| --- | --- |
| ![Situação do envio para o Cloudflare R2 e cópias locais](docs/prints/backup.png) | <img src="docs/prints/fechamento.png" alt="Conferência do dinheiro da gaveta no fechamento" width="300"> |

## Destaques técnicos

- Venda, pagamento e baixa de estoque gravados na mesma transação
- Backup verificado e enviado ao Cloudflare R2, com nova tentativa em caso de falha
- Credenciais cifradas com DPAPI e assinatura AWS SigV4 própria
- 66 testes em xUnit (84 casos) cobrindo regras, banco, nuvem e o uso das telas

## Stack

| Camada | Escolha | Por quê |
| --- | --- | --- |
| App | C# + WinForms no **.NET Framework 4.8** | Já vem em todo Windows 10/11: nada para instalar. Abre rápido e usa pouca RAM, sem navegador embutido |
| Banco | SQLite (`Microsoft.Data.Sqlite`) | Um arquivo só, sem processo de banco rodando |
| Instalador | Inno Setup 6 | Instala por usuário (sem admin), atualiza por cima, fecha o app sozinho |

```
src/AcaiEstoque/
  Nucleo/           regras de negócio e banco (sem tela): Produtos, Estoque, Backup, Nuvem/
  Nucleo/Migracoes/ SQL das migrações (embutido no .exe)
  Telas/            janelas e páginas (WinForms, feitas em código)
  Servico.cs        conexão única com o banco + envio para a nuvem
testes/AcaiEstoque.Testes/   testes (xUnit) das regras, do banco, da nuvem e das telas
instalador/AcaiEstoque.iss   script do Inno Setup
scripts/gerar-instalador.ps1 testes + build + instalador
scripts/demonstracao.ps1     testes + app com uma loja fictícia, que se usa sozinho
ferramentas/                 programa da demonstração (não vai no instalador)
```

## Convenções do banco

- Dinheiro em **centavos** (inteiro), nunca ponto flutuante.
- Produto vendido **por peso**: preço por kg e quantidades em **gramas**.
  Produto vendido **por unidade**: preço e quantidades por unidade.
- **Estoque é um histórico de movimentações** (entrada, venda, perda, ajuste, cancelamento);
  o saldo é a soma delas (view `estoque_saldos`).
- Datas gravadas em UTC (ISO-8601).
- Migrações em `src/AcaiEstoque/Nucleo/Migracoes/`, aplicadas ao abrir o app (`PRAGMA user_version`).
  Nunca altere uma migração publicada: crie a próxima (`004_...sql`).
- As colunas `ncm` e `cfop` de `produtos` (migração 001) não são usadas pelo app e ficam vazias.

O banco, o schema e a pasta de dados são **os mesmos da versão Tauri**: a loja continua com os dados
que já tinha.

## Desenvolvimento (Windows)

Ferramentas, uma vez (por usuário, sem admin):

```powershell
winget install Microsoft.DotNet.SDK.10        # compilar e testar
winget install JRSoftware.InnoSetup --scope user   # montar o instalador
```

Dia a dia:

```powershell
$env:ACAI_PASTA_DADOS = "$env:TEMP\acai-dev"     # não mexe nos dados reais (ver abaixo)
dotnet run --project src\AcaiEstoque             # abre o app
dotnet test testes\AcaiEstoque.Testes            # testes
.\scripts\demonstracao.ps1                       # testes + demonstração na tela (dados fictícios)
```

Ou abra `AcaiEstoque.slnx` no Visual Studio 2022 / VS Code (C# Dev Kit).

> **Atenção, se este for o PC da loja:** sem `ACAI_PASTA_DADOS`, o app usa a pasta real:
> `%APPDATA%\dev.victorandrade.acaiestoque\` (`acai.db`, `backups\`, `nuvem.json`).

## Instalador

```powershell
.\scripts\gerar-instalador.ps1
```

Roda os testes (não gera nada se algum falhar), compila e monta
`instaladores\AcaiEstoque-<versão>-instalador.exe` (~3 MB).

**Subir a versão:** altere `<Version>` em `src/AcaiEstoque/AcaiEstoque.csproj` (única fonte da versão).

**Instalar ou atualizar na loja:** copie o `.exe` (pendrive é o melhor caminho) e dê dois cliques.
- Não pede senha de administrador; instala em `%LOCALAPPDATA%\Programs\Acai Estoque`.
- Se o app estiver aberto, o instalador fecha-o sozinho antes de atualizar.
- Os dados nunca são tocados, nem ao desinstalar. Se a versão nova tiver mudança no banco, o app
  guarda uma cópia em `backups\` antes de migrar.
- Na primeira instalação, a versão Tauri antiga é removida automaticamente (só o programa, não os dados).

**Antivírus e "O Windows protegeu o computador":** o app é .NET comum (sem compactadores, sem
runtime embutido) e o instalador é Inno Setup, então antivírus não costumam implicar. O aviso azul do
SmartScreen aparece só para arquivos **baixados da internet/e-mail/WhatsApp** sem assinatura digital;
copiado por **pendrive** ele não aparece. Se aparecer: *Mais informações → Executar assim mesmo*
(ou botão direito no `.exe` → Propriedades → *Desbloquear*). Para eliminar o aviso de vez é preciso
assinar o instalador (ex.: Azure Trusted Signing); o Inno Setup tem suporte via `SignTool`.

## Backup

- **Local:** `VACUUM INTO` gera uma cópia consistente com o app aberto; a cópia passa por
  `PRAGMA integrity_check` antes de ganhar o nome final. Mantém as 30 mais recentes em `backups\`.
  Também é feita uma cópia automática antes de cada migração do banco (atualização do app).
- **Nuvem (Cloudflare R2):** configurado na tela Backup (ID da conta, bucket e as chaves de um
  token R2 com *Object Read & Write* só nesse bucket). Com o app aberto:
  - envia uma cópia compactada (`backups/acai-<data>.db.gz`) a cada **4 horas**;
  - se falhar (sem internet, credencial errada), tenta de novo **1 hora** depois, até conseguir;
  - o menu lateral mostra o estado e a contagem regressiva para a próxima tentativa;
  - a agenda vem do histórico no banco (`envios_nuvem`), então sobrevive a reinícios.

  As credenciais ficam em `nuvem.json` na pasta de dados, fora do banco, para não irem parar dentro
  dos próprios backups. A retenção das cópias antigas se configura no bucket (regra de ciclo de vida
  do R2). O envio usa a API S3 com assinatura SigV4 própria (`Nucleo/Nuvem/Assinatura.cs`, testada
  contra o exemplo oficial da AWS).

### Segurança das credenciais do Cloudflare

- **Chave secreta cifrada:** no `nuvem.json` a Secret Access Key fica em `chave_secreta_dpapi`,
  cifrada com o DPAPI do Windows (escopo do usuário + entropia própria do app). Só o mesmo usuário do
  Windows, no mesmo PC, decifra. Um `nuvem.json` copiado (pendrive, outro PC, imagem do disco, outra
  conta do Windows) não revela a chave. Arquivos antigos (até 0.5.0, com `chave_secreta` aberta) são
  regravados cifrados na primeira leitura. Se o arquivo não decifrar, o app mostra "configure de novo".
- **O limite:** um vírus rodando *como o usuário da loja* consegue usar a chave, porque o próprio app
  precisa usá-la para enviar. Nenhuma cifragem local evita isso; o que limita o estrago é a
  configuração no Cloudflare abaixo.

Configuração recomendada no painel do Cloudflare (uma vez por loja):

1. **Um bucket por loja** (ex.: `acai-loja-centro`). Nunca compartilhe bucket ou token entre lojas.
2. **Token R2 com *Object Read & Write* restrito só a esse bucket** (R2 → Manage API tokens →
   *Apply to specific buckets only*). Nunca use token de conta/admin nem a Global API Key. Assim, se
   o PC for invadido, o invasor só alcança os backups daquela loja (que já estão no próprio PC), e
   não a sua conta, seus outros buckets ou outras lojas.
3. **Bucket lock** (bucket → Settings → Bucket lock rules): regra para o prefixo `backups/` com
   retenção (ex.: 30 dias). Impede que alguém com o token apague ou sobrescreva os backups, mesmo
   num ataque de ransomware.
4. **Regra de ciclo de vida** apagando `backups/` com mais de 90 dias (maior que a retenção do lock).
5. Se desconfiar de invasão: revogue o token no painel, crie outro e configure de novo na tela Backup.

**Instalador da loja já configurado:** `.\scripts\gerar-instalador.ps1 -Credenciais <arquivo.json>`
(formato do `nuvem.json` antigo: `conta_id`, `bucket`, `chave_acesso`, `chave_secreta`) gera
`AcaiEstoque-<versão>-instalador-<bucket>.exe`. Ao instalar, o app roda `--importar-nuvem`, grava a
chave cifrada (DPAPI) para o usuário que está instalando e apaga o arquivo temporário. Esse `.exe`
**contém a chave**: leve por pendrive, nunca por WhatsApp/e-mail, e apague depois de instalar.
Instale logado como o usuário da loja e sem "Executar como administrador".

## Roteiro

- [x] Produtos (por peso e por unidade), ativação e desativação
- [x] Estoque: entrada, perda e ajuste por contagem, com histórico
- [x] Backup local verificado
- [x] Backup automático no Cloudflare R2, com nova tentativa a cada 1 h quando falha
- [x] Caixa: abertura, vendas por peso/unidade com várias formas de pagamento e troco, cancelamento, fechamento com conferência da gaveta
- [x] Relatórios: vendas por período e por dia, mais vendidos, caixas (diferença da gaveta), estoque baixo; exporta CSV
- [x] Venda passada: lançada depois, no caixa e na data em que aconteceu, com baixa no estoque
- [ ] Restauração de backup pela tela
- [ ] Leitura da balança pela serial (se o modelo tiver saída)
- [ ] NFC-e via API externa (se a loja for obrigada)
