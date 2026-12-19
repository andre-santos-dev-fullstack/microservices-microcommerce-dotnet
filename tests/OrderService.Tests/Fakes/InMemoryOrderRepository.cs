using OrderService.Domain;

namespace OrderService.Tests.Fakes;

/// <summary>Repositório falso para testes unitários do serviço, sem banco de dados.</summary>
internal sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly List<Order> _orders = [];

    public int SaveChangesCalls { get; private set; }

    public IReadOnlyList<Order> Orders => _orders;

    public Task<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.Id == id));

    public Task<IReadOnlyList<Order>> ListAsync(int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Order>>(_orders.OrderByDescending(o => o.CreatedAt).Skip(skip).Take(take).ToList());

    public void Add(Order order) => _orders.Add(order);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalls++;
        return Task.CompletedTask;
    }
}
