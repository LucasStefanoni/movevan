<#
  SOMENTE DESENVOLVIMENTO. Cria (ou reaproveita) um responsável e um motorista aprovados para testar o app,
  gravando as credenciais em src/Api/MoveVan.Api/App_Data/contas-app-dev.txt (fora do git).
  Requer a API em http://localhost:5053 e o administrador de dev-dados-exemplo.ps1.
#>
param([string]$Api = 'http://localhost:5053')
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path "$PSScriptRoot\..\.."
$appData = Join-Path $raiz 'src\Api\MoveVan.Api\App_Data'
$arquivo = Join-Path $appData 'contas-app-dev.txt'
if (Test-Path $arquivo) { "Contas já existem em $arquivo"; return }

function Novo-Cpf {
    do { $d = 1..9 | ForEach-Object { Get-Random -Maximum 10 } } while (($d | Select-Object -Unique).Count -eq 1)
    foreach ($n in 10, 11) { $s = 0; for ($i = 0; $i -lt $d.Count; $i++) { $s += $d[$i] * ($n - $i) }; $r = $s % 11; $d += $(if ($r -lt 2) { 0 } else { 11 - $r }) }
    -join $d
}
function Post($caminho, $corpo, $token) {
    $h = @{}; if ($token) { $h.Authorization = "Bearer $token" }
    Invoke-RestMethod -Method Post -Uri "$Api/api/v1$caminho" -Headers $h -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes(($corpo | ConvertTo-Json -Depth 5)))
}

$admin = Get-Content (Join-Path $appData 'admin-dev.txt') | ConvertFrom-StringData
$tokAdmin = (Post '/auth/login' @{ email = $admin.email; senha = $admin.senha }).accessToken
$docs = @((Invoke-RestMethod "$Api/api/v1/legal/documentos-vigentes").id)

$linhas = @()
foreach ($c in @(@{ tipo = 'RESPONSAVEL'; nome = 'Fernanda Teste' }, @{ tipo = 'MOTORISTA'; nome = 'Jorge Motorista' })) {
    $email = "$($c.tipo.ToLower()).app@movevan.dev"
    $senha = 'App' + (-join ((48..57) + (97..122) | Get-Random -Count 10 | ForEach-Object { [char]$_ })) + '7'
    $r = Post '/auth/register' @{ tipoUsuario = $c.tipo; nomeCompleto = $c.nome; email = $email; cpf = Novo-Cpf
        telefone = "119$(Get-Random -Minimum 10000000 -Maximum 99999999)"; senha = $senha; documentosAceitos = $docs }
    $decisao = Post "/admin/usuarios/$($r.id)/aprovar" @{} $tokAdmin
    $linhas += "$($c.tipo.ToLower())_email=$email", "$($c.tipo.ToLower())_senha=$senha"
    if ($decisao.codigoMotorista) { $linhas += "motorista_codigo=$($decisao.codigoMotorista)" }
}
$linhas | Set-Content -Encoding utf8 $arquivo
"Contas criadas. Credenciais em $arquivo"
