# Mostra o programa funcionando: roda os testes e depois abre o app com uma loja fictícia, que se usa sozinho.
# Uso (PowerShell, na pasta do projeto):  .\scripts\demonstracao.ps1
#   -SoTestes   só os testes, sem abrir o app
#   -SoApp      só o app, sem os testes
#   -Pausar     espera um Enter no fim (para quando a janela foi aberta só para isto)
#
# Não usa os dados da loja e não acumula nada: a loja fictícia fica em %TEMP%\acai-demonstracao, apagada
# quando o app fecha, e o resultado em %TEMP%\acai-demonstracao.log, substituído a cada vez.
param([switch]$SoTestes, [switch]$SoApp, [switch]$Pausar)
$ErrorActionPreference = 'Stop'
$projeto = Split-Path $PSScriptRoot
$resultado = Join-Path $env:TEMP 'acai-demonstracao.log'
$utf8 = New-Object Text.UTF8Encoding $false

function Write-Resultado($linha, $cor) {
    Write-Host $linha -ForegroundColor $cor
    [IO.File]::AppendAllText($resultado, "$linha`r`n", $utf8)
}

$codigo = 0
Push-Location $projeto
try {
    [IO.File]::WriteAllText($resultado, '', $utf8)

    if (-not $SoApp) {
        Write-Host 'Rodando os testes do programa...' -ForegroundColor Cyan
        dotnet test testes\AcaiEstoque.Testes -c Release --nologo --logger 'console;verbosity=normal'
        if ($LASTEXITCODE -eq 0) { Write-Resultado 'Testes: todos passaram' Green }
        else { $codigo = 1; Write-Resultado 'Testes: ALGUM FALHOU (veja acima)' Red }
    }

    if (-not $SoTestes -and $codigo -eq 0) {
        Write-Host 'Preparando a demonstração...' -ForegroundColor Cyan
        dotnet build ferramentas\AcaiEstoque.Demonstracao -c Release --nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'A demonstração não compilou.' }
        $exe = Join-Path $projeto 'ferramentas\AcaiEstoque.Demonstracao\bin\Release\net48\AcaiEstoque.Demonstracao.exe'
        $app = Start-Process $exe -ArgumentList "`"$resultado`"" -PassThru
        $null = $app.Handle   # sem isto, o Windows PowerShell não informa o código de saída
        Write-Host 'Demonstração aberta. Quando terminar, é só fechar a janela do app.' -ForegroundColor Cyan
        $app.WaitForExit()
        $codigo = $app.ExitCode
        if ($codigo -eq 0) { Write-Host 'Demonstração: deu tudo certo. Os dados fictícios foram apagados.' -ForegroundColor Green }
        elseif ($codigo -eq 2) { Write-Resultado 'Demonstração: já havia uma aberta' Yellow }
        else { Write-Resultado 'Demonstração: teve erro ou foi fechada antes do fim' Red }
    }
}
catch {
    $codigo = 1
    Write-Resultado "ERRO: $_" Red
}
finally {
    Pop-Location
    if ($Pausar) { Read-Host 'Pressione Enter para fechar' | Out-Null }
}
exit $codigo
