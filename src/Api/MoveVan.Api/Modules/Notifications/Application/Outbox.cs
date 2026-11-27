using System.Text.Json;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Notifications.Application;

/// <summary>Adiciona um evento à outbox no contexto atual (mesma transação da operação).</summary>
public interface IOutbox
{
    void Adicionar(string tipo, object payload, string chaveIdempotencia);
}

internal sealed class OutboxService(AppDbContext db, IRelogio relogio) : IOutbox
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public void Adicionar(string tipo, object payload, string chaveIdempotencia) =>
        db.Outbox.Add(new OutboxMensagem(tipo, JsonSerializer.Serialize(payload, Json), chaveIdempotencia,
            relogio.AgoraUtc));
}
