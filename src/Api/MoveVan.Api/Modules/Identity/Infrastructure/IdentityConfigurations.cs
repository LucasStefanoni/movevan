using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoveVan.Api.Modules.Identity.Domain;

namespace MoveVan.Api.Modules.Identity.Infrastructure;

internal sealed class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.ToTable("Usuario", t =>
        {
            t.HasCheckConstraint("CK_Usuario_Tipo", "TipoUsuario IN ('RESPONSAVEL','MOTORISTA','ADMINISTRADOR')");
            t.HasCheckConstraint("CK_Usuario_Status",
                "StatusCadastro IN ('PENDENTE','APROVADO','REJEITADO','BLOQUEADO','DESATIVADO')");
            t.HasCheckConstraint("CK_Usuario_CPF", "LEN(CPF) = 11 AND CPF NOT LIKE '%[^0-9]%'");
            t.HasCheckConstraint("CK_Usuario_Aprovacao",
                "StatusCadastro <> 'APROVADO' OR DataAprovacao IS NOT NULL");
            t.HasCheckConstraint("CK_Usuario_Telefone",
                "(TipoUsuario = 'ADMINISTRADOR' AND Telefone IS NULL) OR " +
                "(Telefone IS NOT NULL AND LEN(Telefone) = 11 AND Telefone NOT LIKE '%[^0-9]%')");
            t.HasCheckConstraint("CK_Usuario_Rejeicao",
                "StatusCadastro <> 'REJEITADO' OR (DataRejeicao IS NOT NULL AND MotivoReprovacao IS NOT NULL)");
        });

        b.HasKey(u => u.Id).HasName("PK_Usuario");
        b.Property(u => u.NomeCompleto).HasMaxLength(150).IsRequired();
        b.Property(u => u.Email).HasMaxLength(254).IsRequired();
        b.Property(u => u.EmailNormalizado).HasMaxLength(254).IsRequired();
        b.Property(u => u.Cpf).HasColumnName("CPF").HasColumnType("char(11)").IsRequired();
        b.Property(u => u.Telefone).HasColumnType("varchar(11)");
        b.Property(u => u.SenhaHash).HasMaxLength(500).IsRequired();
        b.Property(u => u.TipoUsuario).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(u => u.StatusCadastro).HasConversion<string>().HasColumnType("varchar(20)");
        b.Property(u => u.DataCadastro).HasDefaultValueSql("SYSUTCDATETIME()");
        b.Property(u => u.MotivoReprovacao).HasMaxLength(Usuario.MotivoMaximo);
        b.Property(u => u.RowVersion).IsRowVersion();

        b.HasOne<Usuario>().WithMany().HasForeignKey(u => u.AprovadoPorUsuarioId)
            .HasConstraintName("FK_Usuario_AprovadoPor").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Usuario>().WithMany().HasForeignKey(u => u.RejeitadoPorUsuarioId)
            .HasConstraintName("FK_Usuario_RejeitadoPor").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(u => u.EmailNormalizado).IsUnique().HasDatabaseName("UX_Usuario_EmailNormalizado");
        b.HasIndex(u => u.Cpf).IsUnique().HasDatabaseName("UX_Usuario_CPF");
        b.HasIndex(u => new { u.StatusCadastro, u.TipoUsuario }).HasDatabaseName("IX_Usuario_Status_Tipo");
    }
}

internal sealed class SessaoAutenticacaoConfiguration : IEntityTypeConfiguration<SessaoAutenticacao>
{
    public void Configure(EntityTypeBuilder<SessaoAutenticacao> b)
    {
        b.ToTable("SessaoAutenticacao", t =>
            t.HasCheckConstraint("CK_SessaoAutenticacao_Datas", "ExpiraEm > CriadoEm"));

        b.HasKey(s => s.Id).HasName("PK_SessaoAutenticacao");
        b.Property(s => s.RefreshTokenHash).HasColumnType("char(64)").IsRequired();
        b.Property(s => s.MotivoRevogacao).HasColumnType("varchar(30)");
        b.Property(s => s.Dispositivo).HasMaxLength(200);
        b.Property(s => s.Ip).HasColumnName("IP").HasColumnType("varchar(45)");

        b.HasOne<Usuario>().WithMany().HasForeignKey(s => s.UsuarioId)
            .HasConstraintName("FK_SessaoAutenticacao_Usuario").OnDelete(DeleteBehavior.NoAction);
        b.HasOne<SessaoAutenticacao>().WithMany().HasForeignKey(s => s.SubstituidoPorId)
            .HasConstraintName("FK_SessaoAutenticacao_SubstituidoPor").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(s => s.RefreshTokenHash).IsUnique().HasDatabaseName("UX_SessaoAutenticacao_TokenHash");
        b.HasIndex(s => s.UsuarioId).HasFilter("[RevogadoEm] IS NULL")
            .HasDatabaseName("IX_SessaoAutenticacao_Usuario_Ativas");
    }
}

internal sealed class TokenRecuperacaoSenhaConfiguration : IEntityTypeConfiguration<TokenRecuperacaoSenha>
{
    public void Configure(EntityTypeBuilder<TokenRecuperacaoSenha> b)
    {
        b.ToTable("TokenRecuperacaoSenha");
        b.HasKey(t => t.Id).HasName("PK_TokenRecuperacaoSenha");
        b.Property(t => t.TokenHash).HasColumnType("char(64)").IsRequired();

        b.HasOne<Usuario>().WithMany().HasForeignKey(t => t.UsuarioId)
            .HasConstraintName("FK_TokenRecuperacaoSenha_Usuario").OnDelete(DeleteBehavior.NoAction);

        b.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("UX_TokenRecuperacaoSenha_TokenHash");
        b.HasIndex(t => t.UsuarioId).HasDatabaseName("IX_TokenRecuperacaoSenha_Usuario");
    }
}
