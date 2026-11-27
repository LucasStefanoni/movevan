using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;

namespace MoveVan.Api.Modules.Location.Infrastructure;

internal sealed class SessaoCompartilhamentoConfiguration : IEntityTypeConfiguration<SessaoCompartilhamento>
{
    public void Configure(EntityTypeBuilder<SessaoCompartilhamento> b)
    {
        b.ToTable("SessaoCompartilhamento", t =>
        {
            t.HasCheckConstraint("CK_SessaoCompartilhamento_Status", "Status IN ('ATIVA','ENCERRADA')");
            t.HasCheckConstraint("CK_SessaoCompartilhamento_Datas",
                "(Status = 'ATIVA' AND DataFim IS NULL) OR (Status = 'ENCERRADA' AND DataFim IS NOT NULL)");
            t.HasCheckConstraint("CK_SessaoCompartilhamento_Motivo",
                "MotivoEncerramento IS NULL OR MotivoEncerramento IN ('MOTORISTA','CONTA_SUSPENSA')");
        });

        b.HasKey(s => s.Id).HasName("PK_SessaoCompartilhamento");
        b.Property(s => s.Status).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(s => s.MotivoEncerramento).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(s => s.UltimaLatitude).HasPrecision(10, 7);
        b.Property(s => s.UltimaLongitude).HasPrecision(10, 7);
        b.Property(s => s.UltimaPrecisaoMetros).HasPrecision(8, 2);
        b.Property(s => s.DataUltimaCaptura).HasColumnType("datetime2(3)");
        b.Property(s => s.DataUltimoRecebimento).HasColumnType("datetime2(3)");

        b.HasOne<Motorista>().WithMany().HasForeignKey(s => s.MotoristaId)
            .HasConstraintName("FK_SessaoCompartilhamento_Motorista").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(s => s.MotoristaId, "UX_SessaoCompartilhamento_Motorista_Ativa").IsUnique()
            .HasFilter("[Status] = 'ATIVA'");
        b.HasIndex(s => new { s.MotoristaId, s.DataInicio }, "IX_SessaoCompartilhamento_Motorista_Inicio")
            .IsDescending(false, true);
        b.HasIndex(s => s.DataUltimoRecebimento, "IX_SessaoCompartilhamento_UltimoRecebimento")
            .HasFilter("[UltimaLatitude] IS NOT NULL");
    }
}

internal sealed class LocalizacaoMotoristaConfiguration : IEntityTypeConfiguration<LocalizacaoMotorista>
{
    public void Configure(EntityTypeBuilder<LocalizacaoMotorista> b)
    {
        b.ToTable("LocalizacaoMotorista", t =>
        {
            t.HasCheckConstraint("CK_Localizacao_Latitude", "Latitude BETWEEN -90 AND 90");
            t.HasCheckConstraint("CK_Localizacao_Longitude", "Longitude BETWEEN -180 AND 180");
            t.HasCheckConstraint("CK_Localizacao_Precisao", "PrecisaoMetros IS NULL OR PrecisaoMetros >= 0");
        });

        b.HasKey(l => l.Id).HasName("PK_LocalizacaoMotorista");
        b.Property(l => l.Latitude).HasPrecision(10, 7);
        b.Property(l => l.Longitude).HasPrecision(10, 7);
        b.Property(l => l.PrecisaoMetros).HasPrecision(8, 2);
        b.Property(l => l.DataCaptura).HasColumnType("datetime2(3)");
        b.Property(l => l.DataRegistro).HasColumnType("datetime2(3)");

        b.HasOne<SessaoCompartilhamento>().WithMany().HasForeignKey(l => l.SessaoCompartilhamentoId)
            .HasConstraintName("FK_LocalizacaoMotorista_Sessao").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(l => new { l.SessaoCompartilhamentoId, l.DataCaptura }, "IX_LocalizacaoMotorista_Sessao_Data")
            .IsDescending(false, true)
            .IncludeProperties(l => new { l.Latitude, l.Longitude, l.PrecisaoMetros });
        b.HasIndex(l => l.DataRegistro, "IX_LocalizacaoMotorista_DataRegistro");
    }
}
