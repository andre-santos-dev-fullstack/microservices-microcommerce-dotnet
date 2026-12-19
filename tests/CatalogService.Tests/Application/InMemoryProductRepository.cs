using CatalogService.Domain;

namespace CatalogService.Tests.Application;

/// <summary>Repositório falso para testes unitários do serviço, sem banco de dados.</summary>
internal sealed class InMemoryProductRepository : IProductRepository
{
    private readonly List<Product> _products = [];

    public int SaveChangesCalls { get; private set; }

    public IReadOnlyList<Product> Products => _products;

    public Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_products.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<Product>> ListAsync(int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Product>>(_products.OrderBy(p => p.Name).Skip(skip).Take(take).ToList());

    public void Add(Product product) => _products.Add(product);

    public void Remove(Product product) => _products.Remove(product);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalls++;
        return Task.CompletedTask;
    }
}
