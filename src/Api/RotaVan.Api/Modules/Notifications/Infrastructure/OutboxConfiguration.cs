using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Location.Domain;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Domain;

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
        b.HasIndex(o => o.DataCriacao).HasFilter("[DataProcessamento] IS NULL AND [DataFalha] IS NULL")
            .HasDatabaseName("IX_OutboxMensagem_Pendentes");
    }
}

internal sealed class NotificacaoConfiguration : IEntityTypeConfiguration<Notificacao>
{
    public void Configure(EntityTypeBuilder<Notificacao> b)
    {
        b.ToTable("Notificacao", t => t.HasCheckConstraint("CK_Notificacao_Status",
            "StatusEnvio IN ('PENDENTE','ENVIADA','FALHA','DESCARTADA')"));
        b.HasKey(n => n.Id).HasName("PK_Notificacao");
        b.Property(n => n.Tipo).HasColumnType("varchar(40)").IsRequired();
        b.Property(n => n.Titulo).HasMaxLength(120).IsRequired();
        b.Property(n => n.Mensagem).HasMaxLength(500).IsRequired();
        b.Property(n => n.ChaveIdempotencia).HasColumnType("varchar(200)").IsRequired();
        b.Property(n => n.StatusEnvio).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(n => n.Erro).HasMaxLength(1000);

        b.HasOne<Usuario>().WithMany().HasForeignKey(n => n.UsuarioId)
            .HasConstraintName("FK_Notificacao_Usuario").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<SessaoAcompanhamento>().WithMany().HasForeignKey(n => n.SessaoAcompanhamentoId)
            .HasConstraintName("FK_Notificacao_SessaoAcompanhamento").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<SessaoCompartilhamento>().WithMany().HasForeignKey(n => n.SessaoCompartilhamentoId)
            .HasConstraintName("FK_Notificacao_SessaoCompartilhamento").OnDelete(DeleteBehavior.NoAction);

        // Spec 7: idempotência — a mesma chave nunca gera duas notificações (retries e concorrência).
        b.HasIndex(n => n.ChaveIdempotencia, "UX_Notificacao_ChaveIdempotencia").IsUnique();
        b.HasIndex(n => new { n.UsuarioId, n.DataCriacao }, "IX_Notificacao_Usuario_Data").IsDescending(false, true);
        b.HasIndex(n => n.DataCriacao, "IX_Notificacao_Pendentes").HasFilter("[StatusEnvio] = 'PENDENTE'");
    }
}

internal sealed class DispositivoUsuarioConfiguration : IEntityTypeConfiguration<DispositivoUsuario>
{
    public void Configure(EntityTypeBuilder<DispositivoUsuario> b)
    {
        b.ToTable("DispositivoUsuario", t => t.HasCheckConstraint("CK_Dispositivo_Plataforma", "Plataforma IN ('ANDROID','IOS')"));
        b.HasKey(d => d.Id).HasName("PK_DispositivoUsuario");
        b.Property(d => d.TokenFcm).HasColumnName("TokenFCM").HasColumnType("varchar(512)").IsRequired();
        b.Property(d => d.Plataforma).HasConversion<string>().HasColumnType("varchar(10)");

        b.HasOne<Usuario>().WithMany().HasForeignKey(d => d.UsuarioId)
            .HasConstraintName("FK_DispositivoUsuario_Usuario").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(d => d.TokenFcm, "UX_DispositivoUsuario_Token").IsUnique();
        b.HasIndex(d => d.UsuarioId, "IX_DispositivoUsuario_Usuario_Ativo").HasFilter("[Ativo] = 1");
    }
}
