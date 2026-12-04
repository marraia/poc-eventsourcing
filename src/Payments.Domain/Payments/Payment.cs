using Payments.Domain.Abstractions;
using Payments.Domain.Payments.Events;

namespace Payments.Domain.Payments;

public sealed class Payment : AggregateRoot
{
    public Guid CustomerId { get; private set; }
    public PaymentDetails Details { get; private set; } = null!;
    public bool IsDeleted { get; private set; }

    private Payment() { }

    public static Payment Register(Guid paymentId, Guid customerId, PaymentDetails details)
    {
        if (paymentId == Guid.Empty)
            throw new DomainException("O identificador do pagamento é obrigatório.");
        if (customerId == Guid.Empty)
            throw new DomainException("O identificador do cliente é obrigatório.");

        var payment = new Payment();
        payment.Raise(new PaymentRegistered(
            paymentId, customerId, details.Amount, details.Currency, details.PaymentDate, details.Method, details.Description));
        return payment;
    }

    public void Amend(PaymentDetails newDetails, string? reason)
    {
        EnsureNotDeleted("alterar");

        if (newDetails == Details)
            throw new DomainException("Nenhuma alteração foi informada: os dados são iguais aos atuais.");

        Raise(new PaymentAmended(
            Id, newDetails.Amount, newDetails.Currency, newDetails.PaymentDate, newDetails.Method, newDetails.Description,
            Normalize(reason)));
    }

    public void Delete(string reason)
    {
        EnsureNotDeleted("excluir");

        var normalizedReason = Normalize(reason)
            ?? throw new DomainException("Informe o motivo da exclusão.");

        Raise(new PaymentDeleted(Id, normalizedReason));
    }

    public void Restore(string? reason)
    {
        if (!IsDeleted)
            throw new DomainException("Somente pagamentos excluídos podem ser restaurados.");

        Raise(new PaymentRestored(Id, Normalize(reason)));
    }

    public PaymentSnapshot ToSnapshot() => new(Id, CustomerId, Version, Details, IsDeleted);

    /// <summary>Reidrata o agregado aplicando todos os eventos do stream.</summary>
    public static Payment FromHistory(IEnumerable<IDomainEvent> history)
    {
        var payment = new Payment();
        foreach (var @event in history)
            payment.Apply(@event);

        return payment.Version == 0
            ? throw new InvalidOperationException("Não é possível reidratar um pagamento sem eventos.")
            : payment;
    }

    /// <summary>
    /// Reproduz o stream e devolve o estado após cada evento (índice 0 = versão 1).
    /// É a base da "viagem no tempo" e da comparação entre versões.
    /// </summary>
    public static IReadOnlyList<PaymentSnapshot> ReplayVersions(IEnumerable<IDomainEvent> history)
    {
        var payment = new Payment();
        var snapshots = new List<PaymentSnapshot>();

        foreach (var @event in history)
        {
            payment.Apply(@event);
            snapshots.Add(payment.ToSnapshot());
        }

        return snapshots;
    }

    protected override void When(IDomainEvent @event)
    {
        switch (@event)
        {
            case PaymentRegistered e:
                Id = e.PaymentId;
                CustomerId = e.CustomerId;
                Details = PaymentDetails.FromHistory(e.Amount, e.Currency, e.PaymentDate, e.Method, e.Description);
                break;

            case PaymentAmended e:
                Details = PaymentDetails.FromHistory(e.Amount, e.Currency, e.PaymentDate, e.Method, e.Description);
                break;

            case PaymentDeleted:
                IsDeleted = true;
                break;

            case PaymentRestored:
                IsDeleted = false;
                break;

            default:
                throw new InvalidOperationException($"Evento não suportado pelo agregado Payment: {@event.GetType().Name}");
        }
    }

    private void EnsureNotDeleted(string action)
    {
        if (IsDeleted)
            throw new DomainException($"Não é possível {action} um pagamento excluído. Restaure-o antes.");
    }

    private static string? Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
