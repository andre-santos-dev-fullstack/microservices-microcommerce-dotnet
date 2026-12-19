namespace CatalogService.Domain;

/// <summary>Violação de uma regra de negócio. A API traduz para HTTP 400.</summary>
public sealed class DomainException(string message) : Exception(message);
