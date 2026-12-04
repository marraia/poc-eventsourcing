namespace Payments.Application.Abstractions;

/// <summary>Quem está executando a operação. Vai para os metadados de cada evento (auditoria).</summary>
public interface IRequestContext
{
    string UserId { get; }
    string CorrelationId { get; }
}
