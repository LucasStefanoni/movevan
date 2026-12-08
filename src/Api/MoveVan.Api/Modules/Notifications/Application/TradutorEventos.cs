using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;

namespace MoveVan.Api.Modules.Notifications.Application;

/// <summary>
/// Converte um evento da outbox nas notificações de cada destinatário. Os destinatários são resolvidos no momento
/// do processamento. Chave de idempotência = chave do evento + usuário, então reprocessar nunca duplica.
/// </summary>
internal sealed class TradutorEventos(AppDbContext db, ILogger<TradutorEventos> logger)
{
    public async Task<IReadOnlyList<Notificacao>> TraduzirAsync(OutboxMensagem evento, DateTime agora, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(evento.Payload);
        var p = json.RootElement;
        var lista = new List<Notificacao>();

        void Para(long usuarioId, string tipo, string titulo, string mensagem, long? acompanhamentoId = null,
            long? compartilhamentoId = null) =>
            lista.Add(new Notificacao(usuarioId, tipo, titulo, mensagem, $"{evento.ChaveIdempotencia}:{usuarioId}", agora,
                acompanhamentoId, compartilhamentoId));

        switch (evento.Tipo)
        {
            case TiposEvento.CadastroAprovado:
            {
                var codigo = Texto(p, "codigoMotorista");
                Para(Long(p, "usuarioId"), TiposNotificacao.Cadastro, "Cadastro aprovado",
                    codigo is null
                        ? "Seu cadastro foi aprovado. Você já pode usar o MoveVan."
                        : $"Seu cadastro foi aprovado. Seu código de motorista é {codigo}.");
                break;
            }
            case TiposEvento.CadastroRejeitado:
                Para(Long(p, "usuarioId"), TiposNotificacao.Cadastro, "Cadastro não aprovado",
                    $"Motivo: {Texto(p, "motivo")}. Corrija os dados no app e reenvie o cadastro.");
                break;

            case TiposEvento.ContaSuspensa:
                Para(Long(p, "usuarioId"), TiposNotificacao.Conta, "Conta suspensa",
                    "Sua conta foi suspensa. Entre em contato com o suporte.");
                break;
            case TiposEvento.ContaReativada:
                Para(Long(p, "usuarioId"), TiposNotificacao.Conta, "Conta reativada", "Sua conta foi reativada.");
                break;

            case TiposEvento.VinculoSolicitado:
            {
                var troca = p.TryGetProperty("ehTroca", out var t) && t.GetBoolean();
                // Spec 5.2 item 4: o painel administrativo é notificado.
                var admins = await db.Usuarios.Where(u => u.TipoUsuario == TipoUsuario.ADMINISTRADOR &&
                                                         u.StatusCadastro == StatusCadastro.APROVADO)
                    .Select(u => u.Id).ToListAsync(ct);
                foreach (var admin in admins)
                    Para(admin, TiposNotificacao.Vinculo, troca ? "Nova solicitação de troca de motorista" : "Nova solicitação de vínculo",
                        "Há uma solicitação aguardando análise no painel.");
                break;
            }
            case TiposEvento.VinculoAprovado:
            {
                var d = await DadosVinculoAsync(Long(p, "vinculoId"), ct);
                Para(d.ResponsavelId, TiposNotificacao.Vinculo, "Vínculo aprovado",
                    $"{d.Passageiro} foi vinculado(a) ao motorista {d.Motorista}.");
                Para(d.MotoristaUsuarioId, TiposNotificacao.Vinculo, "Novo passageiro",
                    $"{d.Passageiro} foi vinculado(a) a você.");
                break;
            }
            case TiposEvento.VinculoRejeitado:
            {
                var d = await DadosVinculoAsync(Long(p, "vinculoId"), ct);
                Para(d.ResponsavelId, TiposNotificacao.Vinculo, "Solicitação de vínculo não aprovada",
                    $"{d.Passageiro}: {Texto(p, "motivo")}");
                break;
            }
            case TiposEvento.VinculoEncerrado:
            {
                var d = await DadosVinculoAsync(Long(p, "vinculoId"), ct);
                Para(d.ResponsavelId, TiposNotificacao.Vinculo, "Vínculo encerrado",
                    $"O vínculo de {d.Passageiro} com o motorista {d.Motorista} foi encerrado.");
                Para(d.MotoristaUsuarioId, TiposNotificacao.Vinculo, "Vínculo encerrado",
                    $"O vínculo com {d.Passageiro} foi encerrado.");
                break;
            }

            case TiposEvento.CompartilhamentoIniciado:
            case TiposEvento.CompartilhamentoEncerrado:
            {
                // RN-18/RN-19: avisa responsáveis com sessões em espera para os passageiros desse motorista.
                var iniciado = evento.Tipo == TiposEvento.CompartilhamentoIniciado;
                var sessaoGps = Long(p, "sessaoId");
                foreach (var r in await ResponsaveisEmEsperaAsync(Long(p, "motoristaId"), ct))
                    Para(r, TiposNotificacao.Compartilhamento,
                        iniciado ? "Motorista a caminho" : "Localização do motorista interrompida",
                        iniciado
                            ? "O motorista começou a compartilhar a localização."
                            : "O motorista parou de compartilhar a localização. A previsão de chegada está indisponível.",
                        compartilhamentoId: sessaoGps);
                break;
            }

            case TiposEvento.AcompanhamentoEncerrado:
            {
                var acompanhamentoId = Long(p, "acompanhamentoId");
                var d = await DadosVinculoAsync(Long(p, "vinculoId"), ct);
                Para(d.ResponsavelId, TiposNotificacao.Acompanhamento, "Acompanhamento encerrado",
                    $"O acompanhamento de {d.Passageiro} foi encerrado: {MotivoLegivel(Texto(p, "motivo"))}.",
                    acompanhamentoId: acompanhamentoId);
                break;
            }

            case TiposEvento.SolicitacaoTitularCriada:
            {
                var admins = await db.Usuarios.Where(u => u.TipoUsuario == TipoUsuario.ADMINISTRADOR &&
                                                         u.StatusCadastro == StatusCadastro.APROVADO)
                    .Select(u => u.Id).ToListAsync(ct);
                foreach (var admin in admins)
                    Para(admin, TiposNotificacao.SolicitacaoTitular, "Nova solicitação de titular (LGPD)",
                        "Há uma solicitação de direitos do titular aguardando análise no painel.");
                break;
            }
            case TiposEvento.SolicitacaoTitularConcluida:
            {
                var atendida = Texto(p, "status") == "ATENDIDA";
                Para(Long(p, "usuarioId"), TiposNotificacao.SolicitacaoTitular,
                    atendida ? "Sua solicitação foi atendida" : "Sua solicitação foi analisada",
                    $"{(atendida ? "Atendida" : "Não atendida")}: {Texto(p, "resposta")}");
                break;
            }

            default:
                logger.LogWarning("Evento de outbox sem tradução para notificação: {Tipo}", evento.Tipo);
                break;
        }

        // Conta excluída a pedido do titular (LGPD) não recebe mais notificações.
        if (lista.Count == 0) return lista;
        var destinatarios = lista.Select(n => n.UsuarioId).Distinct().ToList();
        var excluidos = await db.Usuarios.Where(u => destinatarios.Contains(u.Id) && u.DataExclusao != null)
            .Select(u => u.Id).ToListAsync(ct);
        return excluidos.Count == 0 ? lista : lista.Where(n => !excluidos.Contains(n.UsuarioId)).ToList();
    }

    private sealed record DadosVinculo(long ResponsavelId, string Passageiro, long MotoristaUsuarioId, string Motorista);

    private async Task<DadosVinculo> DadosVinculoAsync(long vinculoId, CancellationToken ct) =>
        await (
            from v in db.Vinculos.AsNoTracking()
            join p in db.Passageiros on v.PassageiroId equals p.Id
            join m in db.Motoristas on v.MotoristaId equals m.Id
            join mu in db.Usuarios on m.UsuarioId equals mu.Id
            where v.Id == vinculoId
            select new DadosVinculo(p.ResponsavelUsuarioId, p.NomeCompleto, mu.Id, mu.NomeCompleto))
        .SingleAsync(ct);

    private async Task<List<long>> ResponsaveisEmEsperaAsync(long motoristaId, CancellationToken ct) =>
        await (
            from s in db.SessoesAcompanhamento
            join v in db.Vinculos on s.VinculoId equals v.Id
            join p in db.Passageiros on v.PassageiroId equals p.Id
            where v.MotoristaId == motoristaId &&
                  (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO)
            select p.ResponsavelUsuarioId)
        .Distinct().ToListAsync(ct);

    private static string MotivoLegivel(string? motivo) => motivo switch
    {
        nameof(MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO) => "o vínculo com o motorista foi encerrado",
        nameof(MotivoEncerramentoAcompanhamento.PASSAGEIRO_DESATIVADO) => "o passageiro foi desativado",
        nameof(MotivoEncerramentoAcompanhamento.CONTA_SUSPENSA) => "a conta foi suspensa",
        _ => "encerramento automático"
    };

    private static long Long(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt64()
            : throw new InvalidOperationException($"Campo '{nome}' ausente no evento.");

    private static string? Texto(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
