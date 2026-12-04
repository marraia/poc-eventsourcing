using Payments.Application.Abstractions;
using Payments.Application.Payments.Commands;
using Payments.Application.Payments.History;
using Payments.Application.Payments.Queries;
using Payments.Domain.Payments;

namespace Payments.Tests.Application;

/// <summary>Fluxo ponta a ponta na camada de aplicação, com event store em memória.</summary>
public class PaymentHistoryTests
{
    private readonly InMemoryEventStore _store = new();
    private InMemoryPaymentQueries Queries => new(_store);
    private readonly FakeRequestContext _user = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly Guid _customerId = Guid.NewGuid();

    private TestRepository Repository => new(_store, _user, _clock);

    private async Task<Guid> RegisterAsync(decimal amount)
    {
        var result = await new RegisterPaymentHandler(Repository).HandleAsync(
            new RegisterPaymentCommand(_customerId, amount, "BRL", new DateOnly(2026, 11, 1), PaymentMethod.Pix, "Aluguel"),
            CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(1));
        return result.PaymentId;
    }

    private async Task AmendAsync(Guid id, decimal amount, int? expectedVersion = null)
    {
        await new AmendPaymentHandler(Repository).HandleAsync(
            new AmendPaymentCommand(id, expectedVersion, amount, "BRL", new DateOnly(2026, 11, 1), PaymentMethod.Pix, "Aluguel", "correção"),
            CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(1));
    }

    private async Task DeleteAsync(Guid id)
    {
        await new DeletePaymentHandler(Repository).HandleAsync(
            new DeletePaymentCommand(id, null, "lançado em duplicidade"), CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task History_shows_each_change_with_who_when_and_why()
    {
        var id = await RegisterAsync(1000m);
        _user.UserId = "cliente-2";
        await AmendAsync(id, 1100m);
        await DeleteAsync(id);

        var history = await new GetPaymentHistoryHandler(_store).HandleAsync(id, CancellationToken.None);

        Assert.Equal(3, history.CurrentVersion);
        Assert.True(history.IsDeleted);
        Assert.Equal([ChangeType.Registered, ChangeType.Amended, ChangeType.Deleted], history.Entries.Select(e => e.ChangeType));

        var amended = history.Entries[1];
        Assert.Equal("cliente-2", amended.PerformedBy);
        Assert.Equal("correção", amended.Reason);
        Assert.Equal(new FieldChange("amount", 1000m, 1100m), Assert.Single(amended.Changes));

        var deleted = history.Entries[2];
        Assert.Equal("lançado em duplicidade", deleted.Reason);
        Assert.Equal(new FieldChange("isDeleted", false, true), Assert.Single(deleted.Changes));
    }

    [Fact]
    public async Task Time_travel_returns_past_state()
    {
        var id = await RegisterAsync(1000m);
        await AmendAsync(id, 1100m);

        var v1 = await new GetPaymentHandler(Queries, _store).HandleAsync(id, 1, CancellationToken.None);
        var current = await new GetPaymentHandler(Queries, _store).HandleAsync(id, null, CancellationToken.None);

        Assert.Equal(1000m, v1.Amount);
        Assert.Equal(1100m, current.Amount);
    }

    [Fact]
    public async Task Compare_between_any_two_versions()
    {
        var id = await RegisterAsync(1000m);
        await AmendAsync(id, 1100m);
        await AmendAsync(id, 1200m);

        var diff = await new ComparePaymentVersionsHandler(_store).HandleAsync(id, 1, null, CancellationToken.None);

        Assert.Equal(3, diff.ToVersion);
        Assert.Equal(new FieldChange("amount", 1000m, 1200m), Assert.Single(diff.Changes));
    }

    [Fact]
    public async Task Customer_audit_trail_covers_all_payments_and_respects_period()
    {
        var a = await RegisterAsync(100m);       // 09h
        var b = await RegisterAsync(200m);       // 10h
        await AmendAsync(a, 150m);               // 11h
        await DeleteAsync(b);                    // 12h

        var all = await new GetCustomerAuditTrailHandler(_store)
            .HandleAsync(_customerId, null, null, null, CancellationToken.None);

        Assert.Equal(new AuditSummary(2, Registered: 2, Amended: 1, Deleted: 1, Restored: 0, Imported: 0, OutsideSystem: 0), all.Summary);
        Assert.Equal([a, b, a, b], all.Entries.Select(e => e.PaymentId));

        // Período a partir das 11h: o diff da alteração usa o estado anterior, gravado fora do período.
        var fromEleven = await new GetCustomerAuditTrailHandler(_store).HandleAsync(
            _customerId, new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero), null, null, CancellationToken.None);

        Assert.Equal(2, fromEleven.Entries.Count);
        Assert.Equal(new FieldChange("amount", 100m, 150m), Assert.Single(fromEleven.Entries[0].Changes));
    }

    [Fact]
    public async Task Stale_expected_version_is_rejected()
    {
        var id = await RegisterAsync(1000m);
        await AmendAsync(id, 1100m);

        await Assert.ThrowsAsync<ConcurrencyException>(() => AmendAsync(id, 1200m, expectedVersion: 1));
    }

    [Fact]
    public async Task Deleted_payments_are_hidden_from_listing_unless_requested()
    {
        var a = await RegisterAsync(100m);
        var b = await RegisterAsync(200m);
        await DeleteAsync(b);

        var handler = new GetCustomerPaymentsHandler(Queries, _store);
        var active = await handler.HandleAsync(_customerId, includeDeleted: false, CancellationToken.None);
        var all = await handler.HandleAsync(_customerId, includeDeleted: true, CancellationToken.None);

        Assert.Equal([a], active.Select(p => p.PaymentId));
        Assert.Equal(2, all.Count);
    }

    /// <summary>Mesmo comportamento do repositório real, sem depender da Infrastructure.</summary>
    [Fact]
    public async Task Deleted_payments_keep_their_last_state_and_who_deleted()
    {
        var id = await RegisterAsync(100m);
        _user.UserId = "joao";
        await DeleteAsync(id);

        var deleted = Assert.Single(await new GetDeletedPaymentsHandler(Queries, _store).HandleAsync(_customerId, CancellationToken.None));
        Assert.Equal(id, deleted.Payment.PaymentId);
        Assert.Equal(100m, deleted.Payment.Amount);
        Assert.Equal("joao", deleted.DeletedBy);
        Assert.Equal("lançado em duplicidade", deleted.Reason);

        // Não está mais na "tabela", mas o detalhe continua disponível pelo event store.
        var detail = await new GetPaymentHandler(Queries, _store).HandleAsync(id, null, CancellationToken.None);
        Assert.True(detail.IsDeleted);
    }

    [Fact]
    public async Task Changes_made_outside_the_api_appear_in_history_and_audit()
    {
        var id = await RegisterAsync(100m);
        var payment = await Repository.GetAsync(id, CancellationToken.None);
        payment.RecordChangeFromOutside(PaymentDetails.FromHistory(130m, "BRL", new DateOnly(2026, 11, 1), PaymentMethod.Pix, "Aluguel"));
        await _store.AppendAsync(id, _customerId, payment.PersistedVersion, payment.UncommittedEvents,
            new EventMetadata(_clock.GetUtcNow(), "sistema-legado", "legacy", EventSources.Legacy), CancellationToken.None);

        var history = await new GetPaymentHistoryHandler(_store).HandleAsync(id, CancellationToken.None);
        var outside = history.Entries[^1];
        Assert.Equal(ChangeType.Amended, outside.ChangeType);
        Assert.Equal(EventSources.Legacy, outside.Source);
        Assert.Equal(new FieldChange("amount", 100m, 130m), Assert.Single(outside.Changes));

        var audit = await new GetCustomerAuditTrailHandler(_store).HandleAsync(_customerId, null, null, null, CancellationToken.None);
        Assert.Equal(1, audit.Summary.OutsideSystem);
    }

    private sealed class TestRepository(InMemoryEventStore store, IRequestContext user, TimeProvider clock) : IPaymentRepository
    {
        public async Task<Payment> GetAsync(Guid paymentId, CancellationToken ct)
        {
            var events = await store.ReadStreamAsync(paymentId, ct);
            return events.Count == 0 ? throw new NotFoundException("x") : Payment.FromHistory(events.Select(e => e.Data));
        }

        public async Task SaveAsync(Payment payment, CancellationToken ct)
        {
            await store.AppendAsync(payment.Id, payment.CustomerId, payment.PersistedVersion, payment.UncommittedEvents,
                new EventMetadata(clock.GetUtcNow(), user.UserId, user.CorrelationId), ct);
            payment.MarkEventsAsCommitted();
        }
    }
}
