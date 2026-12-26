# Açaí Estoque — leia-me

**Açaí Estoque** é um aplicativo desktop de controle de estoque e vendas para uma loja de açaí.
Roda em um único PC com Windows 11, sem servidor e sem precisar de internet (a internet só é
usada para o backup na nuvem).

A partir da versão **0.3.0** o app é feito em **C# + WinForms (.NET Framework 4.8)**, que já vem no
Windows: o instalador tem poucos MB e não precisa de nada além dele. A versão anterior
(Rust/Tauri/Svelte) continua no histórico do git.

## Só instalar ou atualizar na loja

1. Copie `instaladores\AcaiEstoque-<versão>-instalador.exe` para o PC da loja (de preferência por pendrive).
2. Dois cliques. Não pede senha de administrador.
3. Atualizar é igual: rode o instalador novo por cima. Se o app estiver aberto, ele é fechado sozinho.

Os dados (`%APPDATA%\dev.victorandrade.acaiestoque\`) nunca são apagados pelo instalador, e a versão
nova continua usando os dados da versão antiga.

## Desenvolver

Tudo em `README.md`: ferramentas, como rodar, testar e gerar o instalador.
