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

Pré-requisitos: Rust, Node (versão fixada em `mise.toml`) e as bibliotecas do WebKitGTK.
No Arch/Omarchy:

```sh
sudo pacman -S --needed webkit2gtk-4.1 libappindicator-gtk3 librsvg base-devel
```

```sh
npm install
npm run tauri dev           # app com recarga automática
npm run check               # checagem de tipos da interface
cd src-tauri && cargo test -p nucleo   # testes das regras e do banco
```

Os dados de desenvolvimento ficam em `~/.local/share/dev.victorandrade.acaiestoque/`.

## Instalador do Windows

O instalador (`.exe`, NSIS) é gerado pelo GitHub Actions num runner Windows:

- **Sob demanda:** aba Actions → CI → *Run workflow*. O `.exe` sai nos artefatos da execução.
- **Versão:** atualize `version` em `package.json`, `src-tauri/Cargo.toml` e
  `src-tauri/tauri.conf.json`, depois `git tag v0.2.0 && git push --tags`. O `.exe` vai para um Release.

No Windows, os dados ficam em `%APPDATA%\dev.victorandrade.acaiestoque\`
(`acai.db` e a pasta `backups\`).

## Backup

- **Local (pronto):** `VACUUM INTO` gera uma cópia consistente com o app aberto; a cópia passa por
  `PRAGMA integrity_check` antes de ganhar o nome final. Mantém as 30 mais recentes.
- **Nuvem (próximo):** envio das cópias para o Cloudflare R2 (API S3), com fila para quando a
  internet cair e aviso na tela se o último envio tiver mais de 24 h.

## Roteiro

- [x] Produtos (por peso e por unidade), ativação e desativação
- [x] Estoque: entrada, perda e ajuste por contagem, com histórico
- [x] Backup local verificado
- [ ] Caixa: abertura, vendas com várias formas de pagamento, fechamento
- [ ] Relatórios: vendas por período, mais vendidos, estoque baixo
- [ ] Backup automático no Cloudflare R2 + restauração
- [ ] Atualização automática (`tauri-plugin-updater`)
- [ ] Leitura da balança pela serial (se o modelo tiver saída)
- [ ] NFC-e via API externa (se a loja for obrigada)
