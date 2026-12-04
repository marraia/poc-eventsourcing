using Payments.Application.Abstractions;

namespace Payments.Api.Infrastructure;

/// <summary>
/// Identifica quem fez a operação. Na POC vem do header <c>X-User-Id</c>;
/// em produção viria do token (claim "sub") após autenticação.
/// </summary>
internal sealed class HttpRequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public const string UserIdHeader = "X-User-Id";
    public const string CorrelationIdHeader = "X-Correlation-Id";

    private HttpContext Context => accessor.HttpContext
        ?? throw new InvalidOperationException("Sem HttpContext ativo.");

    public string UserId =>
        Context.Request.Headers[UserIdHeader].FirstOrDefault() is { Length: > 0 } user ? user : "anonymous";

    public string CorrelationId =>
        Context.Request.Headers[CorrelationIdHeader].FirstOrDefault() is { Length: > 0 } id ? id : Context.TraceIdentifier;
}
