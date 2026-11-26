using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Legal.Domain;

namespace RotaVan.Api.Modules.Legal.Infrastructure;

internal sealed class DocumentoLegalConfiguration : IEntityTypeConfiguration<DocumentoLegal>
{
    public void Configure(EntityTypeBuilder<DocumentoLegal> b)
    {
        b.ToTable("DocumentoLegal", t =>
            t.HasCheckConstraint("CK_DocumentoLegal_Tipo", "TipoDocumento IN ('TERMOS_USO','POLITICA_PRIVACIDADE')"));
        b.HasKey(d => d.Id).HasName("PK_DocumentoLegal");
        b.Property(d => d.TipoDocumento).HasConversion<string>().HasColumnType("varchar(30)");
        b.Property(d => d.Versao).HasColumnType("varchar(20)").IsRequired();
        b.Property(d => d.Conteudo).HasColumnType("nvarchar(max)").IsRequired();

        b.HasIndex(d => new { d.TipoDocumento, d.Versao }).IsUnique().HasDatabaseName("UX_DocumentoLegal_Tipo_Versao");
        b.HasIndex(d => d.TipoDocumento).IsUnique().HasFilter("[Ativo] = 1")
            .HasDatabaseName("UX_DocumentoLegal_Tipo_Ativo");
    }
}

internal sealed class AceiteDocumentoConfiguration : IEntityTypeConfiguration<AceiteDocumento>
{
    public void Configure(EntityTypeBuilder<AceiteDocumento> b)
    {
        b.ToTable("AceiteDocumento");
        b.HasKey(a => a.Id).HasName("PK_AceiteDocumento");
        b.Property(a => a.IpOrigem).HasColumnType("varchar(45)");

        b.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId)
            .HasConstraintName("FK_AceiteDocumento_Usuario").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<DocumentoLegal>().WithMany().HasForeignKey(a => a.DocumentoLegalId)
            .HasConstraintName("FK_AceiteDocumento_DocumentoLegal").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<RotaVan.Api.Modules.SchoolTransport.Domain.Passageiro>().WithMany().HasForeignKey(a => a.PassageiroId)
            .HasConstraintName("FK_AceiteDocumento_Passageiro").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(a => new { a.UsuarioId, a.DocumentoLegalId }).HasDatabaseName("IX_AceiteDocumento_Usuario");
    }
}
