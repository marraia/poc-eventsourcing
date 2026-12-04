using Payments.Application.Payments.Commands;
using Payments.Application.Payments.History;
using Payments.Application.Payments.Queries;

namespace Payments.Api.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        MapCustomerRoutes(app.MapGroup("/customers/{customerId:guid}").WithTags("Clientes"));
        MapPaymentRoutes(app.MapGroup("/payments/{paymentId:guid}").WithTags("Pagamentos"));
        return app;
    }

    private static void MapCustomerRoutes(RouteGroupBuilder customer)
    {
        customer.MapPost("/payments", async (
                Guid customerId, RegisterPaymentRequest body, RegisterPaymentHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new RegisterPaymentCommand(
                    customerId, body.Amount, body.Currency, body.PaymentDate, body.Method, body.Description), ct);

                return Results.Created($"/payments/{result.PaymentId}", result);
            })
            .WithSummary("Inclui um pagamento para o cliente");

        customer.MapGet("/payments", async (
                Guid customerId, bool? includeDeleted, GetCustomerPaymentsHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(customerId, includeDeleted ?? false, ct)))
            .WithSummary("Lista os pagamentos atuais do cliente (excluídos só com includeDeleted=true)");

        customer.MapGet("/payments/audit", async (
                Guid customerId, DateTimeOffset? from, DateTimeOffset? to, ChangeType? changeType,
                GetCustomerAuditTrailHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(customerId, from, to, changeType, ct)))
            .WithSummary("Trilha de auditoria: todas as inclusões, alterações, exclusões e restaurações do cliente, com o diff de cada uma");
    }

    private static void MapPaymentRoutes(RouteGroupBuilder payment)
    {
        payment.MapGet("/", async (
                Guid paymentId, int? version, GetPaymentHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(paymentId, version, ct)))
            .WithSummary("Estado atual do pagamento, ou o estado numa versão passada (?version=N)");

        payment.MapPut("/", async (
                Guid paymentId, AmendPaymentRequest body, AmendPaymentHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(new AmendPaymentCommand(
                    paymentId, body.ExpectedVersion, body.Amount, body.Currency, body.PaymentDate,
                    body.Method, body.Description, body.Reason), ct)))
            .WithSummary("Altera um pagamento (gera o evento PaymentAmended)");

        // Exclusão é um comando com dados (motivo), por isso POST em vez de DELETE com body.
        payment.MapPost("/delete", async (
                Guid paymentId, DeletePaymentRequest body, DeletePaymentHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(
                    new DeletePaymentCommand(paymentId, body.ExpectedVersion, body.Reason), ct)))
            .WithSummary("Exclui (logicamente) um pagamento; o histórico é preservado");

        payment.MapPost("/restore", async (
                Guid paymentId, RestorePaymentRequest body, RestorePaymentHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(
                    new RestorePaymentCommand(paymentId, body.ExpectedVersion, body.Reason), ct)))
            .WithSummary("Restaura um pagamento excluído");

        payment.MapGet("/history", async (
                Guid paymentId, GetPaymentHistoryHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(paymentId, ct)))
            .WithSummary("Histórico completo do pagamento: cada versão com o que mudou, quando, quem e por quê");

        payment.MapGet("/compare", async (
                Guid paymentId, int from, int? to, ComparePaymentVersionsHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(paymentId, from, to, ct)))
            .WithSummary("Compara duas versões quaisquer do pagamento (to omitido = versão atual)");

        payment.MapGet("/events", async (
                Guid paymentId, GetPaymentEventsHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(paymentId, ct)))
            .WithSummary("Eventos brutos do stream, como gravados no event store");
    }
}
