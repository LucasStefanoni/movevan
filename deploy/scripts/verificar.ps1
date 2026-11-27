<#
  Verificação completa antes de commit/deploy (substitui o CI enquanto não há integração com Azure/GitHub):
    1. build do backend tratando avisos como erro
    2. dependências .NET com vulnerabilidade conhecida
    3. testes unitários, de arquitetura e de integração (SQL Server local; MOVEVAN_TEST_SQLSERVER muda o servidor)
    4. dependências npm de produção com vulnerabilidade alta/crítica
    5. testes e build de produção do painel Angular
  Uso, na raiz do repositório:  .\deploy\scripts\verificar.ps1   (-SemIntegracao pula os testes que usam SQL Server)
#>
param([switch]$SemIntegracao)
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path "$PSScriptRoot\..\.."
$falhas = @()

function Etapa([string]$nome, [scriptblock]$acao) {
    Write-Host "`n=== $nome" -ForegroundColor Cyan
    $inicio = Get-Date
    & $acao
    if ($LASTEXITCODE -ne 0) { $script:falhas += $nome; Write-Host "FALHOU: $nome" -ForegroundColor Red }
    else { Write-Host ("ok ({0:N0} s)" -f ((Get-Date) - $inicio).TotalSeconds) -ForegroundColor Green }
}

Push-Location $raiz
try {
    Etapa 'Build .NET (avisos = erro)' { dotnet build --nologo -warnaserror -v quiet }
    Etapa 'Dependências .NET vulneráveis' {
        $saida = dotnet list package --vulnerable --include-transitive 2>&1
        $vulneraveis = $saida | Select-String '^\s+>'
        if ($vulneraveis) { $vulneraveis | ForEach-Object { Write-Host $_.Line }; $global:LASTEXITCODE = 1 } else { $global:LASTEXITCODE = 0 }
    }
    if ($SemIntegracao) {
        Etapa 'Testes .NET (sem integração)' { dotnet test --nologo --no-build --filter 'FullyQualifiedName!~IntegrationTests' }
    } else {
        Etapa 'Testes .NET' { dotnet test --nologo --no-build }
    }

    Push-Location 'frontend\admin-angular'
    try {
        Etapa 'Dependências npm vulneráveis (produção)' { npm audit --omit=dev --audit-level=high }
        Etapa 'Testes Angular' { npx ng test --watch=false }
        Etapa 'Build Angular (produção)' { npx ng build --configuration production }
    } finally { Pop-Location }
} finally { Pop-Location }

if ($falhas.Count -gt 0) { Write-Host "`nFalhas: $($falhas -join ', ')" -ForegroundColor Red; exit 1 }
Write-Host "`nTudo verificado." -ForegroundColor Green
