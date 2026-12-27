---
name: demonstracao
description: Mostra o Açaí Estoque funcionando na tela do usuário. Roda os testes em uma janela visível e abre o app com uma loja fictícia, que se usa sozinho (cadastro, estoque, venda, troco, cancelamento, venda passada, relatórios, planilha, backup e fechamento). Use quando pedirem a demonstração, para ver o app funcionando ou para rodar os testes à vista.
argument-hint: "[testes | app]"
---

# Demonstração do Açaí Estoque

O trabalho todo está em `scripts/demonstracao.ps1`. Não recrie o roteiro nem os dados em outro lugar.

1. Escolha a opção pelo argumento: `testes` usa `-SoTestes`; `app` usa `-SoApp`; sem argumento, roda os dois.

2. Avise em uma frase que as janelas vão abrir e que é para esperar a demonstração terminar antes de mexer nela.

3. Abra em uma janela própria, na raiz do projeto, para o usuário enxergar (acrescente a opção escolhida antes de `-Pausar`):

   ```powershell
   Start-Process powershell -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PWD\scripts\demonstracao.ps1`"", '-Pausar'
   ```

4. Acompanhe `%TEMP%\acai-demonstracao.log` (UTF-8). Leva cerca de 3 minutos. Terminou quando aparecer:
   - `Demonstração: N certo(s), M erro(s)`;
   - com `testes`, a linha `Testes: ...`;
   - uma linha com `ERRO:`, `ALGUM FALHOU`, `já havia uma aberta` ou `fechada antes do fim`.

   Não espere as janelas fecharem: o app fica aberto para o usuário mexer.

5. Conte o resultado em poucas linhas. Se algo falhou, diga o que foi e investigue a causa. Não conserte sem combinar.

## Regras

- Nunca aponte a demonstração para os dados reais da loja.
- Nada acumula no computador: a loja fictícia é uma pasta temporária única, apagada quando o app fecha. Não faça cópias dela.
- Mudou uma tela? Atualize `ferramentas/AcaiEstoque.Demonstracao/Roteiro.cs` e o teste equivalente em `UsoDasTelasTestes.cs`. Para conferir o roteiro sem abrir nada na tela, compile e rode o programa com `--ensaio`.
