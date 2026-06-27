using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace BACKEND;

// Đảm bảo DateTime luôn serialize với suffix Z (UTC) để FE parse đúng múi giờ
public class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => DateTime.SpecifyKind(reader.GetDateTime(), DateTimeKind.Utc);

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        => writer.WriteStringValue(DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ"));
}

public class JwtTokenService(IConfiguration configuration)
{
    public string Generate(User user)
    {
        var secret = configuration["Jwt:Secret"]!;
        var expires = int.TryParse(configuration["Jwt:ExpirationMinutes"], out var minutes) ? minutes : 1440;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Email),
            new(ClaimTypes.Name, user.Email),
            new("userId", user.Id.ToString())
        };
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role.Name.ToString())));
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expires),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public class CurrentUserService(IHttpContextAccessor accessor, AppDbContext db)
{
    public string Email => accessor.HttpContext?.User.Identity?.Name
        ?? throw new InvalidOperationException("Unauthenticated");

    public async Task<User> GetAsync()
    {
        var email = Email;
        return await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Email == email)
            ?? throw new InvalidOperationException("User not found");
    }
}

// Gửi email thật nếu cấu hình SMTP, ngược lại log ra console (dev mode)
public class EmailService(IConfiguration config, ILogger<EmailService> logger)
{
    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        var host = config["Email:Host"] ?? "";
        if (string.IsNullOrWhiteSpace(host) || config.GetValue<bool>("Email:LogToConsole"))
        {
            logger.LogInformation(
                "\n╔══════════════════════════════════════╗\n║  [EMAIL DEV - không gửi thật]        ║\n╠══════════════════════════════════════╣\n║  To      : {To}\n║  Subject : {Subject}\n║  Body    : {Body}\n╚══════════════════════════════════════╝",
                to, subject, System.Text.RegularExpressions.Regex.Replace(htmlBody, "<.*?>", ""));
            return;
        }
        using var client = new System.Net.Mail.SmtpClient(host, config.GetValue<int>("Email:Port", 587))
        {
            EnableSsl = config.GetValue<bool>("Email:EnableSsl", true),
            Credentials = new System.Net.NetworkCredential(config["Email:Username"], config["Email:Password"])
        };
        var msg = new System.Net.Mail.MailMessage(
            config["Email:From"] ?? "noreply@twinl.com", to, subject, htmlBody)
        { IsBodyHtml = true };
        await client.SendMailAsync(msg);
    }
}

public class CloudinaryService(IConfiguration config)
{
    private Cloudinary BuildClient()
    {
        var cloudName = config["Cloudinary:CloudName"] ?? throw new InvalidOperationException("Missing Cloudinary:CloudName");
        var apiKey    = config["Cloudinary:ApiKey"]    ?? throw new InvalidOperationException("Missing Cloudinary:ApiKey");
        var apiSecret = config["Cloudinary:ApiSecret"] ?? throw new InvalidOperationException("Missing Cloudinary:ApiSecret");
        return new Cloudinary(new Account(cloudName, apiKey, apiSecret)) { Api = { Secure = true } };
    }

    public async Task<string> UploadAsync(IFormFile file)
    {
        var cloudinary = BuildClient();
        await using var stream = file.OpenReadStream();
        var uploadParams = new ImageUploadParams
        {
            File       = new FileDescription(file.FileName, stream),
            Folder     = "twinl/products",
            UseFilename = false,
            UniqueFilename = true,
        };
        var result = await cloudinary.UploadAsync(uploadParams);
        if (result.Error != null)
            throw new InvalidOperationException($"Cloudinary upload failed: {result.Error.Message}");
        return result.SecureUrl.ToString();
    }

    public async Task<List<string>> UploadManyAsync(IFormFileCollection files)
    {
        var urls = new List<string>();
        foreach (var file in files) urls.Add(await UploadAsync(file));
        return urls;
    }
}

public static class Mapping
{
    public static UserResponse ToResponse(this User user) => new(
        user.Id, user.DisplayName, user.Email, user.AvatarUrl, user.Phone, user.Address,
        user.WardCode, user.DistrictId, user.ProvinceId, user.Gender, user.DateOfBirth,
        user.Active, user.Roles.Select(r => r.Name.ToString()));

    public static ProductResponse ToResponse(this Product product) => new(
        product.Id,
        product.SellerId,
        product.Seller?.DisplayName,
        product.Name,
        product.Description,
        product.Price,
        product.CategoryId,
        product.Category?.Name,
        product.Brand,
        product.Gender,
        product.Images.Select(i => i.ImageUrl),
        product.Status,
        product.Style,
        product.Stock,
        product.Sizes.Select(s => s.Size),
        product.Colors.Select(c => c.Id),
        product.Colors.Select(c => c.Name),
        product.ConditionPercentage,
        product.Length,
        product.Shoulder,
        product.Chest,
        product.Waist,
        product.Defects.Select(d => d.Defect),
        product.CreatedAt,
        product.UpdatedAt);

    public static CategoryResponse ToResponse(this Category category) => new(
        category.Id,
        category.Name,
        category.ParentId,
        category.Children.Select(c => c.ToResponse()));

    public static OrderResponse ToResponse(this Order order)
    {
        var platformFee = order.Status is OrderStatus.DELIVERED or OrderStatus.COMPLETED
            ? order.TotalAmount * 0.10m : (decimal?)null;
        var sellerAmount = platformFee.HasValue ? order.TotalAmount - platformFee.Value : (decimal?)null;
        var escrowStatus = platformFee.HasValue ? (order.EscrowReleased ? "RELEASED" : "HELD") : null;

        return new OrderResponse(
            order.Id, order.Code,
            order.CustomerName, order.CustomerEmail, order.CustomerPhone,
            order.ShippingAddress, order.ShippingWardCode, order.ShippingDistrictId, order.ShippingProvinceId,
            order.Status, order.TotalAmount, order.PaymentMethod, order.PaymentStatus,
            order.ShipperId, order.Shipper?.DisplayName, order.DeliveredAt, order.Note,
            platformFee, sellerAmount, escrowStatus,
            order.Items.Select(i => new OrderItemResponse(
                i.ProductId, i.Product?.Name, i.Product?.Images.FirstOrDefault()?.ImageUrl,
                i.Quantity, i.UnitPrice, i.LineTotal)),
            order.CreatedAt, order.UpdatedAt);
    }
}

public class AuthService(AppDbContext db, JwtTokenService jwt, EmailService email)
{
    // OTP đăng ký tài khoản mới
    public async Task SendOtp(SendOtpRequest request)
    {
        if (await db.Users.AnyAsync(u => u.Email == request.Email))
            throw new InvalidOperationException("Email already exists");

        var otp = await db.Otps.SingleOrDefaultAsync(o => o.Email == request.Email && o.Purpose == "REGISTER")
                  ?? new OtpEntity { Email = request.Email, Purpose = "REGISTER" };
        otp.OtpCode = Random.Shared.Next(0, 999999).ToString("D6");
        otp.ExpiresAt = DateTime.UtcNow.AddMinutes(5);
        if (otp.Id == 0) db.Otps.Add(otp);
        await db.SaveChangesAsync();

        await email.SendAsync(request.Email, "Mã OTP đăng ký - Twinl",
            $"<div style='font-family:sans-serif'><h2>Twinl | Secondhand</h2>" +
            $"<p>Mã OTP xác thực đăng ký của bạn:</p>" +
            $"<h1 style='letter-spacing:8px;color:#0f8a4e'>{otp.OtpCode}</h1>" +
            $"<p>Mã có hiệu lực trong <strong>5 phút</strong>.</p></div>");
    }

    public async Task<AuthResponse> Register(RegisterRequest request)
    {
        if (await db.Users.AnyAsync(u => u.Email == request.Email))
            throw new InvalidOperationException("Email already exists");

        if (!string.IsNullOrWhiteSpace(request.Otp))
        {
            var otp = await db.Otps.SingleOrDefaultAsync(
                o => o.Email == request.Email && o.OtpCode == request.Otp && o.Purpose == "REGISTER");
            if (otp == null || otp.ExpiresAt < DateTime.UtcNow)
                throw new InvalidOperationException("Invalid OTP");
            db.Otps.Remove(otp);
        }

        var role = await db.Roles.SingleAsync(r => r.Name == RoleName.USER);
        var user = new User
        {
            DisplayName = request.DisplayName,
            Email = request.Email,
            Password = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Roles = new List<Role> { role }
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new AuthResponse(jwt.Generate(user), "Bearer", user.ToResponse());
    }

    public async Task<AuthResponse> Login(LoginRequest request)
    {
        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Email == request.Email);
        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.Password))
            throw new UnauthorizedAccessException("Sai email hoac mat khau");
        if (!user.Active)
            throw new UnauthorizedAccessException("Tai khoan bi khoa");
        return new AuthResponse(jwt.Generate(user), "Bearer", user.ToResponse());
    }

    // OTP quên mật khẩu — không tiết lộ email có tồn tại hay không
    public async Task SendForgotPasswordOtp(ForgotPasswordRequest request)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == request.Email);
        if (user == null) return;

        var otp = await db.Otps.SingleOrDefaultAsync(o => o.Email == request.Email && o.Purpose == "FORGOT_PASSWORD")
                  ?? new OtpEntity { Email = request.Email, Purpose = "FORGOT_PASSWORD" };
        otp.OtpCode = Random.Shared.Next(0, 999999).ToString("D6");
        otp.ExpiresAt = DateTime.UtcNow.AddMinutes(5);
        if (otp.Id == 0) db.Otps.Add(otp);
        await db.SaveChangesAsync();

        await email.SendAsync(request.Email, "Đặt lại mật khẩu - Twinl",
            $"<div style='font-family:sans-serif'><h2>Twinl | Secondhand</h2>" +
            $"<p>Mã OTP đặt lại mật khẩu của bạn:</p>" +
            $"<h1 style='letter-spacing:8px;color:#0f8a4e'>{otp.OtpCode}</h1>" +
            $"<p>Mã có hiệu lực trong <strong>5 phút</strong>. Nếu bạn không yêu cầu, hãy bỏ qua email này.</p></div>");
    }

    public async Task ResetPasswordWithOtp(ResetPasswordRequest request)
    {
        var otp = await db.Otps.SingleOrDefaultAsync(
            o => o.Email == request.Email && o.OtpCode == request.Otp && o.Purpose == "FORGOT_PASSWORD");
        if (otp == null || otp.ExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("OTP không hợp lệ hoặc đã hết hạn");

        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == request.Email)
                   ?? throw new InvalidOperationException("Email không tồn tại");
        user.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        db.Otps.Remove(otp);
        await db.SaveChangesAsync();
    }

    // Đăng nhập bằng Google — nhận access_token từ @react-oauth/google (implicit flow)
    public async Task<AuthResponse> GoogleLogin(GoogleLoginRequest request)
    {
        using var http = new HttpClient();
        http.Timeout = TimeSpan.FromSeconds(10);

        // Bước 1: xác thực access_token và lấy email
        HttpResponseMessage res;
        try
        {
            res = await http.GetAsync($"https://oauth2.googleapis.com/tokeninfo?access_token={request.IdToken}");
        }
        catch (Exception ex)
        {
            throw new UnauthorizedAccessException("Không thể kết nối Google: " + ex.Message);
        }

        if (!res.IsSuccessStatusCode)
            throw new UnauthorizedAccessException("Token Google không hợp lệ");

        var tokenInfo = await res.Content.ReadFromJsonAsync<JsonElement>();
        if (!tokenInfo.TryGetProperty("email", out var emailProp))
            throw new UnauthorizedAccessException("Không lấy được email từ Google");

        var googleEmail = emailProp.GetString()!;

        // Bước 2: lấy displayName và avatar từ userinfo endpoint
        string? displayName = null, avatarUrl = null;
        try
        {
            using var userInfoReq = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
            userInfoReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", request.IdToken);
            var userInfoRes = await http.SendAsync(userInfoReq);
            if (userInfoRes.IsSuccessStatusCode)
            {
                var userInfo = await userInfoRes.Content.ReadFromJsonAsync<JsonElement>();
                displayName = userInfo.TryGetProperty("name", out var n) ? n.GetString() : null;
                avatarUrl   = userInfo.TryGetProperty("picture", out var p) ? p.GetString() : null;
            }
        }
        catch { /* best-effort: đăng nhập vẫn thành công dù không lấy được profile */ }

        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Email == googleEmail);
        if (user == null)
        {
            var role = await db.Roles.SingleAsync(r => r.Name == RoleName.USER);
            user = new User
            {
                DisplayName = displayName ?? googleEmail.Split('@')[0],
                Email       = googleEmail,
                Password    = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
                AvatarUrl   = avatarUrl,
                Active      = true,
                Roles       = new List<Role> { role }
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        else if (!user.Active)
        {
            throw new UnauthorizedAccessException("Tài khoản bị khóa");
        }
        else if (avatarUrl != null && user.AvatarUrl == null)
        {
            user.AvatarUrl = avatarUrl;
            await db.SaveChangesAsync();
        }

        return new AuthResponse(jwt.Generate(user), "Bearer", user.ToResponse());
    }
}

public class LookupService(AppDbContext db)
{
    public async Task<List<CategoryResponse>> GetCategories() =>
        await db.Categories.Include(c => c.Children)
            .Where(c => c.ParentId == null)
            .OrderBy(c => c.Id)
            .Select(c => c.ToResponse())
            .ToListAsync();

    public async Task<CategoryResponse> CreateCategory(CategoryRequest request)
    {
        var category = new Category { Name = request.Name, ParentId = request.ParentId };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category.ToResponse();
    }

    public async Task<CategoryResponse> UpdateCategory(long id, CategoryRequest request)
    {
        var category = await db.Categories.FindAsync(id) ?? throw new InvalidOperationException("Category not found");
        category.Name = request.Name;
        category.ParentId = request.ParentId;
        await db.SaveChangesAsync();
        return category.ToResponse();
    }

    public async Task DeleteCategory(long id)
    {
        var category = await db.Categories.FindAsync(id) ?? throw new InvalidOperationException("Category not found");
        db.Categories.Remove(category);
        await db.SaveChangesAsync();
    }

    public async Task<List<ColorResponse>> GetColors() =>
        await db.Colors.OrderBy(c => c.Name).Select(c => new ColorResponse(c.Id, c.Name)).ToListAsync();
}

public class ProductService(AppDbContext db, CurrentUserService currentUser, CloudinaryService fileService)
{
    // Fix: thêm ThenInclude(c => c.Parent) để filter subcategory hoạt động
    private IQueryable<Product> ProductQuery => db.Products
        .Include(p => p.Category).ThenInclude(c => c!.Parent)
        .Include(p => p.Seller)
        .Include(p => p.Images)
        .Include(p => p.Sizes)
        .Include(p => p.Defects)
        .Include(p => p.Colors)
        .AsSplitQuery();

    public async Task<PageResponse<ProductResponse>> GetProducts(Dictionary<string, string?> query)
    {
        var products = ProductQuery.AsQueryable();
        if (query.TryGetValue("search", out var search) && !string.IsNullOrWhiteSpace(search))
        {
            products = products.Where(p =>
                p.Name.Contains(search) || p.Brand.Contains(search) ||
                (p.Description != null && p.Description.Contains(search)));
        }
        if (query.TryGetValue("category", out var category) && !string.IsNullOrWhiteSpace(category))
        {
            var aliases = LocalHelpers.CategoryAliases(category);
            products = products.Where(p =>
                p.Category != null && (
                    aliases.Contains(p.Category.Name) ||
                    (p.Category.Parent != null && aliases.Contains(p.Category.Parent.Name))));
        }
        if (query.TryGetValue("brand", out var brand) && !string.IsNullOrWhiteSpace(brand))
            products = products.Where(p => p.Brand == brand);
        if (query.TryGetValue("gender", out var gender) && !string.IsNullOrWhiteSpace(gender))
            products = products.Where(p => p.Gender == gender);
        if (query.TryGetValue("status", out var status) && !string.IsNullOrWhiteSpace(status) && status != "ALL")
            products = products.Where(p => p.Status == status);
        else if (string.IsNullOrWhiteSpace(status))
            products = products.Where(p => p.Status == null || p.Status == "ACTIVE");
        if (query.TryGetValue("minPrice", out var minPrice) && decimal.TryParse(minPrice, out var min))
            products = products.Where(p => p.Price >= min);
        if (query.TryGetValue("maxPrice", out var maxPrice) && decimal.TryParse(maxPrice, out var max))
            products = products.Where(p => p.Price <= max);
        if (query.TryGetValue("style", out var style) && !string.IsNullOrWhiteSpace(style))
            products = products.Where(p => p.Style == style);
        if (query.TryGetValue("color", out var color) && !string.IsNullOrWhiteSpace(color))
            products = products.Where(p => p.Colors.Any(c => c.Name == color));
        if (query.TryGetValue("size", out var sizeFilter) && !string.IsNullOrWhiteSpace(sizeFilter))
            products = products.Where(p => p.Sizes.Any(s => s.Size == sizeFilter));
        if (query.TryGetValue("defects", out var defects) && !string.IsNullOrWhiteSpace(defects)
            && Enum.TryParse<DefectType>(defects, out var defectEnum))
            products = products.Where(p => p.Defects.Any(d => d.Defect == defectEnum));
        if (query.TryGetValue("minCondition", out var minCond) && int.TryParse(minCond, out var minC))
            products = products.Where(p => p.ConditionPercentage >= minC);
        if (query.TryGetValue("maxCondition", out var maxCond) && int.TryParse(maxCond, out var maxC))
            products = products.Where(p => p.ConditionPercentage <= maxC);
        if (query.TryGetValue("sortBy", out var sortBy) && sortBy == "price_asc")
            products = products.OrderBy(p => p.Price);
        else if (sortBy == "price_desc")
            products = products.OrderByDescending(p => p.Price);
        else
            products = products.OrderByDescending(p => p.CreatedAt);

        var page = query.TryGetValue("page", out var pageRaw) && int.TryParse(pageRaw, out var pg) ? pg : 0;
        var size = query.TryGetValue("sizePage", out var sizeRaw) && int.TryParse(sizeRaw, out var s) ? s : 12;
        var total = await products.LongCountAsync();
        var content = await products.Skip(page * size).Take(size).Select(x => x.ToResponse()).ToListAsync();
        return new PageResponse<ProductResponse>(content, page, size, total, (int)Math.Ceiling(total / (double)size));
    }

    public async Task<ProductResponse> GetById(long id)
    {
        var product = await ProductQuery.SingleOrDefaultAsync(p => p.Id == id)
                      ?? throw new InvalidOperationException("Product not found");
        return product.ToResponse();
    }

    public async Task<ProductResponse> Create(ProductRequest request, bool sellerMode)
    {
        var product = await BuildProduct(request);
        if (sellerMode)
        {
            product.Seller = await currentUser.GetAsync();
            product.Status = "PENDING";
        }
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return (await ProductQuery.SingleAsync(p => p.Id == product.Id)).ToResponse();
    }

    public async Task<ProductResponse> Update(long id, ProductRequest request)
    {
        var product = await ProductQuery.SingleOrDefaultAsync(p => p.Id == id)
                      ?? throw new InvalidOperationException("Product not found");
        product.Name = request.Name;
        product.Description = request.Description;
        product.Price = request.Price;
        product.CategoryId = request.CategoryId;
        product.Brand = request.Brand;
        product.Gender = request.Gender;
        product.Status = request.Status ?? product.Status;
        product.Style = request.Style;
        product.Stock = request.Stock;
        product.ConditionPercentage = request.ConditionPercentage ?? 100;
        product.Length = request.Length;
        product.Shoulder = request.Shoulder;
        product.Chest = request.Chest;
        product.Waist = request.Waist;
        product.UpdatedAt = DateTime.UtcNow;
        ReplaceCollections(product, request);
        await db.SaveChangesAsync();
        return product.ToResponse();
    }

    public async Task<ProductResponse> UpdateStatus(long id, string status)
    {
        var product = await db.Products.FindAsync(id) ?? throw new InvalidOperationException("Product not found");
        product.Status = status.ToUpperInvariant();
        product.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetById(id);
    }

    public async Task Delete(long id)
    {
        var product = await db.Products
            .Include(p => p.Images)
            .Include(p => p.Sizes)
            .Include(p => p.Defects)
            .Include(p => p.Colors)
            .FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new InvalidOperationException("Sản phẩm không tồn tại");

        // Xóa cart items (ProductId NOT NULL, không thể để null)
        var cartItems = await db.CartItems.Where(ci => ci.ProductId == id).ToListAsync();
        db.CartItems.RemoveRange(cartItems);

        // Nullify order items để giữ lịch sử đơn hàng
        var orderItems = await db.OrderItems.Where(oi => oi.ProductId == id).ToListAsync();
        foreach (var oi in orderItems) oi.ProductId = null;

        // Xóa junction table many-to-many Colors
        product.Colors.Clear();

        db.Products.Remove(product);
        await db.SaveChangesAsync();
    }

    public async Task<PageResponse<ProductResponse>> GetSellerProducts(int page, int sizePage)
    {
        var seller = await currentUser.GetAsync();
        var products = ProductQuery.Where(p => p.SellerId == seller.Id).OrderByDescending(p => p.CreatedAt);
        var total = await products.LongCountAsync();
        var content = await products.Skip(page * sizePage).Take(sizePage).Select(p => p.ToResponse()).ToListAsync();
        return new PageResponse<ProductResponse>(content, page, sizePage, total, (int)Math.Ceiling(total / (double)sizePage));
    }

    // Fix: lưu file thật vào wwwroot/uploads thay vì trả URL giả
    public async Task<List<string>> UploadImages(IFormFileCollection files)
    {
        if (files.Count < 3 || files.Count > 6)
            throw new InvalidOperationException("Please upload 3 to 6 images");
        return await fileService.UploadManyAsync(files);
    }

    private async Task<Product> BuildProduct(ProductRequest request)
    {
        if (request.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == request.CategoryId.Value))
            throw new InvalidOperationException("Category not found");
        var product = new Product
        {
            Name = request.Name,
            Description = request.Description,
            Price = request.Price,
            CategoryId = request.CategoryId,
            Brand = request.Brand,
            Gender = request.Gender,
            Status = request.Status ?? "ACTIVE",
            Style = request.Style,
            Stock = request.Stock,
            ConditionPercentage = request.ConditionPercentage ?? 100,
            Length = request.Length,
            Shoulder = request.Shoulder,
            Chest = request.Chest,
            Waist = request.Waist
        };
        ReplaceCollections(product, request);
        return product;
    }

    private void ReplaceCollections(Product product, ProductRequest request)
    {
        product.Images.Clear();
        foreach (var url in request.ImageUrls ?? [])
            product.Images.Add(new ProductImage { ImageUrl = url });
        product.Sizes.Clear();
        foreach (var size in request.Sizes ?? [])
            product.Sizes.Add(new ProductSize { Size = size });
        product.Defects.Clear();
        foreach (var defect in request.Defects ?? [])
            product.Defects.Add(new ProductDefect { Defect = defect });
        product.Colors.Clear();
        if (request.ColorIds?.Any() == true)
        {
            var colors = db.Colors.Where(c => request.ColorIds.Contains(c.Id)).ToList();
            foreach (var color in colors) product.Colors.Add(color);
        }
    }
}

public class CartService(AppDbContext db, CurrentUserService currentUser)
{
    public async Task<CartResponse> GetCart()
    {
        var user = await currentUser.GetAsync();
        var cart = await GetOrCreateCart(user);
        return ToResponse(cart);
    }

    public async Task<CartResponse> AddItem(AddCartItemRequest request)
    {
        var user = await currentUser.GetAsync();
        var cart = await GetOrCreateCart(user);
        var product = await db.Products.Include(p => p.Images).SingleOrDefaultAsync(p => p.Id == request.ProductId)
                      ?? throw new InvalidOperationException("Product not found");
        if (request.Quantity < 1 || request.Quantity > product.Stock)
            throw new InvalidOperationException("Invalid cart quantity");
        var item = cart.Items.SingleOrDefault(i => i.ProductId == product.Id);
        if (item == null)
        {
            cart.Items.Add(new CartItem
            {
                Product = product, Quantity = request.Quantity,
                UnitPrice = product.Price, LineTotal = product.Price * request.Quantity
            });
        }
        else
        {
            item.Quantity += request.Quantity;
            if (item.Quantity > product.Stock) throw new InvalidOperationException("Quantity exceeds stock");
            item.UnitPrice = product.Price;
            item.LineTotal = product.Price * item.Quantity;
        }
        cart.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ToResponse(cart);
    }

    public async Task<CartResponse> UpdateItem(long itemId, UpdateCartItemRequest request)
    {
        var user = await currentUser.GetAsync();
        var cart = await GetOrCreateCart(user);
        var item = cart.Items.SingleOrDefault(i => i.Id == itemId)
                   ?? throw new InvalidOperationException("Cart item not found");
        if (request.Quantity < 1 || request.Quantity > item.Product.Stock)
            throw new InvalidOperationException("Invalid quantity");
        item.Quantity = request.Quantity;
        item.UnitPrice = item.Product.Price;
        item.LineTotal = item.UnitPrice * item.Quantity;
        await db.SaveChangesAsync();
        return ToResponse(cart);
    }

    public async Task<CartResponse> RemoveItem(long itemId)
    {
        var user = await currentUser.GetAsync();
        var cart = await GetOrCreateCart(user);
        var item = cart.Items.SingleOrDefault(i => i.Id == itemId)
                   ?? throw new InvalidOperationException("Cart item not found");
        cart.Items.Remove(item);
        await db.SaveChangesAsync();
        return ToResponse(cart);
    }

    public async Task<CartResponse> Clear()
    {
        var user = await currentUser.GetAsync();
        var cart = await GetOrCreateCart(user);
        cart.Items.Clear();
        await db.SaveChangesAsync();
        return ToResponse(cart);
    }

    private async Task<Cart> GetOrCreateCart(User user)
    {
        var cart = await db.Carts
            .Include(c => c.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Images)
            .SingleOrDefaultAsync(c => c.UserId == user.Id);
        if (cart != null) return cart;
        cart = new Cart { UserId = user.Id };
        db.Carts.Add(cart);
        await db.SaveChangesAsync();
        return cart;
    }

    private static CartResponse ToResponse(Cart cart)
    {
        var items = cart.Items.Select(i => new CartItemResponse(
            i.Id, i.ProductId, i.Product.Name, i.Product.Images.FirstOrDefault()?.ImageUrl,
            i.Product.Stock, i.Quantity, i.UnitPrice, i.LineTotal)).ToList();
        return new CartResponse(cart.Id, cart.UserId, items,
            items.Sum(i => i.Quantity), items.Sum(i => i.LineTotal),
            cart.CreatedAt, cart.UpdatedAt);
    }
}

public class PaymentService(AppDbContext db, CurrentUserService currentUser, NotificationService notifications)
{
    public async Task<PaymentCreateResponse> CreatePayment(PaymentMethod method)
    {
        var user = await currentUser.GetAsync();
        ValidateProfile(user);
        var cart = await db.Carts
            .Include(c => c.Items).ThenInclude(i => i.Product)
            .SingleOrDefaultAsync(c => c.UserId == user.Id);
        if (cart == null || !cart.Items.Any()) throw new InvalidOperationException("Cart is empty");

        var order = new Order
        {
            Code              = "TWINL" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            CustomerName      = user.DisplayName,
            CustomerEmail     = user.Email,
            CustomerPhone     = user.Phone,
            ShippingAddress   = user.Address,
            ShippingWardCode  = user.WardCode,
            ShippingDistrictId  = user.DistrictId,
            ShippingProvinceId  = user.ProvinceId,
            UserId            = user.Id,
            Status            = OrderStatus.PENDING,
            PaymentStatus     = PaymentStatus.PENDING,
            PaymentMethod     = method,
            TotalAmount       = cart.Items.Sum(i => i.LineTotal),
        };
        order.PaymentTxnRef = order.Code;
        foreach (var item in cart.Items)
        {
            order.Items.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity  = item.Quantity,
                UnitPrice = item.UnitPrice,
                LineTotal = item.LineTotal
            });
        }
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var url = method == PaymentMethod.VNPAY
            ? $"http://localhost:5173/payment/vnpay-return?orderCode={order.Code}"
            : $"https://qr.sepay.vn/img?bank=MBBank&acc=0325003576&accountName=DUONG+GIA+BAO&amount={(int)order.TotalAmount}&des={order.Code}";
        // SePay: KHÔNG mark paid ngay — chờ webhook từ SePay sau khi user thực sự chuyển khoản
        return new PaymentCreateResponse(order.Id, order.Code, url);
    }

    public async Task<VnpayReturnResponse> MarkPaid(string orderCode, string? transactionNo = null)
    {
        var order = await db.Orders
            .Include(o => o.User).Include(o => o.Items).ThenInclude(i => i.Product)
            .SingleOrDefaultAsync(o => o.Code == orderCode)
            ?? throw new InvalidOperationException("Order not found");
        if (order.PaymentStatus == PaymentStatus.SUCCESS)
            return new VnpayReturnResponse(order.Code, order.PaymentStatus.Value.ToString(), "Already paid");

        order.PaymentStatus        = PaymentStatus.SUCCESS;
        order.Status               = OrderStatus.PENDING;
        order.PaymentPaidAt        = DateTime.UtcNow;
        order.PaymentTransactionNo = transactionNo;
        foreach (var item in order.Items)
        {
            if (item.Product != null)
                item.Product.Stock = Math.Max(0, item.Product.Stock - item.Quantity);
        }
        var cart = await db.Carts.Include(c => c.Items).SingleOrDefaultAsync(c => c.UserId == order.UserId);
        cart?.Items.Clear();
        await db.SaveChangesAsync();
        if (order.User != null)
            await notifications.Send(order.User, "Thanh toán thành công",
                $"Đơn hàng {order.Code} đã thanh toán thành công.", "ORDER_STATUS");
        return new VnpayReturnResponse(order.Code, order.PaymentStatus.Value.ToString(), "Thanh toan thanh cong");
    }

    private static void ValidateProfile(User user)
    {
        if (string.IsNullOrWhiteSpace(user.Phone) || string.IsNullOrWhiteSpace(user.Address) ||
            string.IsNullOrWhiteSpace(user.WardCode) || user.DistrictId is null or <= 0 || user.ProvinceId is null or <= 0)
            throw new InvalidOperationException("Missing shipping profile");
    }
}

public class OrderService(AppDbContext db, CurrentUserService currentUser, WalletService wallet, NotificationService notifications)
{
    private IQueryable<Order> OrderQuery => db.Orders
        .Include(o => o.User)
        .Include(o => o.Shipper)
        .Include(o => o.Items).ThenInclude(i => i.Product).ThenInclude(p => p!.Images)
        .AsSplitQuery();

    public async Task<PageResponse<OrderResponse>> GetMyOrders(int page, int sizePage, string? status)
    {
        var user = await currentUser.GetAsync();
        var query = OrderQuery.Where(o => o.UserId == user.Id);
        if (!string.IsNullOrWhiteSpace(status) && status != "ALL")
        {
            if (Enum.TryParse<OrderStatus>(status, true, out var parsed))
                query = query.Where(o => o.Status == parsed);
        }
        return await ToPage(query.OrderByDescending(o => o.CreatedAt), page, sizePage);
    }

    public async Task<OrderResponse> GetMyOrderByCode(string code)
    {
        var user = await currentUser.GetAsync();
        var order = await OrderQuery.SingleOrDefaultAsync(o => o.Code == code && o.UserId == user.Id)
                    ?? throw new InvalidOperationException("Order not found");
        return order.ToResponse();
    }

    public async Task<PageResponse<OrderResponse>> GetAll(int page, int sizePage) =>
        await ToPage(OrderQuery.OrderByDescending(o => o.CreatedAt), page, sizePage);

    public async Task<PageResponse<OrderResponse>> GetSellerOrders(int page, int sizePage)
    {
        var seller = await currentUser.GetAsync();
        var query = OrderQuery
            .Where(o => o.Items.Any(i => i.Product != null && i.Product.SellerId == seller.Id))
            .OrderByDescending(o => o.CreatedAt);
        return await ToPage(query, page, sizePage);
    }

    public async Task<PageResponse<OrderResponse>> GetShipperOrders(int page, int sizePage)
    {
        var shipper = await currentUser.GetAsync();
        return await ToPage(
            OrderQuery.Where(o => o.ShipperId == shipper.Id).OrderByDescending(o => o.CreatedAt),
            page, sizePage);
    }

    public async Task<OrderResponse> AssignShipper(long orderId, long shipperId)
    {
        var order = await OrderQuery.SingleOrDefaultAsync(o => o.Id == orderId)
                    ?? throw new InvalidOperationException("Order not found");
        if (order.Status != OrderStatus.PENDING) throw new InvalidOperationException("Only PENDING orders can be assigned");
        if (order.PaymentStatus != PaymentStatus.SUCCESS) throw new InvalidOperationException("Order has not been paid");
        var shipper = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == shipperId)
                      ?? throw new InvalidOperationException("Shipper not found");
        if (!shipper.Roles.Any(r => r.Name == RoleName.SHIPPER)) throw new InvalidOperationException("User is not shipper");
        order.ShipperId = shipper.Id;
        order.Status    = OrderStatus.ASSIGNED;
        order.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (order.User != null)
            await notifications.Send(order.User, "Đơn hàng đang giao",
                $"Đơn {order.Code} đã được gán cho shipper {shipper.DisplayName}.", "ORDER_STATUS");
        return order.ToResponse();
    }

    public async Task<OrderResponse> UpdateByShipper(long orderId, UpdateOrderStatusRequest request)
    {
        var shipper = await currentUser.GetAsync();
        var order   = await OrderQuery.SingleOrDefaultAsync(o => o.Id == orderId)
                      ?? throw new InvalidOperationException("Order not found");
        if (order.ShipperId != shipper.Id) throw new UnauthorizedAccessException("Not assigned to this order");
        if (!ValidTransition(order.Status, request.Status)) throw new InvalidOperationException("Invalid shipper status transition");
        order.Status    = request.Status;
        order.Note      = request.Note ?? order.Note;
        order.UpdatedAt = DateTime.UtcNow;
        if (request.Status == OrderStatus.DELIVERED)
        {
            order.DeliveredAt = DateTime.UtcNow;
            await wallet.HoldEscrow(order);
        }
        await db.SaveChangesAsync();
        if (order.User != null)
            await notifications.Send(order.User, "Cập nhật đơn hàng",
                $"Đơn {order.Code} chuyển sang {order.Status}.", "ORDER_STATUS");
        return order.ToResponse();
    }

    public async Task<OrderResponse> ConfirmReceipt(long orderId)
    {
        var user  = await currentUser.GetAsync();
        var order = await OrderQuery.SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == user.Id)
                    ?? throw new InvalidOperationException("Order not found");
        if (order.Status != OrderStatus.DELIVERED) throw new InvalidOperationException("Order is not delivered");
        order.Status = OrderStatus.COMPLETED;
        await wallet.ReleaseEscrow(order);
        order.EscrowReleased = true;
        await db.SaveChangesAsync();
        return order.ToResponse();
    }

    public async Task<OrderResponse> ReportMissing(long orderId, string? reason)
    {
        var user  = await currentUser.GetAsync();
        var order = await OrderQuery.SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == user.Id)
                    ?? throw new InvalidOperationException("Order not found");
        if (order.Status != OrderStatus.DELIVERED) throw new InvalidOperationException("Order is not delivered");
        order.Status = OrderStatus.DISPUTED;
        order.Note   = "Khách báo chưa nhận hàng. Lý do: " + (reason ?? "Không có");
        await db.SaveChangesAsync();
        return order.ToResponse();
    }

    private static bool ValidTransition(OrderStatus current, OrderStatus next) =>
        current == OrderStatus.ASSIGNED   && next == OrderStatus.PICKED_UP ||
        current == OrderStatus.PICKED_UP  && next == OrderStatus.DELIVERED;

    private static async Task<PageResponse<OrderResponse>> ToPage(IQueryable<Order> query, int page, int sizePage)
    {
        var total   = await query.LongCountAsync();
        var content = await query.Skip(page * sizePage).Take(sizePage).Select(o => o.ToResponse()).ToListAsync();
        return new PageResponse<OrderResponse>(content, page, sizePage, total, (int)Math.Ceiling(total / (double)sizePage));
    }
}

public class WalletService(AppDbContext db, CurrentUserService currentUser)
{
    public async Task HoldEscrow(Order order)
    {
        foreach (var item in order.Items)
        {
            if (item.Product?.SellerId == null) continue;
            var w = await GetOrCreateWallet(item.Product.SellerId.Value);
            var sellerAmount = item.LineTotal * 0.90m;
            w.EscrowBalance += sellerAmount;
            w.Transactions.Add(new WalletTransaction
            {
                Amount = sellerAmount, Type = "ESCROW_HOLD", Status = "SUCCESS",
                Description = "Tạm giữ tiền cho đơn " + order.Code, Order = order
            });
        }
    }

    public async Task ReleaseEscrow(Order order)
    {
        foreach (var item in order.Items)
        {
            if (item.Product?.SellerId == null) continue;
            var w = await GetOrCreateWallet(item.Product.SellerId.Value);
            var sellerAmount = item.LineTotal * 0.90m;
            if (w.EscrowBalance >= sellerAmount) w.EscrowBalance -= sellerAmount;
            w.Balance += sellerAmount;
            w.Transactions.Add(new WalletTransaction
            {
                Amount = sellerAmount, Type = "ESCROW_RELEASE", Status = "SUCCESS",
                Description = "Nhận tiền từ đơn " + order.Code, Order = order
            });
        }
    }

    public async Task<WalletResponse> GetMyWallet()
    {
        var user = await currentUser.GetAsync();
        var w    = await GetOrCreateWallet(user.Id);
        await db.Entry(w).Collection(x => x.Transactions).Query()
            .Include(t => t.Order).LoadAsync();
        return new WalletResponse(
            w.Balance, w.EscrowBalance, w.TotalCommission,
            w.BankName, w.BankAccountNumber, w.BankAccountName,
            w.Transactions.OrderByDescending(t => t.CreatedAt).Select(t =>
                new WalletTransactionResponse(t.Id, t.Amount, t.Type, t.Status, t.Description, t.Order?.Code, t.CreatedAt)));
    }

    public async Task UpdateBank(BankUpdateRequest request)
    {
        var user = await currentUser.GetAsync();
        var w    = await GetOrCreateWallet(user.Id);
        w.BankName = request.BankName;
        w.BankAccountNumber = request.BankAccountNumber;
        w.BankAccountName   = request.BankAccountName;
        await db.SaveChangesAsync();
    }

    public async Task<SellerStatisticsResponse> GetSellerStatistics()
    {
        var user = await currentUser.GetAsync();
        var w    = await GetOrCreateWallet(user.Id);
        var products = await db.Products.LongCountAsync(p => p.SellerId == user.Id);
        var orders   = await db.Orders.LongCountAsync(o => o.Items.Any(i => i.Product != null && i.Product.SellerId == user.Id));
        return new SellerStatisticsResponse(products, orders, w.Balance + w.EscrowBalance, w.EscrowBalance);
    }

    private async Task<Wallet> GetOrCreateWallet(long userId)
    {
        var w = await db.Wallets.SingleOrDefaultAsync(x => x.UserId == userId);
        if (w != null) return w;
        w = new Wallet { UserId = userId };
        db.Wallets.Add(w);
        await db.SaveChangesAsync();
        return w;
    }
}

public class NotificationService(AppDbContext db)
{
    // userId → danh sách channel SSE đang mở (null = heartbeat signal)
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<long, List<System.Threading.Channels.Channel<string?>>>
        Clients = new();

    public async Task Send(User user, string title, string message, string type)
    {
        var entity = new Notification
        {
            UserId = user.Id, Title = title, Message = message, Type = type
        };
        db.Notifications.Add(entity);
        await db.SaveChangesAsync();

        // Push real-time qua SSE nếu user đang kết nối
        if (Clients.TryGetValue(user.Id, out var channels))
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                id          = entity.Id,
                title       = entity.Title,
                message     = entity.Message,
                type        = entity.Type,
                isRead      = entity.IsRead,
                createdAt   = entity.CreatedAt
            }, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });

            lock (channels)
            {
                foreach (var ch in channels)
                    ch.Writer.TryWrite(json);
            }
        }
    }

    // Đăng ký channel SSE cho user, trả về channel để controller đọc
    public System.Threading.Channels.Channel<string?> Subscribe(long userId)
    {
        var channel = System.Threading.Channels.Channel.CreateUnbounded<string?>();
        Clients.AddOrUpdate(userId,
            _ => [channel],
            (_, list) => { lock (list) { list.Add(channel); } return list; });
        return channel;
    }

    // Huỷ đăng ký khi client ngắt kết nối
    public void Unsubscribe(long userId, System.Threading.Channels.Channel<string?> channel)
    {
        if (Clients.TryGetValue(userId, out var list))
            lock (list) { list.Remove(channel); }
    }

    public async Task<List<NotificationResponse>> Get(User user) =>
        await db.Notifications.Where(n => n.UserId == user.Id)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationResponse(n.Id, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .ToListAsync();

    public async Task<long> Unread(User user) =>
        await db.Notifications.LongCountAsync(n => n.UserId == user.Id && !n.IsRead);

    public async Task MarkRead(User user, long id)
    {
        var item = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == user.Id)
                   ?? throw new InvalidOperationException("Notification not found");
        item.IsRead = true;
        await db.SaveChangesAsync();
    }
}

public class UserService(AppDbContext db, CurrentUserService currentUser, CloudinaryService fileService)
{
    public async Task<UserResponse> Me() => (await currentUser.GetAsync()).ToResponse();

    public async Task<UserResponse> UpdateMe(UpdateProfileRequest request)
    {
        var user = await currentUser.GetAsync();
        user.DisplayName = request.DisplayName ?? user.DisplayName;
        user.Phone       = request.Phone;
        user.Address     = request.Address;
        user.WardCode    = request.WardCode;
        user.DistrictId  = request.DistrictId;
        user.ProvinceId  = request.ProvinceId;
        user.Gender      = request.Gender;
        user.DateOfBirth = request.DateOfBirth;
        await db.SaveChangesAsync();
        return user.ToResponse();
    }

    // Fix: nhận và lưu file avatar thật sự
    public async Task<UserResponse> UpdateAvatar(IFormFile file)
    {
        if (file == null || file.Length == 0)
            throw new InvalidOperationException("Không có file được gửi lên");
        var user = await currentUser.GetAsync();
        user.AvatarUrl = await fileService.UploadAsync(file);
        await db.SaveChangesAsync();
        return user.ToResponse();
    }

    public async Task ChangePassword(ChangePasswordRequest request)
    {
        var user = await currentUser.GetAsync();
        var currentPassword = request.CurrentPassword ?? request.OldPassword;
        if (string.IsNullOrWhiteSpace(currentPassword) || !BCrypt.Net.BCrypt.Verify(currentPassword, user.Password))
            throw new InvalidOperationException("Wrong password");
        user.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await db.SaveChangesAsync();
    }

    public async Task<List<UserResponse>> GetAll() =>
        await db.Users.Include(u => u.Roles).OrderBy(u => u.Id).Select(u => u.ToResponse()).ToListAsync();

    public async Task<UserResponse> Create(CreateUserRequest request)
    {
        var roles = await ResolveRoles(request.Roles ?? [request.Role ?? "USER"]);
        var user = new User
        {
            DisplayName = request.DisplayName,
            Email       = request.Email,
            Password    = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Phone       = request.Phone,
            Address     = request.Address,
            Gender      = request.Gender,
            DateOfBirth = request.DateOfBirth,
            Roles       = roles
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.ToResponse();
    }

    public async Task<UserResponse> Update(long id, UpdateUserRequest request)
    {
        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == id)
                   ?? throw new InvalidOperationException("User not found");
        user.DisplayName = request.DisplayName ?? user.DisplayName;
        user.Phone       = request.Phone;
        user.Address     = request.Address;
        user.Gender      = request.Gender;
        user.DateOfBirth = request.DateOfBirth;
        var requestedRoles = request.Roles ?? (request.Role != null ? [request.Role] : null);
        if (requestedRoles != null)
        {
            user.Roles.Clear();
            foreach (var role in await ResolveRoles(requestedRoles)) user.Roles.Add(role);
        }
        await db.SaveChangesAsync();
        return user.ToResponse();
    }

    public async Task<UserResponse> SetStatus(long id, UpdateUserStatusRequest request)
    {
        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == id)
                   ?? throw new InvalidOperationException("User not found");
        user.Active = request.Active;
        await db.SaveChangesAsync();
        return user.ToResponse();
    }

    private async Task<List<Role>> ResolveRoles(IEnumerable<string> names)
    {
        var parsed = names.Select(n => Enum.Parse<RoleName>(n, true)).ToList();
        return await db.Roles.Where(r => parsed.Contains(r.Name)).ToListAsync();
    }
}

static partial class LocalHelpers
{
    public static string[] CategoryAliases(string category) => category.Trim().ToLowerInvariant() switch
    {
        "nữ" or "nu" => ["Nữ", "Nu"],
        "thể thao" or "the thao" => ["Thể thao", "The thao"],
        "nam" => ["Nam"],
        _ => [category]
    };
}
