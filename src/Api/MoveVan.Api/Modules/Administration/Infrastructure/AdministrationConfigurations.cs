using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Domain;

namespace MoveVan.Api.Modules.Administration.Infrastructure;

internal sealed class AuditoriaConfiguration : IEntityTypeConfiguration<Auditoria>
{
    public void Configure(EntityTypeBuilder<Auditoria> b)
    {
        // Trigger TR_Auditoria_Imutavel (criada na migration) impede UPDATE/DELETE.
        b.ToTable("Auditoria", t => t.HasTrigger("TR_Auditoria_Imutavel"));
        b.HasKey(a => a.Id).HasName("PK_Auditoria");
        b.Property(a => a.Acao).HasColumnType("varchar(60)").IsRequired();
        b.Property(a => a.Entidade).HasColumnType("varchar(60)").IsRequired();
        b.Property(a => a.EntidadeId).HasColumnType("varchar(64)").IsRequired();
        b.Property(a => a.DataHora).HasDefaultValueSql("SYSUTCDATETIME()");
        b.Property(a => a.ValoresAnteriores).HasColumnType("nvarchar(max)");
        b.Property(a => a.ValoresNovos).HasColumnType("nvarchar(max)");
        b.Property(a => a.Motivo).HasMaxLength(500);
        b.Property(a => a.CorrelationId).HasColumnType("varchar(64)");

        b.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId)
            .HasConstraintName("FK_Auditoria_Usuario").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(a => new { a.Entidade, a.EntidadeId, a.DataHora }).HasDatabaseName("IX_Auditoria_Entidade");
        b.HasIndex(a => a.DataHora).HasDatabaseName("IX_Auditoria_DataHora");
    }
}

internal sealed class ParametroSistemaConfiguration : IEntityTypeConfiguration<ParametroSistema>
{
    public void Configure(EntityTypeBuilder<ParametroSistema> b)
    {
        b.ToTable("ParametroSistema");
        b.HasKey(p => p.Chave).HasName("PK_ParametroSistema");
        b.Property(p => p.Chave).HasColumnType("varchar(60)");
        b.Property(p => p.Valor).HasMaxLength(200).IsRequired();
        b.Property(p => p.Descricao).HasMaxLength(300).IsRequired();

        b.HasOne<Usuario>().WithMany().HasForeignKey(p => p.AtualizadoPorUsuarioId)
            .HasConstraintName("FK_ParametroSistema_Usuario").OnDelete(DeleteBehavior.NoAction);

        // Valores iniciais do Apêndice A.
        b.HasData(CatalogoParametros.Todos.Select(d => new
        {
            d.Chave,
            Valor = d.ValorInicial,
            d.Descricao
        }));
    }
}
