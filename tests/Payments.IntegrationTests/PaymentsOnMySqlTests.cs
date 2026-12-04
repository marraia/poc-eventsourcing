using Payments.Application.Abstractions;
using Payments.Application.Payments.Commands;
using Payments.Application.Payments.History;
using Payments.Application.Payments.Queries;
using Payments.Domain.Payments;

namespace Payments.IntegrationTests;

[Collection(nameof(MySqlCollection))]
public sealed class PaymentsOnMySqlTests(MySqlFixture db)
{
    private readonly Guid _customerId = Guid.NewGuid();
    private static readonly CancellationToken Ct = CancellationToken.None;

    private async Task<Guid> RegisterAsync(decimal amount = 1500m)
    {
        var result = await db.Get<RegisterPaymentHandler>().HandleAsync(
            new RegisterPaymentCommand(_customerId, amount, "BRL", new DateOnly(2026, 11, 5), PaymentMethod.Pix, "Aluguel novembro"), Ct);
        return result.PaymentId;
    }

    private async Task<int> AmendAsync(Guid id, decimal amount, int? expectedVersion = null)
    {
        var result = await db.Get<AmendPaymentHandler>().HandleAsync(
            new AmendPaymentCommand(id, expectedVersion, amount, "BRL", new DateOnly(2026, 11, 5), PaymentMethod.Pix, "Aluguel novembro", "correção"), Ct);
        return result.Version;
    }

    private Task<decimal?> AmountInTableAsync(Guid id) =>
        db.ScalarAsync<decimal?>("SELECT amount FROM payments WHERE payment_id = @id", new { id });

    private async Task<HistoryEntry[]> HistoryAsync(Guid id) =>
        (await db.Get<GetPaymentHistoryHandler>().HandleAsync(id, Ct)).Entries.ToArray();

    [Fact]
    public async Task Register_writes_the_row_and_the_event_in_the_same_transaction()
    {
        var id = await RegisterAsync(1500m);

        Assert.Equal(1500m, await AmountInTableAsync(id));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT COUNT(*) FROM payment_events WHERE stream_id = @id", new { id }));
        Assert.Equal(1, await db.ScalarAsync<int>("SELECT version FROM payment_streams WHERE stream_id = @id", new { id }));

        var current = await db.Get<GetPaymentHandler>().HandleAsync(id, null, Ct);
        Assert.Equal(1, current.Version);
    }

    [Fact]
    public async Task Amend_updates_the_table_immediately()
    {
        var id = await RegisterAsync(1500m);
        await AmendAsync(id, 1550m, expectedVersion: 1);

        Assert.Equal(1550m, await AmountInTableAsync(id));
        var change = (await HistoryAsync(id))[^1];
        Assert.Equal(new FieldChange("amount", 1500m, 1550m), Assert.Single(change.Changes));
    }

    [Fact]
    public async Task Delete_is_physical_and_restore_recreates_the_identical_row_from_the_event_store()
    {
        var id = await RegisterAsync();
        // Coluna que só o legado usa (o domínio não conhece): precisa sobreviver ao excluir + restaurar.
        await db.LegacySqlAsync("UPDATE payments SET cost_center = 'CC-999' WHERE payment_id = @id", new { id });

        await db.Get<DeletePaymentHandler>().HandleAsync(new DeletePaymentCommand(id, null, "lançado em duplicidade"), Ct);

        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT COUNT(*) FROM payments WHERE payment_id = @id", new { id }));
        var deleted = Assert.Single(await db.Get<GetDeletedPaymentsHandler>().HandleAsync(_customerId, Ct));
        Assert.Equal("lançado em duplicidade", deleted.Reason);
        Assert.Empty(await db.Get<GetCustomerPaymentsHandler>().HandleAsync(_customerId, includeDeleted: false, Ct));

        await db.Get<RestorePaymentHandler>().HandleAsync(new RestorePaymentCommand(id, null, "excluído por engano"), Ct);

        Assert.Equal("CC-999", await db.ScalarAsync<string>("SELECT cost_center FROM payments WHERE payment_id = @id", new { id }));
        Assert.Equal(1500m, await AmountInTableAsync(id));
        Assert.Empty(await db.Get<GetDeletedPaymentsHandler>().HandleAsync(_customerId, Ct));
    }

    [Fact]
    public async Task Legacy_update_is_recorded_by_reconciliation()
    {
        var id = await RegisterAsync(1500m);
        await db.LegacySqlAsync("UPDATE payments SET amount = 1499.90, method = 'BankSlip' WHERE payment_id = @id", new { id });

        await db.Get<ILegacyChangeCapture>().CaptureAsync(Ct);

        var outside = (await HistoryAsync(id))[^1];
        Assert.Equal(EventSources.Legacy, outside.Source);
        Assert.Equal("sistema-legado", outside.PerformedBy);
        Assert.Contains(new FieldChange("amount", 1500m, 1499.90m), outside.Changes);
        Assert.Contains(new FieldChange("method", PaymentMethod.Pix, PaymentMethod.BankSlip), outside.Changes);

        // Rodar de novo não duplica: a impressão digital já foi atualizada.
        await db.Get<ILegacyChangeCapture>().CaptureAsync(Ct);
        Assert.Equal(2, (await HistoryAsync(id)).Length);
    }

    [Fact]
    public async Task Legacy_delete_and_insert_are_recorded_by_reconciliation()
    {
        var deletedByLegacy = await RegisterAsync();
        var insertedByLegacy = Guid.NewGuid();
        await db.LegacySqlAsync("DELETE FROM payments WHERE payment_id = @deletedByLegacy", new { deletedByLegacy });
        await db.LegacySqlAsync("""
            INSERT INTO payments (payment_id, customer_id, amount, currency, payment_date, method, description, cost_center)
            VALUES (@insertedByLegacy, @_customerId, 77.70, 'BRL', '2026-11-20', 'Cash', 'Lançado pelo legado', 'CC-1')
            """, new { insertedByLegacy, _customerId });

        await db.Get<ILegacyChangeCapture>().CaptureAsync(Ct);

        var deletion = (await HistoryAsync(deletedByLegacy))[^1];
        Assert.Equal(ChangeType.Deleted, deletion.ChangeType);
        Assert.Equal(EventSources.Legacy, deletion.Source);

        var insertion = Assert.Single(await HistoryAsync(insertedByLegacy));
        Assert.Equal(ChangeType.Registered, insertion.ChangeType);
        Assert.Equal(EventSources.Legacy, insertion.Source);

        // O excluído pelo legado pode ser restaurado pela API: a linha volta igual.
        await db.Get<RestorePaymentHandler>().HandleAsync(new RestorePaymentCommand(deletedByLegacy, null, "excluído por engano"), Ct);
        Assert.Equal(1500m, await AmountInTableAsync(deletedByLegacy));
    }

    [Fact]
    public async Task Command_after_legacy_change_records_it_first_and_rejects_the_stale_version()
    {
        var id = await RegisterAsync(1500m);
        await db.LegacySqlAsync("UPDATE payments SET amount = 1600 WHERE payment_id = @id", new { id });

        // Usuário estava vendo a v1: recebe conflito em vez de sobrescrever o legado sem registro.
        await Assert.ThrowsAsync<ConcurrencyException>(() => AmendAsync(id, 1700m, expectedVersion: 1));

        var history = await HistoryAsync(id);
        Assert.Equal(EventSources.Legacy, history[^1].Source);      // a mudança do legado já está no histórico
        Assert.Equal(1600m, await AmountInTableAsync(id));          // e nada foi sobrescrito

        // Recarregou (v2): agora a alteração passa.
        await AmendAsync(id, 1700m, expectedVersion: 2);
        Assert.Equal(1700m, await AmountInTableAsync(id));
    }

    [Fact]
    public async Task Failure_in_the_event_store_rolls_back_the_table_change()
    {
        var id = await RegisterAsync(1500m);
        var repository = db.Get<IPaymentRepository>();

        // Duas operações carregam a mesma versão; só a primeira pode gravar.
        var first = await repository.GetAsync(id, Ct);
        var second = await db.Get<IPaymentRepository>().GetAsync(id, Ct);
        first.Amend(PaymentDetails.Create(1501m, "BRL", new DateOnly(2026, 11, 5), PaymentMethod.Pix, "Aluguel novembro"), "a");
        second.Amend(PaymentDetails.Create(9999m, "BRL", new DateOnly(2026, 11, 5), PaymentMethod.Pix, "Aluguel novembro"), "b");

        await repository.SaveAsync(first, Ct);
        await Assert.ThrowsAsync<ConcurrencyException>(() => db.Get<IPaymentRepository>().SaveAsync(second, Ct));

        Assert.Equal(1501m, await AmountInTableAsync(id));          // a tabela não recebeu o 9999
        Assert.Equal(2, (await HistoryAsync(id)).Length);
    }

    [Fact]
    public async Task Baseline_import_brings_existing_rows_into_the_event_store()
    {
        var seeded = Guid.Parse("0b7e3c10-0000-4000-8000-000000000001"); // do script da tabela legada
        var entry = Assert.Single(await HistoryAsync(seeded));
        Assert.Equal(ChangeType.Imported, entry.ChangeType);
        Assert.Equal(EventSources.Import, entry.Source);

        var again = await db.Get<IBaselineImporter>().ImportAsync(Ct);
        Assert.Equal(0, again.Imported);
        Assert.True(again.AlreadyCompleted);
    }
}
