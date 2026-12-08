using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;

namespace MoveVan.Api.Infrastructure.Persistence;

/// <summary>
/// Contexto único do monólito modular. Um só contexto permite que aprovação, auditoria e
/// outbox sejam gravadas na mesma transação SQL (adendo seções 21 e 22).
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<SessaoAutenticacao> SessoesAutenticacao => Set<SessaoAutenticacao>();
    public DbSet<TokenRecuperacaoSenha> TokensRecuperacaoSenha => Set<TokenRecuperacaoSenha>();
    public DbSet<Motorista> Motoristas => Set<Motorista>();
    public DbSet<CodigoMotoristaHistorico> CodigosMotorista => Set<CodigoMotoristaHistorico>();
    public DbSet<Passageiro> Passageiros => Set<Passageiro>();
    public DbSet<Endereco> Enderecos => Set<Endereco>();
    public DbSet<Veiculo> Veiculos => Set<Veiculo>();
    public DbSet<MoveVan.Api.Modules.EtaRouting.Domain.ChaveRotasMotorista> ChavesRotasMotorista =>
        Set<MoveVan.Api.Modules.EtaRouting.Domain.ChaveRotasMotorista>();
    public DbSet<VinculoMotoristaPassageiro> Vinculos => Set<VinculoMotoristaPassageiro>();
    public DbSet<SessaoAcompanhamento> SessoesAcompanhamento => Set<SessaoAcompanhamento>();
    public DbSet<MoveVan.Api.Modules.Location.Domain.SessaoCompartilhamento> SessoesCompartilhamento =>
        Set<MoveVan.Api.Modules.Location.Domain.SessaoCompartilhamento>();
    public DbSet<MoveVan.Api.Modules.Location.Domain.LocalizacaoMotorista> Localizacoes =>
        Set<MoveVan.Api.Modules.Location.Domain.LocalizacaoMotorista>();
    public DbSet<Auditoria> Auditorias => Set<Auditoria>();
    public DbSet<ParametroSistema> Parametros => Set<ParametroSistema>();
    public DbSet<DocumentoLegal> DocumentosLegais => Set<DocumentoLegal>();
    public DbSet<AceiteDocumento> AceitesDocumento => Set<AceiteDocumento>();
    public DbSet<SolicitacaoTitular> SolicitacoesTitular => Set<SolicitacaoTitular>();
    public DbSet<OutboxMensagem> Outbox => Set<OutboxMensagem>();
    public DbSet<Notificacao> Notificacoes => Set<Notificacao>();
    public DbSet<DispositivoUsuario> Dispositivos => Set<DispositivoUsuario>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("dbo");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Todos os horários do backend são UTC (AGENTS.md). Ao ler do banco, marca Kind = Utc.
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("datetime2(0)");
        configurationBuilder.Properties<DateTime?>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("datetime2(0)");
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
