namespace Payments.Domain.Payments;

/// <summary>Alteração de um campo entre duas versões. <c>From</c> nulo = campo não existia.</summary>
public sealed record FieldChange(string Field, object? From, object? To);

/// <summary>
/// Compara dois estados de um pagamento campo a campo.
/// Explícito (sem reflection) para que renomear uma propriedade quebre a compilação, não a auditoria.
/// </summary>
public static class PaymentComparer
{
    public static IReadOnlyList<FieldChange> Compare(PaymentSnapshot? from, PaymentSnapshot to)
    {
        var changes = new List<FieldChange>();

        AddIfChanged(changes, "amount", from?.Details.Amount, to.Details.Amount);
        AddIfChanged(changes, "currency", from?.Details.Currency, to.Details.Currency);
        AddIfChanged(changes, "paymentDate", from?.Details.PaymentDate, to.Details.PaymentDate);
        AddIfChanged(changes, "method", from?.Details.Method, to.Details.Method);
        AddIfChanged(changes, "description", from?.Details.Description, to.Details.Description);

        // Ao registrar, "isDeleted = false" não é uma alteração relevante.
        if (from is not null)
            AddIfChanged(changes, "isDeleted", from.IsDeleted, to.IsDeleted);

        return changes;
    }

    private static void AddIfChanged<T>(List<FieldChange> changes, string field, T? from, T? to)
    {
        if (!EqualityComparer<T>.Default.Equals(from, to))
            changes.Add(new FieldChange(field, from, to));
    }
}
