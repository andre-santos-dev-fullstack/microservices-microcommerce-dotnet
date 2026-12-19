using OrderService.Domain;

namespace OrderService.Tests.Domain;

public sealed class OrderTests
{
    private static readonly OrderLine Keyboard = new(Guid.NewGuid(), "Teclado", 300m, 2);
    private static readonly OrderLine Mouse = new(Guid.NewGuid(), "Mouse", 50.50m, 1);

    [Fact]
    public void Create_WithValidLines_CalculatesTotalAndStartsAsCreated()
    {
        var order = Order.Create("cliente@exemplo.com", [Keyboard, Mouse]);

        Assert.NotEqual(Guid.Empty, order.Id);
        Assert.Equal(OrderStatus.Created, order.Status);
        Assert.Equal(650.50m, order.TotalAmount);
        Assert.Equal(2, order.Items.Count);
        Assert.All(order.Items, item => Assert.Equal(order.Id, item.OrderId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sem-arroba")]
    public void Create_WithInvalidEmail_Throws(string email)
    {
        Assert.Throws<DomainException>(() => Order.Create(email, [Keyboard]));
    }

    [Fact]
    public void Create_WithoutLines_Throws()
    {
        Assert.Throws<DomainException>(() => Order.Create("cliente@exemplo.com", []));
    }

    [Fact]
    public void Create_WithRepeatedProduct_Throws()
    {
        Assert.Throws<DomainException>(() => Order.Create("cliente@exemplo.com", [Keyboard, Keyboard]));
    }

    [Fact]
    public void Create_WithNonPositiveQuantity_Throws()
    {
        var line = new OrderLine(Guid.NewGuid(), "Teclado", 300m, 0);

        Assert.Throws<DomainException>(() => Order.Create("cliente@exemplo.com", [line]));
    }

    [Fact]
    public void Cancel_ChangesStatusAndSetsCancelledAt()
    {
        var order = Order.Create("cliente@exemplo.com", [Keyboard]);

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.NotNull(order.CancelledAt);
    }

    [Fact]
    public void Cancel_WhenAlreadyCancelled_Throws()
    {
        var order = Order.Create("cliente@exemplo.com", [Keyboard]);
        order.Cancel();

        Assert.Throws<DomainException>(order.Cancel);
    }
}
