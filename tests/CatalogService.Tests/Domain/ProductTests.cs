using CatalogService.Domain;

namespace CatalogService.Tests.Domain;

public sealed class ProductTests
{
    [Fact]
    public void Create_WithValidData_SetsProperties()
    {
        var product = Product.Create("  Teclado mecânico  ", "ABNT2", 349.90m, 10);

        Assert.NotEqual(Guid.Empty, product.Id);
        Assert.Equal("Teclado mecânico", product.Name);
        Assert.Equal("ABNT2", product.Description);
        Assert.Equal(349.90m, product.Price);
        Assert.Equal(10, product.StockQuantity);
        Assert.Null(product.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutName_Throws(string name)
    {
        Assert.Throws<DomainException>(() => Product.Create(name, null, 10m, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_WithNonPositivePrice_Throws(decimal price)
    {
        Assert.Throws<DomainException>(() => Product.Create("Mouse", null, price, 1));
    }

    [Fact]
    public void Create_WithNegativeStock_Throws()
    {
        Assert.Throws<DomainException>(() => Product.Create("Mouse", null, 10m, -1));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void HasStock_ComparesRequestedWithAvailable(int requested, bool expected)
    {
        var product = Product.Create("Monitor", null, 999m, 10);

        Assert.Equal(expected, product.HasStock(requested));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void HasStock_WithNonPositiveQuantity_Throws(int requested)
    {
        var product = Product.Create("Monitor", null, 999m, 10);

        Assert.Throws<DomainException>(() => product.HasStock(requested));
    }

    [Fact]
    public void UpdateStock_ChangesQuantityAndSetsUpdatedAt()
    {
        var product = Product.Create("Headset", null, 199m, 3);

        product.UpdateStock(7);

        Assert.Equal(7, product.StockQuantity);
        Assert.NotNull(product.UpdatedAt);
    }

    [Fact]
    public void UpdateStock_WithNegativeQuantity_KeepsPreviousValue()
    {
        var product = Product.Create("Headset", null, 199m, 3);

        Assert.Throws<DomainException>(() => product.UpdateStock(-1));
        Assert.Equal(3, product.StockQuantity);
    }
}
