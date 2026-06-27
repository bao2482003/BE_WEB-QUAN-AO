namespace BACKEND;

public record PageResponse<T>(IEnumerable<T> Content, int Number, int Size, long TotalElements, int TotalPages);

public record LoginRequest(string Email, string Password);
public record RegisterRequest(string DisplayName, string Email, string Password, string? Otp);
public record SendOtpRequest(string Email);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Otp, string NewPassword);
public record GoogleLoginRequest(string IdToken);

public record AuthResponse(string AccessToken, string TokenType, UserResponse User);

public record UserResponse(
    long Id,
    string DisplayName,
    string Email,
    string? AvatarUrl,
    string? Phone,
    string? Address,
    string? WardCode,
    int? DistrictId,
    int? ProvinceId,
    string? Gender,
    DateOnly? DateOfBirth,
    bool Active,
    IEnumerable<string> Roles);

public record UpdateProfileRequest(
    string? DisplayName,
    string? Phone,
    string? Address,
    string? WardCode,
    int? DistrictId,
    int? ProvinceId,
    string? Gender,
    DateOnly? DateOfBirth);

public record ChangePasswordRequest(string? CurrentPassword, string? OldPassword, string NewPassword);
public record CreateUserRequest(string DisplayName, string Email, string Password, string? Role, IEnumerable<string>? Roles, string? Phone, string? Address, string? Gender, DateOnly? DateOfBirth);
public record UpdateUserRequest(string? DisplayName, string? Role, string? Phone, string? Address, string? Gender, DateOnly? DateOfBirth, IEnumerable<string>? Roles);
public record UpdateUserStatusRequest(bool Active);

public record CategoryRequest(string Name, long? ParentId);
public record CategoryResponse(long Id, string Name, long? ParentId, IEnumerable<CategoryResponse> Children);
public record ColorResponse(long Id, string Name);

public class ProductRequest
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public long? CategoryId { get; set; }
    public string Brand { get; set; } = "";
    public string? Gender { get; set; }
    public List<string>? ImageUrls { get; set; }
    public string? Status { get; set; }
    public string? Style { get; set; }
    public int Stock { get; set; }
    public HashSet<string>? Sizes { get; set; }
    public HashSet<long>? ColorIds { get; set; }
    public int? ConditionPercentage { get; set; }
    public float? Length { get; set; }
    public float? Shoulder { get; set; }
    public float? Chest { get; set; }
    public float? Waist { get; set; }
    public HashSet<DefectType>? Defects { get; set; }
}

public record ProductResponse(
    long Id,
    long? SellerId,
    string? SellerName,
    string Name,
    string? Description,
    decimal Price,
    long? CategoryId,
    string? Category,
    string Brand,
    string? Gender,
    IEnumerable<string> ImageUrls,
    string? Status,
    string? Style,
    int Stock,
    IEnumerable<string> Sizes,
    IEnumerable<long> ColorIds,
    IEnumerable<string> Colors,
    int? ConditionPercentage,
    float? Length,
    float? Shoulder,
    float? Chest,
    float? Waist,
    IEnumerable<DefectType> Defects,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record AddCartItemRequest(long ProductId, int Quantity);
public record UpdateCartItemRequest(int Quantity);
public record CartItemResponse(long Id, long? ProductId, string? ProductName, string? ImageUrl, int? AvailableStock, int Quantity, decimal UnitPrice, decimal LineTotal);
public record CartResponse(long Id, long UserId, IEnumerable<CartItemResponse> Items, int TotalQuantity, decimal Subtotal, DateTime CreatedAt, DateTime UpdatedAt);

public record OrderItemResponse(long? ProductId, string? ProductName, string? ImageUrl, int Quantity, decimal UnitPrice, decimal LineTotal);
public record OrderResponse(
    long Id,
    string Code,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    string? ShippingAddress,
    string? ShippingWardCode,
    int? ShippingDistrictId,
    int? ShippingProvinceId,
    OrderStatus Status,
    decimal TotalAmount,
    PaymentMethod? PaymentMethod,
    PaymentStatus? PaymentStatus,
    long? ShipperId,
    string? ShipperName,
    DateTime? DeliveredAt,
    string? Note,
    decimal? PlatformFee,
    decimal? SellerAmount,
    string? EscrowStatus,
    IEnumerable<OrderItemResponse> Items,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record AssignShipperRequest(long ShipperId);
public record UpdateOrderStatusRequest(OrderStatus Status, string? Note);

public record PaymentCreateResponse(long OrderId, string OrderCode, string PaymentUrl);
public record VnpayReturnResponse(string OrderCode, string PaymentStatus, string Message);
public record VnpayIpnResponse(string RspCode, string Message);

public record BankUpdateRequest(string BankName, string BankAccountNumber, string BankAccountName);
public record WalletTransactionResponse(long Id, decimal Amount, string Type, string Status, string? Description, string? OrderCode, DateTime CreatedAt);
public record WalletResponse(decimal Balance, decimal EscrowBalance, decimal TotalCommission, string? BankName, string? BankAccountNumber, string? BankAccountName, IEnumerable<WalletTransactionResponse> Transactions);
public record SellerStatisticsResponse(long TotalProducts, long TotalOrders, decimal TotalRevenue, decimal PendingEscrow);

public record NotificationResponse(long Id, string Title, string Message, string Type, bool IsRead, DateTime CreatedAt);
public record ContactRequest(string Name, string Email, string? Phone, string? Subject, string Message);
public record ContactResponse(long Id, string Name, string Email, string? Phone, string? Subject, string Message, DateTime CreatedAt);

public record AiScanResultResponse(string Brand, string Material, string Style, string EstimatedPrice, string? RawData);
public record ScanByUrlsRequest(List<string> ImageUrls);
public record LegitCheckResponse(string? Brand, string RiskLevel, IEnumerable<string>? RedFlags, string Advice, string? RawData);
public record ImageQualityCheckResponse(bool Passed, string Status, IEnumerable<string>? Passed_Checks, IEnumerable<string>? Failed_Checks, string Advice, string? RawData);
public record AiAutoFillResponse(
    string Name,
    string Brand,
    string? Category,
    long? CategoryId,
    string? Style,
    string? Gender,
    string Description,
    string EstimatedPrice,
    string? Material,
    string? Condition,
    int? ConditionPercentage,
    IEnumerable<DefectType>? Defects,
    string? Color,
    IEnumerable<long>? ColorIds,
    IEnumerable<string>? ColorNames,
    string? RawData);
