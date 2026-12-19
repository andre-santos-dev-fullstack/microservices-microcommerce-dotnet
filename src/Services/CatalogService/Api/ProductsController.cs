using CatalogService.Application;
using Microsoft.AspNetCore.Mvc;

namespace CatalogService.Api;

[ApiController]
[Route("api/products")]
[Produces("application/json")]
public sealed class ProductsController(ProductService productService) : ControllerBase
{
    /// <summary>Cadastra um produto.</summary>
    [HttpPost]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateProductRequest request, CancellationToken cancellationToken)
    {
        var product = await productService.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    }

    /// <summary>Lista produtos com paginação, ordenados por nome.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProductResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        return Ok(await productService.ListAsync(page, pageSize, cancellationToken));
    }

    /// <summary>Consulta um produto pelo ID.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var product = await productService.GetByIdAsync(id, cancellationToken);

        return product is null ? NotFound() : Ok(product);
    }

    /// <summary>Atualiza nome, descrição e preço de um produto.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var product = await productService.UpdateAsync(id, request, cancellationToken);

        return product is null ? NotFound() : Ok(product);
    }

    /// <summary>Exclui um produto.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        return await productService.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }

    /// <summary>Verifica se há estoque suficiente para a quantidade informada.</summary>
    [HttpGet("{id:guid}/availability")]
    [ProducesResponseType<StockAvailabilityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckAvailability(Guid id, [FromQuery] int quantity = 1, CancellationToken cancellationToken = default)
    {
        var availability = await productService.CheckAvailabilityAsync(id, quantity, cancellationToken);

        return availability is null ? NotFound() : Ok(availability);
    }

    /// <summary>Define a quantidade em estoque de um produto.</summary>
    [HttpPut("{id:guid}/stock")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStock(Guid id, UpdateStockRequest request, CancellationToken cancellationToken)
    {
        var product = await productService.UpdateStockAsync(id, request, cancellationToken);

        return product is null ? NotFound() : Ok(product);
    }
}
