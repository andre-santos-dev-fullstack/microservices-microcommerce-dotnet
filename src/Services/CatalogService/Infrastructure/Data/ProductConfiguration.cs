using CatalogService.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Data;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // Nomes em snake_case, convenção do PostgreSQL.
        builder.ToTable("products");

        builder.HasKey(p => p.Id).HasName("pk_products");
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(p => p.Name).HasColumnName("name").HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(p => p.Description).HasColumnName("description").HasMaxLength(Product.DescriptionMaxLength);
        builder.Property(p => p.Price).HasColumnName("price").HasPrecision(18, 2);
        builder.Property(p => p.StockQuantity).HasColumnName("stock_quantity");
        builder.Property(p => p.CreatedAt).HasColumnName("created_at");
        builder.Property(p => p.UpdatedAt).HasColumnName("updated_at");

        builder.HasIndex(p => p.Name).HasDatabaseName("ix_products_name");

        builder.ToTable(t => t.HasCheckConstraint("ck_products_price_positive", "price > 0"));
        builder.ToTable(t => t.HasCheckConstraint("ck_products_stock_non_negative", "stock_quantity >= 0"));
    }
}
