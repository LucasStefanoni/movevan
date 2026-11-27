<#
  Teste de restauração no SQL Server local (Windows): faz backup do banco, restaura numa cópia,
  compara contagens das tabelas, aplica o script de usuário da aplicação e confere as permissões
  (auditoria imutável), e remove a cópia. Mesmo procedimento do restaurar.sh, sem Docker.
    .\teste-restauracao.ps1 [-Servidor .\SQLEXPRESS] [-Banco MoveVan_Dev]
#>
param([string]$Servidor = '.\SQLEXPRESS', [string]$Banco = 'MoveVan_Dev')
$ErrorActionPreference = 'Stop'
$copia = "${Banco}_RestoreTest"
$cs = "Server=$Servidor;Database=master;Trusted_Connection=True;TrustServerCertificate=True"

function Sql([string]$comando, [string]$db = 'master') {
    $c = New-Object System.Data.SqlClient.SqlConnection ($cs -replace 'Database=master', "Database=$db"); $c.Open()
    try { $cmd = $c.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $comando
          $t = New-Object System.Data.DataTable; $t.Load($cmd.ExecuteReader()); return ,$t }
    finally { $c.Close() }
}

$pasta = (Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000)) AS p").Rows[0].p
$arquivo = Join-Path $pasta "$Banco-teste-$(Get-Date -Format yyyyMMddHHmmss).bak"
$dados = (Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000)) AS p").Rows[0].p

Write-Host "1/5 Backup de $Banco com CHECKSUM"
Sql "BACKUP DATABASE [$Banco] TO DISK = N'$arquivo' WITH CHECKSUM, INIT; RESTORE VERIFYONLY FROM DISK = N'$arquivo' WITH CHECKSUM;" | Out-Null

Write-Host "2/5 Restauração em $copia"
$arquivos = Sql "RESTORE FILELISTONLY FROM DISK = N'$arquivo'"
$moves = ($arquivos.Rows | ForEach-Object {
    $ext = if ($_.Type -eq 'L') { '_log.ldf' } else { '.mdf' }
    "MOVE N'$($_.LogicalName)' TO N'$(Join-Path $dados "$copia$ext")'" }) -join ', '
Sql "RESTORE DATABASE [$copia] FROM DISK = N'$arquivo' WITH $moves, REPLACE, CHECKSUM, RECOVERY;" | Out-Null

Write-Host "3/5 Comparação de contagens"
$tabelas = (Sql "SELECT name FROM sys.tables WHERE is_ms_shipped = 0 ORDER BY name" $Banco).Rows | ForEach-Object { $_.name }
$divergencias = 0
foreach ($t in $tabelas) {
    $o = (Sql "SELECT COUNT_BIG(*) AS n FROM dbo.[$t]" $Banco).Rows[0].n
    $r = (Sql "SELECT COUNT_BIG(*) AS n FROM dbo.[$t]" $copia).Rows[0].n
    if ($o -ne $r) { $divergencias++; Write-Host "   DIVERGENTE ${t}: $o x $r" -ForegroundColor Red }
}
Write-Host "   $($tabelas.Count) tabelas comparadas, $divergencias divergência(s)"

Write-Host "4/5 Permissões do usuário da aplicação (deploy/sql/usuario-aplicacao.sql)"
$senha = 'Tst' + [guid]::NewGuid().ToString('N') + '!a1'
$script = Get-Content (Join-Path $PSScriptRoot '..\sql\usuario-aplicacao.sql') -Raw
$script = $script.Replace('$(BANCO)', $copia).Replace('$(SENHA_APP)', $senha)
# Cada lote roda numa conexão ao banco copiado (o USE de um lote não vale para o próximo).
foreach ($lote in ($script -split '(?m)^\s*GO\s*$') | Where-Object { $_.Trim() }) { Sql $lote $copia | Out-Null }

function NumeroErro($erro) { $e = $erro.Exception; while ($e -and -not ($e -is [System.Data.SqlClient.SqlException])) { $e = $e.InnerException }; if ($e) { $e.Number } }
$leitura = (Sql "EXECUTE AS LOGIN = 'movevan_app'; SELECT COUNT(*) AS n FROM dbo.Usuario; REVERT;" $copia).Rows[0].n
$apagarNegado = $false
try { Sql "EXECUTE AS LOGIN = 'movevan_app'; DELETE FROM dbo.Auditoria; REVERT;" $copia | Out-Null } catch { $apagarNegado = (NumeroErro $_) -eq 229 }
$ddlNegado = $false
try { Sql "EXECUTE AS LOGIN = 'movevan_app'; CREATE TABLE dbo.Intrusa (Id int); REVERT;" $copia | Out-Null } catch { $ddlNegado = (NumeroErro $_) -in 262, 2760, 229 }
Write-Host "   leitura ok ($leitura usuários) | DELETE em Auditoria negado: $apagarNegado | DDL negado: $ddlNegado"

Write-Host "5/5 Limpeza"
Sql "ALTER DATABASE [$copia] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$copia]; IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'movevan_app') DROP LOGIN movevan_app;" | Out-Null
Remove-Item $arquivo -ErrorAction SilentlyContinue

if ($divergencias -gt 0 -or -not $apagarNegado -or -not $ddlNegado) { Write-Host 'FALHOU' -ForegroundColor Red; exit 1 }
Write-Host 'Restauração e permissões verificadas.' -ForegroundColor Green
