using Microsoft.EntityFrameworkCore;

namespace BACKEND;

public enum RoleName { ADMIN, USER, STAFF, SHIPPER }
public enum OrderStatus { PENDING, ASSIGNED, PICKED_UP, DELIVERED, COMPLETED, DISPUTED, CANCELED, RETURNED }
public enum PaymentStatus { PENDING, SUCCESS, FAILED }
public enum PaymentMethod { VNPAY, SEPAY }
public enum DefectType { MINT, MINOR_FLAW, STAINED, MISSING_BUTTON, TORN, FADED, OTHER }

public class User
{
    public long Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? WardCode { get; set; }
    public int? DistrictId { get; set; }
    public int? ProvinceId { get; set; }
    public string? Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public bool Active { get; set; } = true;
    public ICollection<Role> Roles { get; set; } = new List<Role>();
}

public class Role
{
    public long Id { get; set; }
    public RoleName Name { get; set; }
    public ICollection<User> Users { get; set; } = new List<User>();
}

public class OtpEntity
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string OtpCode { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public string Purpose { get; set; } = "REGISTER"; // REGISTER | FORGOT_PASSWORD
}

public class Category
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long? ParentId { get; set; }
    public Category? Parent { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
}

public class Color
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
}

public class Product
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public long? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Brand { get; set; } = "";
    public string? Gender { get; set; }
    public long? SellerId { get; set; }
    public User? Seller { get; set; }
    public string? Status { get; set; } = "ACTIVE";
    public string? Style { get; set; }
    public int? ConditionPercentage { get; set; } = 100;
    public float? Length { get; set; }
    public float? Shoulder { get; set; }
    public float? Chest { get; set; }
    public float? Waist { get; set; }
    public int Stock { get; set; }
    public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
    public ICollection<ProductSize> Sizes { get; set; } = new List<ProductSize>();
    public ICollection<ProductDefect> Defects { get; set; } = new List<ProductDefect>();
    public ICollection<Color> Colors { get; set; } = new List<Color>();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ProductImage
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string ImageUrl { get; set; } = "";
}

public class ProductSize
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Size { get; set; } = "";
}

public class ProductDefect
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public DefectType Defect { get; set; }
}

public class Cart
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public ICollection<CartItem> Items { get; set; } = new List<CartItem>();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CartItem
{
    public long Id { get; set; }
    public long CartId { get; set; }
    public Cart Cart { get; set; } = null!;
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class Order
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingWardCode { get; set; }
    public int? ShippingDistrictId { get; set; }
    public int? ShippingProvinceId { get; set; }
    public long? UserId { get; set; }
    public User? User { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.PENDING;
    public decimal TotalAmount { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public PaymentStatus? PaymentStatus { get; set; } = BACKEND.PaymentStatus.PENDING;
    public string? PaymentTxnRef { get; set; }
    public string? PaymentTransactionNo { get; set; }
    public DateTime? PaymentPaidAt { get; set; }
    public long? ShipperId { get; set; }
    public User? Shipper { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? Note { get; set; }
    public bool EscrowReleased { get; set; }
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class OrderItem
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public long? ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class Wallet
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public decimal Balance { get; set; }
    public decimal EscrowBalance { get; set; }
    public decimal TotalCommission { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankAccountName { get; set; }
    public ICollection<WalletTransaction> Transactions { get; set; } = new List<WalletTransaction>();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class WalletTransaction
{
    public long Id { get; set; }
    public long WalletId { get; set; }
    public Wallet Wallet { get; set; } = null!;
    public decimal Amount { get; set; }
    public string Type { get; set; } = "";
    public string Status { get; set; } = "SUCCESS";
    public string? Description { get; set; }
    public long? OrderId { get; set; }
    public Order? Order { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Notification
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Type { get; set; } = "SYSTEM";
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ContactMessage
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string? Subject { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<OtpEntity> Otps => Set<OtpEntity>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Color> Colors => Set<Color>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<Role>().Property(r => r.Name).HasConversion<string>();
        modelBuilder.Entity<Role>().HasIndex(r => r.Name).IsUnique();
        modelBuilder.Entity<Product>().Property(p => p.Price).HasPrecision(12, 2);
        modelBuilder.Entity<Product>().Property(p => p.Status).HasMaxLength(30);
        modelBuilder.Entity<ProductDefect>().Property(d => d.Defect).HasConversion<string>();
        modelBuilder.Entity<Cart>().HasIndex(c => c.UserId).IsUnique();
        modelBuilder.Entity<Order>().HasIndex(o => o.Code).IsUnique();
        modelBuilder.Entity<Order>().Property(o => o.Status).HasConversion<string>();
        modelBuilder.Entity<Order>().Property(o => o.PaymentStatus).HasConversion<string>();
        modelBuilder.Entity<Order>().Property(o => o.PaymentMethod).HasConversion<string>();
        modelBuilder.Entity<Order>().Property(o => o.TotalAmount).HasPrecision(12, 2);
        modelBuilder.Entity<Order>().HasOne(o => o.Shipper).WithMany().HasForeignKey(o => o.ShipperId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<OrderItem>().Property(i => i.UnitPrice).HasPrecision(12, 2);
        modelBuilder.Entity<OrderItem>().Property(i => i.LineTotal).HasPrecision(12, 2);
        modelBuilder.Entity<CartItem>().Property(i => i.UnitPrice).HasPrecision(12, 2);
        modelBuilder.Entity<CartItem>().Property(i => i.LineTotal).HasPrecision(12, 2);
        modelBuilder.Entity<Wallet>().HasIndex(w => w.UserId).IsUnique();
        modelBuilder.Entity<Wallet>().Property(w => w.Balance).HasPrecision(15, 2);
        modelBuilder.Entity<Wallet>().Property(w => w.EscrowBalance).HasPrecision(15, 2);
        modelBuilder.Entity<Wallet>().Property(w => w.TotalCommission).HasPrecision(15, 2);
        modelBuilder.Entity<WalletTransaction>().Property(t => t.Amount).HasPrecision(15, 2);
    }
}

public static class DbSeeder
{
    public static void Seed(AppDbContext db)
    {
        foreach (var roleName in Enum.GetValues<RoleName>())
        {
            if (!db.Roles.Any(r => r.Name == roleName))
            {
                db.Roles.Add(new Role { Name = roleName });
            }
        }
        db.SaveChanges();

        SeedUser(db, "Twinl Admin", "twinladmin@gmail.com", "Twinl14124869@", RoleName.ADMIN);
        SeedUser(db, "Nhan vien Staff", "staff@gmail.com", "123456", RoleName.STAFF);
        SeedUser(db, "Nguoi dung User", "user@gmail.com", "123456", RoleName.USER);
        SeedUser(db, "Nhan vien Shipper", "shipper@gmail.com", "123456", RoleName.SHIPPER);

        if (!db.Categories.Any())
        {
            var women = new Category { Name = "Nữ" };
            var men = new Category { Name = "Nam" };
            var sport = new Category { Name = "Thể thao" };
            db.Categories.AddRange(women, men, sport);
            db.SaveChanges();
            db.Categories.AddRange(
                new Category { Name = "Áo (Nữ)", ParentId = women.Id },
                new Category { Name = "Quần (Nữ)", ParentId = women.Id },
                new Category { Name = "Váy (Nữ)", ParentId = women.Id },
                new Category { Name = "Áo (Nam)", ParentId = men.Id },
                new Category { Name = "Quần (Nam)", ParentId = men.Id },
                new Category { Name = "Giày thể thao", ParentId = sport.Id }
            );
        }

        EnsureCategory(db, "Nữ");
        EnsureCategory(db, "Nam");
        EnsureCategory(db, "Thể thao");

        if (!db.Colors.Any())
        {
            db.Colors.AddRange(new Color { Name = "Den" }, new Color { Name = "Trang" }, new Color { Name = "Do" }, new Color { Name = "Xanh" });
        }

        db.SaveChanges();
        SeedProducts(db);
    }

    private static void SeedUser(AppDbContext db, string displayName, string email, string password, RoleName roleName)
    {
        if (db.Users.Any(u => u.Email == email))
        {
            return;
        }

        var role = db.Roles.Single(r => r.Name == roleName);
        var user = new User
        {
            DisplayName = displayName,
            Email = email,
            Password = BCrypt.Net.BCrypt.HashPassword(password),
            Active = true,
            Phone = roleName == RoleName.USER ? "0900000000" : null,
            Address = roleName == RoleName.USER ? "1 Nguyen Hue, Quan 1, TP HCM" : null,
            WardCode = roleName == RoleName.USER ? "26734" : null,
            DistrictId = roleName == RoleName.USER ? 760 : null,
            ProvinceId = roleName == RoleName.USER ? 79 : null,
            Roles = new List<Role> { role }
        };
        db.Users.Add(user);
    }

    private static Category EnsureCategory(AppDbContext db, string name)
    {
        var category = db.Categories.FirstOrDefault(c => c.Name == name && c.ParentId == null);
        if (category != null) return category;
        category = new Category { Name = name };
        db.Categories.Add(category);
        db.SaveChanges();
        return category;
    }

    private static void SeedProducts(AppDbContext db)
    {
        if (db.Products.Any()) return;

        var seller = db.Users.Include(u => u.Roles).First(u => u.Roles.Any(r => r.Name == RoleName.ADMIN));
        var women = EnsureCategory(db, "Nữ");
        var men = EnsureCategory(db, "Nam");
        var sport = EnsureCategory(db, "Thể thao");

        db.Products.AddRange(
            SampleProduct("Áo khoác denim vintage", women, seller, "Levi's", "Nữ", 420000, "https://images.unsplash.com/photo-1543076447-215ad9ba6923?w=800&q=80", "Đường phố"),
            SampleProduct("Sơ mi linen trắng", men, seller, "Uniqlo", "Nam", 280000, "https://images.unsplash.com/photo-1602810318383-e386cc2a3ccf?w=800&q=80", "Tối giản"),
            SampleProduct("Giày chạy bộ secondhand", sport, seller, "Nike", "Unisex", 650000, "https://images.unsplash.com/photo-1542291026-7eec264c27ff?w=800&q=80", "Thể thao")
        );
        db.SaveChanges();
    }

    private static Product SampleProduct(string name, Category category, User seller, string brand, string gender, decimal price, string imageUrl, string style)
    {
        return new Product
        {
            Name = name,
            Description = "Sản phẩm local demo cho FE_TWINL, tình trạng tốt và sẵn hàng.",
            CategoryId = category.Id,
            SellerId = seller.Id,
            Brand = brand,
            Gender = gender,
            Price = price,
            Status = "ACTIVE",
            Style = style,
            Stock = 5,
            ConditionPercentage = 90,
            Images = new List<ProductImage>
            {
                new() { ImageUrl = imageUrl },
                new() { ImageUrl = imageUrl },
                new() { ImageUrl = imageUrl }
            },
            Sizes = new List<ProductSize> { new() { Size = "M" }, new() { Size = "L" } },
            Defects = new List<ProductDefect> { new() { Defect = DefectType.MINOR_FLAW } }
        };
    }
}
