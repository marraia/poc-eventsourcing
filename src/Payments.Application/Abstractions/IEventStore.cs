using Payments.Domain.Abstractions;

namespace Payments.Application.Abstractions;

/// <summary>De onde veio o evento.</summary>
public static class EventSources
{
    /// <summary>Operação feita pela API (com regras de negócio, autor e motivo).</summary>
    public const string Api = "api";

    /// <summary>Carga inicial de pagamentos que já existiam na tabela payments.</summary>
    public const string Import = "import";

    /// <summary>Alteração feita direto na tabela payments por um processo legado (detectada depois).</summary>
    public const string Legacy = "legacy";
}

public sealed record EventMetadata(
    DateTimeOffset OccurredAt,
    string PerformedBy,
    string CorrelationId,
    string Source = EventSources.Api);

/// <summary>Evento como está gravado: envelope (stream, versão, metadados) + payload de domínio.</summary>
public sealed record StoredEvent(
    Guid EventId,
    Guid StreamId,
    Guid CustomerId,
    int Version,
    string EventType,
    IDomainEvent Data,
    EventMetadata Metadata);

/// <summary>
/// Leitura do event store. A gravação não fica aqui: ela acontece no repositório, na mesma
/// transação que atualiza a tabela payments (veja IPaymentRepository).
/// </summary>
public interface IEventStore
{
    Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(Guid streamId, CancellationToken cancellationToken);

    /// <summary>Todos os eventos de todos os pagamentos de um cliente, ordenados por stream e versão.</summary>
    Task<IReadOnlyList<StoredEvent>> ReadByCustomerAsync(Guid customerId, CancellationToken cancellationToken);
}
