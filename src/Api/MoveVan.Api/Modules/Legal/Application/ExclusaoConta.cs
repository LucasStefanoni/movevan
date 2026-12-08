using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Location.Application;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Legal.Application;

public sealed record ResultadoExclusaoConta(long UsuarioId, TipoUsuario Tipo, int VinculosEncerrados, int PassageirosAnonimizados,
    bool CompartilhamentoEncerrado);

/// <summary>
/// LGPD art. 18 VI: executa a exclusão da conta quando o administrador atende uma solicitação de EXCLUSAO.
/// Roda dentro da transação de quem chama. Elimina ou anonimiza os dados pessoais e preserva somente o mínimo exigido
/// por lei (aceites, IPs de acesso, auditoria), que referenciam a conta já anônima.
/// </summary>
public interface IExclusaoContaService
{
    Task<ResultadoExclusaoConta> ExcluirAsync(long usuarioId, long administradorId, CancellationToken ct);
}

internal sealed class ExclusaoContaService(
    AppDbContext db,
    IHasherSenha hasher,
    IAuditoria auditoria,
    IOutbox outbox,
    IEncerramentoCompartilhamento encerramentoGps,
    IEncerramentoAcompanhamento encerramentoAcompanhamento,
    IRelogio relogio) : IExclusaoContaService
{
    public const string NomePassageiroRemovido = "Passageiro removido";
    public const string EnderecoRemovido = "Endereço removido a pedido do titular";
    private const string MotivoVinculo = "Conta excluída a pedido do titular (LGPD).";

    public async Task<ResultadoExclusaoConta> ExcluirAsync(long usuarioId, long administradorId, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId, ct)
                      ?? throw new NaoEncontradoException("Usuário não encontrado.");
        if (usuario.TipoUsuario == TipoUsuario.ADMINISTRADOR)
            throw new ConflitoException("Conta de administrador não é excluída por solicitação do titular.");
        if (usuario.DataExclusao is not null)
            throw new ConflitoException("A conta já foi excluída.");

        // ---------- fase 1: transições de estado pelas regras de domínio (com auditoria e outbox)
        var passageiroIds = usuario.TipoUsuario == TipoUsuario.RESPONSAVEL
            ? await db.Passageiros.Where(p => p.ResponsavelUsuarioId == usuarioId).Select(p => p.Id).ToListAsync(ct)
            : [];
        var motoristaId = usuario.TipoUsuario == TipoUsuario.MOTORISTA
            ? await db.Motoristas.Where(m => m.UsuarioId == usuarioId).Select(m => (long?)m.Id).SingleOrDefaultAsync(ct)
            : null;

        foreach (var passageiroId in passageiroIds)
            await TravaAplicacao.PassageiroAsync(db, passageiroId, ct);

        var abertos = await db.Vinculos
            .Where(v => (passageiroIds.Contains(v.PassageiroId) || v.MotoristaId == motoristaId) &&
                        (v.Status == StatusVinculo.PENDENTE || v.Status == StatusVinculo.APROVADO))
            .ToListAsync(ct);
        foreach (var vinculo in abertos)
        {
            var anterior = new { vinculo.Status };
            if (vinculo.Status == StatusVinculo.PENDENTE)
            {
                vinculo.Cancelar(agora);
                auditoria.Registrar(administradorId, AcoesAuditoria.VinculoCanceladoPorDesativacao,
                    nameof(VinculoMotoristaPassageiro), vinculo.Id.ToString(), anterior, new { vinculo.Status }, MotivoVinculo);
                continue;
            }

            vinculo.Encerrar(administradorId, MotivoVinculo, agora);
            auditoria.Registrar(administradorId, AcoesAuditoria.VinculoEncerrado, nameof(VinculoMotoristaPassageiro),
                vinculo.Id.ToString(), anterior, new { vinculo.Status, vinculo.DataEncerramento }, vinculo.MotivoEncerramento);
            outbox.Adicionar(TiposEvento.VinculoEncerrado,
                new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, Motivo = "CONTA_EXCLUIDA" },
                $"{TiposEvento.VinculoEncerrado}:{vinculo.Id}");
            await encerramentoAcompanhamento.EncerrarDoVinculoAsync(vinculo.Id,
                MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, ct);
        }

        if (usuario.TipoUsuario == TipoUsuario.RESPONSAVEL)
            await encerramentoAcompanhamento.EncerrarDoResponsavelAsync(usuarioId,
                MotivoEncerramentoAcompanhamento.CONTA_SUSPENSA, ct);
        var gpsEncerrado = usuario.TipoUsuario == TipoUsuario.MOTORISTA &&
                           await encerramentoGps.EncerrarPorSuspensaoAsync(usuarioId, ct);

        var passageirosAtivos = await db.Passageiros.Where(p => passageiroIds.Contains(p.Id) && p.Ativo).ToListAsync(ct);
        foreach (var passageiro in passageirosAtivos) passageiro.Desativar(agora);

        usuario.Anonimizar(hasher.Gerar(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))),
            agora);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflitoException("A conta ou um vínculo foi alterado por outra operação. Tente novamente.");
        }

        // ---------- fase 2: eliminação e anonimização em lote do que não tem regra de transição

        // Sessões deixam de valer; IP e dispositivo ficam até o fim da retenção (Marco Civil art. 15).
        await db.SessoesAutenticacao
            .Where(s => s.UsuarioId == usuarioId && s.RevogadoEm == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.RevogadoEm, agora)
                .SetProperty(x => x.MotivoRevogacao, MotivosRevogacao.Administrativo), ct);
        await db.TokensRecuperacaoSenha.Where(t => t.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
        await db.Notificacoes.Where(n => n.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
        await db.Dispositivos.Where(d => d.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
        await db.SolicitacoesTitular.Where(s => s.UsuarioId == usuarioId && s.Detalhes != null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Detalhes, (string?)null), ct);

        if (passageiroIds.Count > 0)
        {
            await db.Enderecos.Where(e => passageiroIds.Contains(e.PassageiroId)).ExecuteDeleteAsync(ct);
            await db.Passageiros.Where(p => passageiroIds.Contains(p.Id))
                .ExecuteUpdateAsync(p => p
                    .SetProperty(x => x.NomeCompleto, NomePassageiroRemovido)
                    .SetProperty(x => x.DataNascimento, new DateOnly(1900, 1, 1))
                    .SetProperty(x => x.DataAtualizacao, agora), ct);
            // Sessões de acompanhamento guardavam cópia do endereço e do ponto de embarque.
            await db.SessoesAcompanhamento
                .Where(s => db.Vinculos.Any(v => v.Id == s.VinculoId && passageiroIds.Contains(v.PassageiroId)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.DestinoEnderecoSnapshot, EnderecoRemovido)
                    .SetProperty(x => x.DestinoLatitude, 0m)
                    .SetProperty(x => x.DestinoLongitude, 0m), ct);
        }

        if (motoristaId is { } mid)
        {
            await db.Localizacoes
                .Where(l => db.SessoesCompartilhamento.Any(s => s.Id == l.SessaoCompartilhamentoId && s.MotoristaId == mid))
                .ExecuteDeleteAsync(ct);
            await db.SessoesCompartilhamento.Where(s => s.MotoristaId == mid)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.UltimaLatitude, (decimal?)null)
                    .SetProperty(x => x.UltimaLongitude, (decimal?)null)
                    .SetProperty(x => x.UltimaPrecisaoMetros, (decimal?)null), ct);
            // O motorista e seu código permanecem (o código nunca é reutilizado); o veículo sai.
            await db.Veiculos.Where(v => v.MotoristaId == mid).ExecuteDeleteAsync(ct);
            await db.ChavesRotasMotorista.Where(c => c.MotoristaId == mid).ExecuteDeleteAsync(ct);
        }

        return new ResultadoExclusaoConta(usuarioId, usuario.TipoUsuario, abertos.Count, passageiroIds.Count, gpsEncerrado);
    }
}

// ============================================================ retenção

public sealed record ResultadoRetencaoContasExcluidas(int Contas, int SessoesAnonimizadas, int AceitesAnonimizados,
    int NotificacoesExcluidas, DateTime Limite);

public interface IRetencaoContasExcluidasService
{
    Task<ResultadoRetencaoContasExcluidas> ExecutarAsync(CancellationToken ct);
}

/// <summary>
/// Fim da retenção legal de conta excluída (RETENCAO_CONTA_EXCLUIDA_DIAS, padrão 5 anos — CDC art. 27): apaga IPs e
/// dispositivos dos acessos e dos aceites, e qualquer notificação remanescente. Idempotente; roda diariamente.
/// A auditoria não é alterada (é imutável) e já referencia a conta anônima.
/// </summary>
internal sealed class RetencaoContasExcluidasService(AppDbContext db, IParametrosSistema parametros, IRelogio relogio)
    : IRetencaoContasExcluidasService
{
    public async Task<ResultadoRetencaoContasExcluidas> ExecutarAsync(CancellationToken ct)
    {
        var dias = await parametros.ObterInteiroAsync(CatalogoParametros.RetencaoContaExcluidaDias, ct);
        var limite = relogio.AgoraUtc.AddDays(-dias);
        var expiradas = db.Usuarios.Where(u => u.DataExclusao != null && u.DataExclusao < limite).Select(u => u.Id);

        var contas = await expiradas.CountAsync(ct);
        if (contas == 0) return new ResultadoRetencaoContasExcluidas(0, 0, 0, 0, limite);

        var sessoes = await db.SessoesAutenticacao
            .Where(s => expiradas.Contains(s.UsuarioId) && (s.Ip != null || s.Dispositivo != null))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Ip, (string?)null)
                .SetProperty(x => x.Dispositivo, (string?)null), ct);
        var aceites = await db.AceitesDocumento
            .Where(a => expiradas.Contains(a.UsuarioId) && a.IpOrigem != null)
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.IpOrigem, (string?)null), ct);
        var notificacoes = await db.Notificacoes.Where(n => expiradas.Contains(n.UsuarioId)).ExecuteDeleteAsync(ct);

        return new ResultadoRetencaoContasExcluidas(contas, sessoes, aceites, notificacoes, limite);
    }
}
