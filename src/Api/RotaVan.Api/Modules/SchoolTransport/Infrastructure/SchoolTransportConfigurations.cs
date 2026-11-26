using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.SchoolTransport.Domain;

namespace RotaVan.Api.Modules.SchoolTransport.Infrastructure;

internal sealed class MotoristaConfiguration : IEntityTypeConfiguration<Motorista>
{
    public void Configure(EntityTypeBuilder<Motorista> b)
    {
        b.ToTable("Motorista");
        b.HasKey(m => m.Id).HasName("PK_Motorista");
        b.HasOne<Usuario>().WithOne().HasForeignKey<Motorista>(m => m.UsuarioId)
            .HasConstraintName("FK_Motorista_Usuario").OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(m => m.UsuarioId).IsUnique().HasDatabaseName("UQ_Motorista_Usuario");
    }
}

internal sealed class PassageiroConfiguration : IEntityTypeConfiguration<Passageiro>
{
    public void Configure(EntityTypeBuilder<Passageiro> b)
    {
        b.ToTable("Passageiro");
        b.HasKey(p => p.Id).HasName("PK_Passageiro");
        b.Property(p => p.NomeCompleto).HasMaxLength(150).IsRequired();
        b.Property(p => p.DataNascimento).HasColumnType("date");
        b.Property(p => p.DataCadastro).HasDefaultValueSql("SYSUTCDATETIME()");

        b.HasOne<Usuario>().WithMany().HasForeignKey(p => p.ResponsavelUsuarioId)
            .HasConstraintName("FK_Passageiro_Responsavel").OnDelete(DeleteBehavior.NoAction);

        b.HasOne(p => p.Endereco).WithOne().HasForeignKey<Endereco>(e => e.PassageiroId)
            .HasConstraintName("FK_Endereco_Passageiro").OnDelete(DeleteBehavior.NoAction);

        // Toda consulta de passageiro filtra pelo responsável autenticado.
        b.HasIndex(p => new { p.ResponsavelUsuarioId, p.Ativo }).HasDatabaseName("IX_Passageiro_Responsavel");
    }
}

internal sealed class EnderecoConfiguration : IEntityTypeConfiguration<Endereco>
{
    public void Configure(EntityTypeBuilder<Endereco> b)
    {
        b.ToTable("Endereco", t =>
        {
            t.HasCheckConstraint("CK_Endereco_CEP", "LEN(CEP) = 8 AND CEP NOT LIKE '%[^0-9]%'");
            t.HasCheckConstraint("CK_Endereco_Latitude", "Latitude BETWEEN -90 AND 90");
            t.HasCheckConstraint("CK_Endereco_Longitude", "Longitude BETWEEN -180 AND 180");
            t.HasCheckConstraint("CK_Endereco_Coordenada_Definida", "NOT (Latitude = 0 AND Longitude = 0)");
        });

        b.HasKey(e => e.Id).HasName("PK_Endereco");
        b.Property(e => e.Cep).HasColumnName("CEP").HasColumnType("char(8)");
        b.Property(e => e.Logradouro).HasMaxLength(200).IsRequired();
        b.Property(e => e.Numero).HasMaxLength(20).IsRequired();
        b.Property(e => e.Complemento).HasMaxLength(100);
        b.Property(e => e.Bairro).HasMaxLength(100).IsRequired();
        b.Property(e => e.Cidade).HasMaxLength(100).IsRequired();
        b.Property(e => e.Estado).HasColumnType("char(2)");
        b.Property(e => e.Pais).HasColumnType("char(2)");
        b.Property(e => e.Condominio).HasMaxLength(100);
        b.Property(e => e.Bloco).HasMaxLength(50);
        b.Property(e => e.Unidade).HasMaxLength(50);
        b.Property(e => e.Referencia).HasMaxLength(300);
        b.Property(e => e.Latitude).HasPrecision(10, 7);
        b.Property(e => e.Longitude).HasPrecision(10, 7);

        b.HasIndex(e => e.PassageiroId).IsUnique().HasDatabaseName("UQ_Endereco_Passageiro");
    }
}

internal sealed class VeiculoConfiguration : IEntityTypeConfiguration<Veiculo>
{
    public void Configure(EntityTypeBuilder<Veiculo> b)
    {
        b.ToTable("Veiculo", t =>
        {
            t.HasCheckConstraint("CK_Veiculo_Placa",
                "LEN(Placa) = 7 AND Placa LIKE '[A-Z][A-Z][A-Z][0-9][A-Z0-9][0-9][0-9]'");
            t.HasCheckConstraint("CK_Veiculo_Ano", "Ano BETWEEN 1980 AND 2100");
        });

        b.HasKey(v => v.Id).HasName("PK_Veiculo");
        b.Property(v => v.Modelo).HasMaxLength(100).IsRequired();
        b.Property(v => v.Placa).HasColumnType("varchar(7)").IsRequired();
        b.Property(v => v.Cor).HasMaxLength(30).IsRequired();
        b.Property(v => v.DataCadastro).HasDefaultValueSql("SYSUTCDATETIME()");

        b.HasOne<Motorista>().WithOne().HasForeignKey<Veiculo>(v => v.MotoristaId)
            .HasConstraintName("FK_Veiculo_Motorista").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(v => v.MotoristaId).IsUnique().HasDatabaseName("UQ_Veiculo_Motorista");
        b.HasIndex(v => v.Placa).IsUnique().HasDatabaseName("UX_Veiculo_Placa");
    }
}

internal sealed class VinculoConfiguration : IEntityTypeConfiguration<VinculoMotoristaPassageiro>
{
    public void Configure(EntityTypeBuilder<VinculoMotoristaPassageiro> b)
    {
        b.ToTable("VinculoMotoristaPassageiro", t =>
        {
            t.HasCheckConstraint("CK_Vinculo_Status",
                "Status IN ('PENDENTE','APROVADO','REJEITADO','CANCELADO','ENCERRADO')");
            t.HasCheckConstraint("CK_Vinculo_Aprovacao",
                "Status NOT IN ('APROVADO','ENCERRADO') OR (DataAprovacao IS NOT NULL AND AprovadoPorUsuarioId IS NOT NULL)");
            t.HasCheckConstraint("CK_Vinculo_Rejeicao",
                "Status <> 'REJEITADO' OR (DataRejeicao IS NOT NULL AND RejeitadoPorUsuarioId IS NOT NULL AND MotivoRejeicao IS NOT NULL)");
            t.HasCheckConstraint("CK_Vinculo_Cancelamento", "Status <> 'CANCELADO' OR DataCancelamento IS NOT NULL");
            t.HasCheckConstraint("CK_Vinculo_Encerramento",
                "Status <> 'ENCERRADO' OR (DataEncerramento IS NOT NULL AND MotivoEncerramento IS NOT NULL)");
        });

        b.HasKey(v => v.Id).HasName("PK_VinculoMotoristaPassageiro");
        b.Property(v => v.Status).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(v => v.MotivoRejeicao).HasMaxLength(VinculoMotoristaPassageiro.MotivoMaximo);
        b.Property(v => v.MotivoEncerramento).HasMaxLength(VinculoMotoristaPassageiro.MotivoMaximo);
        b.Property(v => v.RowVersion).IsRowVersion();

        b.HasOne<Motorista>().WithMany().HasForeignKey(v => v.MotoristaId)
            .HasConstraintName("FK_Vinculo_Motorista").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Passageiro>().WithMany().HasForeignKey(v => v.PassageiroId)
            .HasConstraintName("FK_Vinculo_Passageiro").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Usuario>().WithMany().HasForeignKey(v => v.SolicitadoPorUsuarioId)
            .HasConstraintName("FK_Vinculo_SolicitadoPor").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Usuario>().WithMany().HasForeignKey(v => v.AprovadoPorUsuarioId)
            .HasConstraintName("FK_Vinculo_AprovadoPor").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Usuario>().WithMany().HasForeignKey(v => v.RejeitadoPorUsuarioId)
            .HasConstraintName("FK_Vinculo_RejeitadoPor").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Usuario>().WithMany().HasForeignKey(v => v.EncerradoPorUsuarioId)
            .HasConstraintName("FK_Vinculo_EncerradoPor").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<VinculoMotoristaPassageiro>().WithMany().HasForeignKey(v => v.VinculoSubstituidoId)
            .HasConstraintName("FK_Vinculo_Substituido").OnDelete(DeleteBehavior.NoAction);

        // RN-04: um vínculo aprovado por passageiro; adendo 19.3: uma solicitação pendente por passageiro.
        b.HasIndex(v => v.PassageiroId, "UX_Vinculo_Passageiro_Aprovado").IsUnique().HasFilter("[Status] = 'APROVADO'");
        b.HasIndex(v => v.PassageiroId, "UX_Vinculo_Passageiro_Pendente").IsUnique().HasFilter("[Status] = 'PENDENTE'");
        // RN-05: contagem de ocupação por motorista.
        b.HasIndex(v => new { v.MotoristaId, v.Status }).HasDatabaseName("IX_Vinculo_Motorista_Status");
        b.HasIndex(v => new { v.Status, v.DataSolicitacao }).HasDatabaseName("IX_Vinculo_Status_Data");
    }
}

internal sealed class SessaoAcompanhamentoConfiguration : IEntityTypeConfiguration<SessaoAcompanhamento>
{
    public void Configure(EntityTypeBuilder<SessaoAcompanhamento> b)
    {
        b.ToTable("SessaoAcompanhamento", t =>
        {
            t.HasCheckConstraint("CK_SessaoAcompanhamento_Status",
                "Status IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO','ENCERRADO','CANCELADO')");
            t.HasCheckConstraint("CK_SessaoAcompanhamento_Fim",
                "(Status IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO') AND DataFim IS NULL AND MotivoEncerramento IS NULL) OR " +
                "(Status IN ('ENCERRADO','CANCELADO') AND DataFim IS NOT NULL AND MotivoEncerramento IS NOT NULL)");
            t.HasCheckConstraint("CK_SessaoAcompanhamento_Destino",
                "DestinoLatitude BETWEEN -90 AND 90 AND DestinoLongitude BETWEEN -180 AND 180");
            t.HasCheckConstraint("CK_SessaoAcompanhamento_Eta", "EtaAtualMinutos IS NULL OR EtaAtualMinutos >= 0");
            t.HasCheckConstraint("CK_SessaoAcompanhamento_Limiar", "MenorLimiarAlertado IS NULL OR MenorLimiarAlertado > 0");
        });

        b.HasKey(s => s.Id).HasName("PK_SessaoAcompanhamento");
        b.Property(s => s.Status).HasConversion<string>().HasColumnType("varchar(30)");
        b.Property(s => s.MotivoEncerramento).HasConversion<string>().HasColumnType("varchar(40)");
        b.Property(s => s.DestinoLatitude).HasPrecision(10, 7);
        b.Property(s => s.DestinoLongitude).HasPrecision(10, 7);
        b.Property(s => s.DestinoEnderecoSnapshot).HasMaxLength(SessaoAcompanhamento.SnapshotMaximo).IsRequired();
        b.Property(s => s.DataUltimaLocalizacao).HasColumnType("datetime2(3)");

        b.HasOne<VinculoMotoristaPassageiro>().WithMany().HasForeignKey(s => s.VinculoId)
            .HasConstraintName("FK_SessaoAcompanhamento_Vinculo").OnDelete(DeleteBehavior.NoAction);

        // RN-11: uma sessão aberta por vínculo.
        b.HasIndex(s => s.VinculoId, "UX_SessaoAcompanhamento_Vinculo_Aberta").IsUnique()
            .HasFilter("[Status] IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO')");
        b.HasIndex(s => new { s.VinculoId, s.DataInicio }, "IX_SessaoAcompanhamento_Vinculo_Inicio");
        // Fase 6: varredura de sessões abertas para ETA e espera prolongada.
        b.HasIndex(s => s.DataReferenciaEspera, "IX_SessaoAcompanhamento_Abertas")
            .HasFilter("[Status] IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO')");
    }
}

internal sealed class CodigoMotoristaHistoricoConfiguration : IEntityTypeConfiguration<CodigoMotoristaHistorico>
{
    public void Configure(EntityTypeBuilder<CodigoMotoristaHistorico> b)
    {
        b.ToTable("CodigoMotoristaHistorico", t =>
            t.HasCheckConstraint("CK_CodigoMotorista_Formato",
                "LEN(Codigo) = 4 AND Codigo NOT LIKE '%[^0-9]%' AND Codigo <> '0000'"));

        b.HasKey(c => c.Codigo).HasName("PK_CodigoMotoristaHistorico");
        b.Property(c => c.Codigo).HasColumnType("char(4)");
        b.Property(c => c.ReservadoEm).HasDefaultValueSql("SYSUTCDATETIME()");

        b.HasOne<Motorista>().WithOne().HasForeignKey<CodigoMotoristaHistorico>(c => c.MotoristaId)
            .HasConstraintName("FK_CodigoMotorista_Motorista").OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(c => c.MotoristaId).IsUnique().HasDatabaseName("UQ_CodigoMotorista_Motorista");
    }
}
