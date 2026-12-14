# Açaí — Estoque e Vendas

Aplicativo desktop para controle de estoque e vendas de uma loja de açaí.
Roda em um único computador com Windows 11, sem servidor e sem internet obrigatória.

## Stack

| Camada | Escolha | Por quê |
| --- | --- | --- |
| Janela | [Tauri 2](https://tauri.app) | Usa o WebView2 que já vem no Windows 11: instalador pequeno e pouca RAM |
| Regras e banco | Rust (`src-tauri/nucleo`) + SQLite (`rusqlite`, embutido) | Um arquivo só, sem processo de banco rodando |
| Interface | Svelte 5 + Vite + TypeScript | Compila para JS enxuto, sem runtime pesado |

O `nucleo` não depende do Tauri: as regras de negócio são testadas com `cargo test -p nucleo`
em qualquer máquina, sem interface gráfica.

## Convenções do banco

- Dinheiro em **centavos** (inteiro), nunca ponto flutuante.
- Produto vendido **por peso**: preço por kg e quantidades em **gramas**.
  Produto vendido **por unidade**: preço e quantidades por unidade.
- **Estoque é um histórico de movimentações** (entrada, venda, perda, ajuste, cancelamento);
  o saldo é a soma delas (view `estoque_saldos`).
- Datas gravadas em UTC (ISO-8601).
- Migrações em `src-tauri/nucleo/migracoes/`, aplicadas ao abrir o app (`PRAGMA user_version`).
  Nunca altere uma migração publicada: crie a próxima.
- Campos fiscais (NCM, CFOP, CPF na venda) já existem para uma futura NFC-e.

## Desenvolvimento (Linux)

Rust, Node e cargo-xwin vêm do `mise.toml` (só valem dentro do projeto). Pacotes do sistema,
no Arch/Omarchy:

```sh
sudo pacman -S --needed webkit2gtk-4.1   # para rodar o app no Linux
yay -S nsis                              # para montar o instalador do Windows
```

```sh
mise install
npm install
npm run tauri dev           # app com recarga automática
npm run check               # checagem de tipos da interface
cd src-tauri && cargo test -p nucleo   # testes das regras e do banco
```

Não há CI: o `npm run instalador` roda a checagem de tipos e os testes antes de gerar o `.exe`,
e não gera nada se algum falhar.

Os dados de desenvolvimento ficam em `~/.local/share/dev.victorandrade.acaiestoque/`.

## Instalador do Windows

Gerado aqui mesmo no Linux, sem Windows:

```sh
npm run instalador
```

Sai em `instaladores/AcaiEstoque-<versão>-instalador.exe`.

O pacote `nsis` do AUR é compilado só para 64 bits e não traz os stubs `x86-unicode` que o
instalador do Tauri usa. Copie-os uma vez do zip oficial da **mesma versão** do `makensis -VERSION`
(refaça se o `nsis` for atualizado):

```sh
v=$(makensis -VERSION | tr -d v)
curl -L -o /tmp/nsis.zip "https://downloads.sourceforge.net/project/nsis/NSIS%203/$v/nsis-$v.zip"
unzip -q -o /tmp/nsis.zip -d /tmp
sudo cp -r /tmp/nsis-$v/Stubs/*-x86-unicode /usr/share/nsis/Stubs/
sudo cp -r /tmp/nsis-$v/Plugins/x86-unicode /usr/share/nsis/Plugins/
``` O cargo-xwin baixa as bibliotecas da
Microsoft na primeira vez.

**Instalar:** dois cliques no `.exe`. Não pede senha de administrador (instala para o usuário).
Na primeira vez o Windows pode mostrar "O Windows protegeu o computador", porque o executável não
tem assinatura paga: clique em *Mais informações → Executar assim mesmo*.

**Atualizar:**
1. Suba a versão: `npm version 0.2.0 --no-git-tag-version` (o `package.json` é a única fonte da versão).
2. `npm run instalador`.
3. Rode o instalador novo na máquina da loja, por cima do antigo. Se o app estiver aberto, o
   instalador pede para fechá-lo.

Os dados não são tocados pela atualização. Na primeira abertura depois dela, se houver mudança no
banco, o app guarda uma cópia em `backups\` antes de migrar.

No Windows, os dados ficam em `%APPDATA%\dev.victorandrade.acaiestoque\`
(`acai.db` e a pasta `backups\`).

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
  do R2, por exemplo apagar após 90 dias). O envio usa a API S3 com assinatura SigV4 própria
  (`nucleo/src/nuvem/assinatura.rs`, testada contra o exemplo oficial da AWS).

  Teste contra um S3 real (ex.: MinIO local):
  `ACAI_S3_ENDPOINT=... ACAI_S3_BUCKET=... ACAI_S3_CHAVE=... ACAI_S3_SEGREDO=... cargo test -p nucleo -- --ignored`

## Roteiro

- [x] Produtos (por peso e por unidade), ativação e desativação
- [x] Estoque: entrada, perda e ajuste por contagem, com histórico
- [x] Backup local verificado
- [ ] Caixa: abertura, vendas com várias formas de pagamento, fechamento
- [ ] Relatórios: vendas por período, mais vendidos, estoque baixo
- [x] Backup automático no Cloudflare R2, com nova tentativa a cada 1 h quando falha
- [ ] Restauração de backup pela tela
- [ ] Leitura da balança pela serial (se o modelo tiver saída)
- [ ] NFC-e via API externa (se a loja for obrigada)
