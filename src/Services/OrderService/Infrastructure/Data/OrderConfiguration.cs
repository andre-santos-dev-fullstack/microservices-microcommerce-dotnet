using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderService.Domain;

namespace OrderService.Infrastructure.Data;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        // Nomes em snake_case, convenção do PostgreSQL.
        builder.ToTable("orders");

        builder.HasKey(o => o.Id).HasName("pk_orders");
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(o => o.CustomerEmail).HasColumnName("customer_email")
            .HasMaxLength(Order.CustomerEmailMaxLength).IsRequired();
        builder.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.TotalAmount).HasColumnName("total_amount").HasPrecision(18, 2);
        builder.Property(o => o.CreatedAt).HasColumnName("created_at");
        builder.Property(o => o.CancelledAt).HasColumnName("cancelled_at");

        builder.HasMany(o => o.Items)
            .WithOne()
            .HasForeignKey(i => i.OrderId)
            .HasConstraintName("fk_order_items_orders")
            .OnDelete(DeleteBehavior.Cascade);

        // A coleção é exposta como somente leitura; o EF preenche o campo privado _items.
        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(o => o.CreatedAt).HasDatabaseName("ix_orders_created_at");
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("order_items");

        builder.HasKey(i => i.Id).HasName("pk_order_items");
        builder.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(i => i.OrderId).HasColumnName("order_id");
        builder.Property(i => i.ProductId).HasColumnName("product_id");
        builder.Property(i => i.ProductName).HasColumnName("product_name").HasMaxLength(200).IsRequired();
        builder.Property(i => i.UnitPrice).HasColumnName("unit_price").HasPrecision(18, 2);
        builder.Property(i => i.Quantity).HasColumnName("quantity");

        builder.Ignore(i => i.Subtotal);

        builder.HasIndex(i => i.OrderId).HasDatabaseName("ix_order_items_order_id");
    }
}
