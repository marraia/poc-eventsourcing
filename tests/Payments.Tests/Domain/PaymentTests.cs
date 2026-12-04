using Payments.Domain.Abstractions;
using Payments.Domain.Payments;
using Payments.Domain.Payments.Events;

namespace Payments.Tests.Domain;

// Estilo Given / When / Then: dado um histórico de eventos, ao executar um comando, então estes eventos.
public class PaymentTests
{
    private static readonly Guid PaymentId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly DateOnly Date = new(2026, 11, 10);

    private static PaymentRegistered Registered(decimal amount = 100m) =>
        new(PaymentId, CustomerId, amount, "BRL", Date, PaymentMethod.Pix, "Mensalidade");

    private static PaymentDetails Details(decimal amount = 100m, string? description = "Mensalidade") =>
        PaymentDetails.Create(amount, "BRL", Date, PaymentMethod.Pix, description);

    [Fact]
    public void Register_emits_PaymentRegistered()
    {
        var payment = Payment.Register(PaymentId, CustomerId, Details());

        var @event = Assert.IsType<PaymentRegistered>(Assert.Single(payment.UncommittedEvents));
        Assert.Equal(Registered(), @event);
        Assert.Equal(1, payment.Version);
        Assert.Equal(0, payment.PersistedVersion);
    }

    [Fact]
    public void Amend_emits_PaymentAmended_with_new_values_and_reason()
    {
        var payment = Payment.FromHistory([Registered()]);

        payment.Amend(Details(amount: 150m), "Valor digitado errado");

        var @event = Assert.IsType<PaymentAmended>(Assert.Single(payment.UncommittedEvents));
        Assert.Equal(150m, @event.Amount);
        Assert.Equal("Valor digitado errado", @event.Reason);
        Assert.Equal(2, payment.Version);
        Assert.Equal(1, payment.PersistedVersion);
    }

    [Fact]
    public void Amend_without_real_changes_is_rejected()
    {
        var payment = Payment.FromHistory([Registered()]);

        Assert.Throws<DomainException>(() => payment.Amend(Details(), "nada mudou"));
    }

    [Fact]
    public void Delete_requires_reason()
    {
        var payment = Payment.FromHistory([Registered()]);

        Assert.Throws<DomainException>(() => payment.Delete("   "));
    }

    [Fact]
    public void Deleted_payment_cannot_be_amended_or_deleted_again()
    {
        var payment = Payment.FromHistory([Registered(), new PaymentDeleted(PaymentId, "duplicado")]);

        Assert.True(payment.IsDeleted);
        Assert.Throws<DomainException>(() => payment.Amend(Details(amount: 1m), null));
        Assert.Throws<DomainException>(() => payment.Delete("de novo"));
    }

    [Fact]
    public void Restore_brings_payment_back()
    {
        var payment = Payment.FromHistory([Registered(), new PaymentDeleted(PaymentId, "engano")]);

        payment.Restore("excluí sem querer");

        Assert.False(payment.IsDeleted);
        Assert.IsType<PaymentRestored>(Assert.Single(payment.UncommittedEvents));
    }

    [Fact]
    public void Restore_of_active_payment_is_rejected()
    {
        var payment = Payment.FromHistory([Registered()]);

        Assert.Throws<DomainException>(() => payment.Restore(null));
    }

    [Fact]
    public void Old_events_load_even_if_validation_rules_change()
    {
        // Um evento antigo com 3 casas decimais (regra que hoje não é mais aceita) continua carregando.
        var payment = Payment.FromHistory([Registered(amount: 10.555m)]);

        Assert.Equal(10.555m, payment.Details.Amount);
    }

    [Theory]
    [InlineData(0, "BRL")]
    [InlineData(-1, "BRL")]
    [InlineData(10.123, "BRL")]
    [InlineData(10, "REAL")]
    [InlineData(10, "")]
    public void Invalid_details_are_rejected(decimal amount, string currency)
    {
        Assert.Throws<DomainException>(() =>
            PaymentDetails.Create(amount, currency, Date, PaymentMethod.Pix, null));
    }
}
