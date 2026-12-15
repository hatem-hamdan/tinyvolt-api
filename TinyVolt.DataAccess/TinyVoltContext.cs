using Microsoft.EntityFrameworkCore;

namespace TinyVolt.DataAccess;

public class TinyVoltContext : DbContext
{
    public TinyVoltContext(DbContextOptions<TinyVoltContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Variant> Variants => Set<Variant>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<ReturnRequest> Returns => Set<ReturnRequest>();

    public DbSet<ReturnLine> ReturnItems => Set<ReturnLine>();

    public DbSet<Visit> Visits => Set<Visit>();

    public DbSet<CartEvent> CartEvents => Set<CartEvent>();

    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<StoreSetting> StoreSettings => Set<StoreSetting>();

    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(e => e.UserID);
            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.Email).HasMaxLength(255).IsUnicode(false);
            entity.Property(e => e.PasswordHash).HasMaxLength(255).IsUnicode(false);
            entity.Property(e => e.Provider).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Role).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.Email).IsUnique();
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("Products");
            entity.HasKey(e => e.ProductID);
            entity.Property(e => e.Name).HasMaxLength(150);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Image1).HasMaxLength(500).IsUnicode(false);
            entity.Property(e => e.Image2).HasMaxLength(500).IsUnicode(false);
            entity.Property(e => e.Image3).HasMaxLength(500).IsUnicode(false);
        });

        modelBuilder.Entity<Variant>(entity =>
        {
            entity.ToTable("Variants");
            entity.HasKey(e => e.VariantID);
            entity.Property(e => e.Color).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Capacity).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.PriceUSD).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.PriceGBP).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Stock).HasDefaultValue(0);
            entity.HasIndex(e => new { e.ProductID, e.Color, e.Capacity }).IsUnique();
            entity.HasOne(e => e.Product)
                .WithMany(e => e.Variants)
                .HasForeignKey(e => e.ProductID)
                .IsRequired(false);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("Orders");
            entity.HasKey(e => e.OrderID);
            entity.Property(e => e.OrderNumber).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.Email).HasMaxLength(255).IsUnicode(false);
            entity.Property(e => e.AddressLine).HasMaxLength(255);
            entity.Property(e => e.District).HasMaxLength(60);
            entity.Property(e => e.MapitOrderId).HasMaxLength(40);
            entity.Property(e => e.MapitShipmentId).HasMaxLength(40);
            entity.Property(e => e.ShipmentStatus).HasMaxLength(30);
            entity.Property(e => e.ShipmentCompany).HasMaxLength(80);
            entity.Property(e => e.TrackingUrl).HasMaxLength(400);
            entity.Property(e => e.AwbUrl).HasMaxLength(400);
            entity.Property(e => e.ShipmentError).HasMaxLength(300);
            entity.Property(e => e.City).HasMaxLength(100);
            entity.Property(e => e.PostalCode).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Country).HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.Region).HasMaxLength(100);
            entity.Property(e => e.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
            entity.Property(e => e.ShippingAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Total).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.TrackingNumber).HasMaxLength(50).IsUnicode(false);
            entity.Property(e => e.PaypalOrderId).HasMaxLength(40).IsUnicode(false);
            entity.Property(e => e.PaymentMethod).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.TampayOrderId).HasMaxLength(80).IsUnicode(false);
            entity.Property(e => e.TampayStatus).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.TuwaiqMerchantTxId).HasMaxLength(120).IsUnicode(false);
            entity.Property(e => e.AdsPayload).HasMaxLength(1200);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.Property(e => e.DeliveredAt).HasColumnType("datetime");
            entity.Property(e => e.CancelledAt).HasColumnType("datetime");
            entity.Property(e => e.RefundedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.OrderNumber).IsUnique();
            entity.HasIndex(e => e.TampayOrderId)
                .IsUnique()
                .HasFilter("[TampayOrderId] IS NOT NULL");
            entity.HasIndex(e => e.TuwaiqMerchantTxId)
                .IsUnique()
                .HasFilter("[TuwaiqMerchantTxId] IS NOT NULL");
            entity.HasOne(e => e.User)
                .WithMany(e => e.Orders)
                .HasForeignKey(e => e.UserID);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("OrderItems");
            entity.HasKey(e => e.OrderItemID);
            entity.Property(e => e.Color).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Capacity).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.UnitPrice).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.LineTotal).HasColumnType("decimal(10, 2)");
            entity.HasOne(e => e.Order)
                .WithMany(e => e.Items)
                .HasForeignKey(e => e.OrderID);
            entity.HasOne(e => e.Variant)
                .WithMany(e => e.OrderItems)
                .HasForeignKey(e => e.VariantID);
        });

        modelBuilder.Entity<ReturnRequest>(entity =>
        {
            entity.ToTable("Returns");
            entity.HasKey(e => e.ReturnID);
            entity.Property(e => e.ReturnNumber).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.Property(e => e.UpdatedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.ReturnNumber).IsUnique();
            entity.HasOne(e => e.Order)
                .WithMany(e => e.Returns)
                .HasForeignKey(e => e.OrderID);
        });

        modelBuilder.Entity<ReturnLine>(entity =>
        {
            entity.ToTable("ReturnItems");
            entity.HasKey(e => e.ReturnItemID);
            entity.HasIndex(e => new { e.ReturnID, e.OrderItemID }).IsUnique();
            entity.HasOne(e => e.Return)
                .WithMany(e => e.Items)
                .HasForeignKey(e => e.ReturnID);
            entity.HasOne(e => e.OrderItem)
                .WithMany()
                .HasForeignKey(e => e.OrderItemID);
        });

        modelBuilder.Entity<Visit>(entity =>
        {
            entity.ToTable("Visits");
            entity.HasKey(e => e.VisitID);
            entity.Property(e => e.IpAddress).HasMaxLength(45).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
        });

        modelBuilder.Entity<CartEvent>(entity =>
        {
            entity.ToTable("CartEvents");
            entity.HasKey(e => e.CartEventID);
            entity.Property(e => e.IpAddress).HasMaxLength(45).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserID);
            entity.HasOne(e => e.Variant)
                .WithMany()
                .HasForeignKey(e => e.VariantID);
        });

        modelBuilder.Entity<PasswordReset>(entity =>
        {
            entity.ToTable("PasswordResets");
            entity.HasKey(e => e.ResetID);
            entity.Property(e => e.TokenHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
            entity.Property(e => e.ExpiresAt).HasColumnType("datetime");
            entity.Property(e => e.UsedAt).HasColumnType("datetime");
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.TokenHash).IsUnique();
            entity.HasOne(e => e.User)
                .WithMany(e => e.PasswordResets)
                .HasForeignKey(e => e.UserID);
        });

        modelBuilder.Entity<StoreSetting>(entity =>
        {
            entity.ToTable("StoreSettings");
            entity.HasKey(e => e.SettingKey);
            entity.Property(e => e.SettingKey).HasMaxLength(50).IsUnicode(false);
            entity.Property(e => e.SettingValue).HasMaxLength(200);
        });

        modelBuilder.Entity<ProductReview>(entity =>
        {
            entity.ToTable("ProductReviews");
            entity.HasKey(e => e.ReviewID);
            entity.Property(e => e.Storefront).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Body).HasMaxLength(400);
            entity.Property(e => e.CreatedAt).HasColumnType("datetime");
            entity.HasIndex(e => new { e.UserID, e.Storefront }).IsUnique();
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserID);
        });
    }
}
