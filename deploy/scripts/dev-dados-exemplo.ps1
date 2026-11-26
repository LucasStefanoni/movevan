<#
  SOMENTE DESENVOLVIMENTO. Cria dados de exemplo no banco local via API (que precisa estar rodando em
  http://localhost:5053) e um administrador de desenvolvimento, se ainda não existir.
  A senha do administrador é gerada aleatoriamente e gravada em src/Api/RotaVan.Api/App_Data/admin-dev.txt
  (pasta ignorada pelo git). Nunca use em produção.
#>
param([string]$Api = 'http://localhost:5053')
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path "$PSScriptRoot\..\.."
$appData = Join-Path $raiz 'src\Api\RotaVan.Api\App_Data'
$arquivoAdmin = Join-Path $appData 'admin-dev.txt'

function Novo-Cpf {
    do { $d = 1..9 | ForEach-Object { Get-Random -Maximum 10 } } while (($d | Select-Object -Unique).Count -eq 1)
    foreach ($n in 10, 11) {
        $soma = 0; for ($i = 0; $i -lt $d.Count; $i++) { $soma += $d[$i] * ($n - $i) }
        $r = $soma % 11; $d += $(if ($r -lt 2) { 0 } else { 11 - $r })
    }
    -join $d
}
function Nova-Senha { 'Dev' + (-join ((48..57) + (97..122) | Get-Random -Count 12 | ForEach-Object { [char]$_ })) + '9' }
function Post($caminho, $corpo, $token) {
    $h = @{}; if ($token) { $h.Authorization = "Bearer $token" }
    Invoke-RestMethod -Method Post -Uri "$Api$caminho" -Headers $h -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes(($corpo | ConvertTo-Json -Depth 5)))
}
function Login($email, $senha) { (Post '/api/v1/auth/login' @{ email = $email; senha = $senha }).accessToken }

# ---- administrador de desenvolvimento
New-Item -ItemType Directory -Force $appData | Out-Null
if (-not (Test-Path $arquivoAdmin)) {
    $senhaAdmin = Nova-Senha
    $env:ROTAVAN_ADMIN_NOME = 'Administrador Dev'; $env:ROTAVAN_ADMIN_EMAIL = 'admin@rotavan.dev'
    $env:ROTAVAN_ADMIN_CPF = Novo-Cpf; $env:ROTAVAN_ADMIN_SENHA = $senhaAdmin
    dotnet run --project (Join-Path $raiz 'src\Api\RotaVan.Api') --no-build -- provisionar-admin | Out-Host
    Remove-Item Env:ROTAVAN_ADMIN_SENHA
    "email=admin@rotavan.dev`nsenha=$senhaAdmin" | Set-Content -Encoding utf8 $arquivoAdmin
}
$cred = Get-Content $arquivoAdmin | ConvertFrom-StringData
$admin = Login $cred.email $cred.senha
$docs = (Invoke-RestMethod "$Api/api/v1/legal/documentos-vigentes").id

function Registrar($tipo, $nome) {
    $senha = Nova-Senha; $email = "$($tipo.ToLower()).$(Get-Random -Maximum 99999)@rotavan.dev"
    $r = Post '/api/v1/auth/register' @{ tipoUsuario = $tipo; nomeCompleto = $nome; email = $email; cpf = Novo-Cpf
        telefone = "119$(Get-Random -Minimum 10000000 -Maximum 99999999)"; senha = $senha; documentosAceitos = @($docs) }
    [pscustomobject]@{ Id = $r.id; Email = $email; Senha = $senha }
}

# ---- motorista aprovado + responsável aprovado com solicitação de vínculo pendente
$motorista = Registrar 'MOTORISTA' 'Carlos Pereira'
$codigo = (Post "/api/v1/admin/usuarios/$($motorista.Id)/aprovar" @{} $admin).codigoMotorista
$motoristaToken = Login $motorista.Email $motorista.Senha
Invoke-RestMethod -Method Put -Uri "$Api/api/v1/motorista/veiculo" -Headers @{ Authorization = "Bearer $motoristaToken" } `
    -ContentType 'application/json' -Body (@{ modelo = 'Sprinter 416'; placa = "VAN$(Get-Random -Minimum 1000 -Maximum 9999)"; ano = 2022; cor = 'Branca' } | ConvertTo-Json) | Out-Null

$responsavel = Registrar 'RESPONSAVEL' 'Mariana Souza'
Post "/api/v1/admin/usuarios/$($responsavel.Id)/aprovar" @{} $admin | Out-Null
$respToken = Login $responsavel.Email $responsavel.Senha
$passageiro = Post '/api/v1/passageiros' @{ nomeCompleto = 'Lucas Souza'; dataNascimento = '2017-03-14'; endereco = @{
    cep = '01310100'; logradouro = 'Avenida Paulista'; numero = '1000'; bairro = 'Bela Vista'; cidade = 'São Paulo'; estado = 'SP'
    condominio = 'Edifício Central'; bloco = 'B'; unidade = '52'; referencia = 'Portaria da Rua Pamplona'
    latitude = -23.56135; longitude = -46.65634 } } $respToken
$vinculo = Post '/api/v1/vinculos' @{ passageiroId = $passageiro.id; codigoMotorista = $codigo } $respToken

# ---- cadastros aguardando análise
$pendente = Registrar 'MOTORISTA' 'Roberto Lima'
Registrar 'RESPONSAVEL' 'Juliana Alves' | Out-Null

"Dados criados: motorista aprovado (código $codigo), vínculo pendente #$($vinculo.id), 2 cadastros pendentes (ex.: #$($pendente.Id))."
"Credenciais do administrador de desenvolvimento: $arquivoAdmin"
