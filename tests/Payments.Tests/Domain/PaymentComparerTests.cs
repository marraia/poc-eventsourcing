using Payments.Domain.Payments;
using Payments.Domain.Payments.Events;

namespace Payments.Tests.Domain;

public class PaymentComparerTests
{
    private static readonly Guid PaymentId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();

    private static IReadOnlyList<PaymentSnapshot> Versions() => Payment.ReplayVersions(
    [
        new PaymentRegistered(PaymentId, CustomerId, 100m, "BRL", new DateOnly(2026, 11, 10), PaymentMethod.Pix, "Mensalidade"),
        new PaymentAmended(PaymentId, 120m, "BRL", new DateOnly(2026, 11, 10), PaymentMethod.Pix, "Mensalidade", "reajuste"),
        new PaymentAmended(PaymentId, 120m, "BRL", new DateOnly(2026, 11, 12), PaymentMethod.CreditCard, null, "data e método"),
        new PaymentDeleted(PaymentId, "duplicado"),
    ]);

    [Fact]
    public void Registration_lists_every_field_as_new()
    {
        var changes = PaymentComparer.Compare(null, Versions()[0]);

        Assert.All(changes, c => Assert.Null(c.From));
        Assert.Equal(["amount", "currency", "paymentDate", "method", "description"], changes.Select(c => c.Field));
    }

    [Fact]
    public void Consecutive_versions_show_only_changed_fields()
    {
        var v = Versions();

        var change = Assert.Single(PaymentComparer.Compare(v[0], v[1]));
        Assert.Equal(new FieldChange("amount", 100m, 120m), change);
    }

    [Fact]
    public void Non_consecutive_versions_accumulate_all_differences()
    {
        var v = Versions();

        var changes = PaymentComparer.Compare(v[0], v[3]).ToDictionary(c => c.Field);

        Assert.Equal(["amount", "paymentDate", "method", "description", "isDeleted"], changes.Keys);
        Assert.Equal(PaymentMethod.Pix, changes["method"].From);
        Assert.Equal(PaymentMethod.CreditCard, changes["method"].To);
        Assert.Equal("Mensalidade", changes["description"].From);
        Assert.Null(changes["description"].To);
        Assert.Equal(true, changes["isDeleted"].To);
    }

    [Fact]
    public void Same_version_has_no_changes()
    {
        var v = Versions();

        Assert.Empty(PaymentComparer.Compare(v[2], v[2]));
    }
}
