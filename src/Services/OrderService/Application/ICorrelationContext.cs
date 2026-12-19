namespace OrderService.Application;

/// <summary>Identificador de correlação da requisição atual, propagado nos eventos publicados.</summary>
public interface ICorrelationContext
{
    Guid CorrelationId { get; }
}
