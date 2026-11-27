using MoveVan.Api.Modules.Location.Domain;

namespace MoveVan.Api.Modules.Location.Application;

public sealed record CompartilhamentoDto(
    long Id,
    StatusCompartilhamento Status,
    DateTime DataInicio,
    DateTime? DataFim,
    MotivoEncerramentoCompartilhamento? MotivoEncerramento,
    int IntervaloEnvioSegundos,
    DateTime? DataUltimaCaptura);

public sealed record PontoGpsRequest(decimal? Latitude, decimal? Longitude, decimal? PrecisaoMetros,
    DateTimeOffset? DataCaptura);

/// <summary>Lote de pontos: o app envia o que acumulou sem conexão (até <see cref="MaximoPontos"/>).</summary>
public sealed record EnviarLocalizacoesRequest(IReadOnlyList<PontoGpsRequest>? Pontos)
{
    public const int MaximoPontos = 30;
}

public sealed record PontoDescartadoDto(int Indice, MotivoDescartePonto Motivo);

public sealed record EnvioLocalizacoesResponse(int Aceitos, IReadOnlyList<PontoDescartadoDto> Descartados);

/// <summary>
/// Posição do motorista vista pelo responsável. RN-24: <c>Desatualizada</c> é verdadeiro quando o GPS está
/// parado ou sem posição nova; nesse caso o app não deve apresentar previsão como confiável.
/// </summary>
public sealed record LocalizacaoMotoristaDto(
    bool Compartilhando,
    bool Desatualizada,
    decimal? Latitude,
    decimal? Longitude,
    decimal? PrecisaoMetros,
    DateTime? DataCaptura);

/// <summary>Payload do evento SignalR LocationUpdated (adaptado por responsável).</summary>
public sealed record PosicaoAtualizadaEvento(long MotoristaId, IReadOnlyList<long> PassageiroIds, decimal Latitude,
    decimal Longitude, decimal? PrecisaoMetros, DateTime DataCaptura);

/// <summary>Payload do evento SignalR TrackingStatusChanged.</summary>
public sealed record AcompanhamentoEvento(long AcompanhamentoId, long PassageiroId,
    MoveVan.Api.Modules.SchoolTransport.Domain.StatusAcompanhamento Status,
    MoveVan.Api.Modules.SchoolTransport.Domain.MotivoEncerramentoAcompanhamento? MotivoEncerramento);

/// <summary>Payload dos eventos SignalR SharingStarted / SharingStopped.</summary>
public sealed record CompartilhamentoEvento(long MotoristaId, IReadOnlyList<long> PassageiroIds, DateTime Data);
