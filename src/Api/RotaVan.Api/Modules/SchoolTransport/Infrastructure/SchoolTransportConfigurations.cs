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
