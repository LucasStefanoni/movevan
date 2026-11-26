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
