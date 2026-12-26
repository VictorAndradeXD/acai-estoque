# Gera o instalador do Windows: roda os testes, compila em Release e monta o .exe com o Inno Setup.
# Uso (PowerShell, na pasta do projeto):  .\scripts\gerar-instalador.ps1
# Sem CI: se algum teste falhar, nada é gerado.
#
# Instalador de uma loja, já com o backup na nuvem configurado:
#   .\scripts\gerar-instalador.ps1 -Credenciais C:\caminho\loja.json
# (formato do nuvem.json com a chave aberta: conta_id, bucket, chave_acesso, chave_secreta).
# O .exe gerado CONTÉM a chave: trate-o como senha (pendrive, nunca WhatsApp/e-mail) e apague depois.
param([string]$Credenciais)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$csproj = 'src\AcaiEstoque\AcaiEstoque.csproj'
$versao = ([xml](Get-Content $csproj)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $versao) { throw "Versão não encontrada em $csproj" }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Falta o Inno Setup 6. Instale com: winget install JRSoftware.InnoSetup --scope user' }

Write-Host "Rodando os testes..." -ForegroundColor Cyan
dotnet test testes\AcaiEstoque.Testes -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Testes falharam: instalador NÃO gerado.' }

Write-Host "Compilando a versão $versao..." -ForegroundColor Cyan
$saida = 'publicar\app'
if (Test-Path $saida) { Remove-Item -Recurse -Force $saida }
dotnet publish $csproj -c Release -o $saida --nologo
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar.' }

Write-Host "Montando o instalador..." -ForegroundColor Cyan
$nome = "AcaiEstoque-$versao-instalador"
$extras = @()
if ($Credenciais) {
    $Credenciais = (Resolve-Path $Credenciais).Path
    $bucket = (Get-Content $Credenciais -Raw | ConvertFrom-Json).bucket
    if (-not $bucket) { throw "Sem 'bucket' em $Credenciais" }
    $nome = "AcaiEstoque-$versao-instalador-$bucket"
    $extras = @("/DCredenciais=$Credenciais", "/F$nome")
}
& $iscc /Q "/DVersao=$versao" "/DOrigem=..\$saida" @extras instalador\AcaiEstoque.iss
if ($LASTEXITCODE -ne 0) { throw 'Falha ao montar o instalador.' }

$destino = "instaladores\$nome.exe"
$tamanho = [math]::Round((Get-Item $destino).Length / 1MB, 1)
Write-Host ""
Write-Host "Instalador pronto: $(Resolve-Path $destino) ($tamanho MB)" -ForegroundColor Green
