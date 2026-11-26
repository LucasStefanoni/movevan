using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RotaVan.Api.Modules.Notifications.Domain;

namespace RotaVan.Api.Modules.Notifications.Infrastructure;

internal sealed class OutboxConfiguration : IEntityTypeConfiguration<OutboxMensagem>
{
    public void Configure(EntityTypeBuilder<OutboxMensagem> b)
    {
        b.ToTable("OutboxMensagem");
        b.HasKey(o => o.Id).HasName("PK_OutboxMensagem");
        b.Property(o => o.Tipo).HasColumnType("varchar(100)").IsRequired();
        b.Property(o => o.Payload).HasColumnType("nvarchar(max)").IsRequired();
        b.Property(o => o.ChaveIdempotencia).HasColumnType("varchar(200)").IsRequired();
        b.Property(o => o.UltimoErro).HasMaxLength(2000);

        b.HasIndex(o => o.ChaveIdempotencia).IsUnique().HasDatabaseName("UX_OutboxMensagem_ChaveIdempotencia");
        b.HasIndex(o => o.DataCriacao).HasFilter("[DataProcessamento] IS NULL")
            .HasDatabaseName("IX_OutboxMensagem_Pendentes");
    }
}
