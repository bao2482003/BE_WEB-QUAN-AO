using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/v1/ai")]
public class AiScannerController(AiScannerService aiScanner) : ControllerBase
{
    [HttpPost("scan")]
    public async Task<AiScanResultResponse> Scan(
        [FromForm] IFormFileCollection files,
        [FromQuery] AiScanType type = AiScanType.INFO_CHECK)
        => await aiScanner.ScanImage(files, type);

    [HttpPost("legit-check")]
    public async Task<LegitCheckResponse> Legit([FromForm] IFormFileCollection files)
        => await aiScanner.CheckLegit(files);

    [HttpPost("image-quality")]
    public async Task<ImageQualityCheckResponse> Quality([FromForm] IFormFile file)
        => await aiScanner.CheckImageQuality(file);

    [HttpPost("autofill")]
    public async Task<AiAutoFillResponse> Autofill([FromForm] IFormFileCollection files)
        => await aiScanner.AutoFillFromImages(files);

    [HttpPost("validate-slot")]
    public async Task<object> ValidateSlot([FromForm] IFormFile file, [FromForm] string slotType)
        => await aiScanner.ValidateImageSlot(file, slotType);

    [HttpPost("classify-side")]
    public async Task<object> ClassifySide([FromForm] IFormFile file)
        => new { result = await aiScanner.ClassifyImageSide(file) };

    [HttpPost("scan-by-urls")]
    public async Task<AiScanResultResponse> ScanByUrls(
        [FromBody] ScanByUrlsRequest request,
        [FromQuery] AiScanType type = AiScanType.INFO_CHECK)
        => await aiScanner.ScanImageByUrls(request.ImageUrls, type);

    [HttpPost("legit-check-by-urls")]
    public async Task<LegitCheckResponse> LegitByUrls([FromBody] ScanByUrlsRequest request)
        => await aiScanner.CheckLegitByUrls(request.ImageUrls);
}

[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Roles = "ADMIN")]
public class AdminDashboardController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public object Get() => new
    {
        totalUsers = db.Users.Count(),
        totalProducts = db.Products.Count(),
        totalOrders = db.Orders.Count(),
        revenue = db.Orders.Where(o => o.PaymentStatus == PaymentStatus.SUCCESS).Sum(o => (decimal?)o.TotalAmount) ?? 0
    };
}

[ApiController]
[Route("api/v1/analytics")]
public class AnalyticsController(AppDbContext db) : ControllerBase
{
    [HttpPost("track")]
    public IActionResult Track() => Ok();

    [Authorize(Roles = "ADMIN")]
    [HttpGet("overview")]
    public object Overview() => new
    {
        totalVisits = 0,
        activeUsers = db.Users.Count(u => u.Active),
        bounceRate = "0%",
        newSignups = db.Users.Count()
    };

    [Authorize(Roles = "ADMIN")]
    [HttpGet("traffic-chart")]
    public object TrafficChart() => new[]
    {
        new { name = "T2", uv = 0 },
        new { name = "T3", uv = 0 },
        new { name = "T4", uv = 0 },
        new { name = "T5", uv = 0 },
        new { name = "T6", uv = 0 }
    };

    [Authorize(Roles = "ADMIN")]
    [HttpGet("top-sources")]
    public object Sources() => new[]
    {
        new { label = "Direct", val = "100%", color = "#22c55e" }
    };

    [Authorize(Roles = "ADMIN")]
    [HttpGet("access-logs")]
    public object Logs() => Array.Empty<object>();
}

[ApiController]
[Route("api/v1/business-analytics")]
[Authorize(Roles = "ADMIN")]
public class BusinessAnalyticsController(AppDbContext db) : ControllerBase
{
    [HttpGet("dashboard")]
    public object Dashboard([FromQuery] string? startDate, [FromQuery] string? endDate)
    {
        DateTime? from = string.IsNullOrWhiteSpace(startDate) ? null : DateTime.SpecifyKind(DateTime.Parse(startDate), DateTimeKind.Utc);
        DateTime? to   = string.IsNullOrWhiteSpace(endDate)   ? null : DateTime.SpecifyKind(DateTime.Parse(endDate), DateTimeKind.Utc).AddDays(1);

        // Materialize toàn bộ orders trong khoảng thời gian — tránh EF translation lỗi với GroupBy/Date
        var ordersQuery = db.Orders
            .Include(o => o.Items).ThenInclude(i => i.Product).ThenInclude(p => p!.Category)
            .Include(o => o.Shipper)
            .AsQueryable();
        if (from.HasValue) ordersQuery = ordersQuery.Where(o => o.CreatedAt >= from.Value);
        if (to.HasValue)   ordersQuery = ordersQuery.Where(o => o.CreatedAt < to.Value);

        var orders = ordersQuery.ToList();
        var paid   = orders.Where(o => o.PaymentStatus == PaymentStatus.SUCCESS).ToList();

        var totalRevenue   = paid.Sum(o => o.TotalAmount);
        var totalOrders    = paid.Count;
        var commission     = totalRevenue * 0.10m;
        var activeProducts = db.Products.Count(p => p.Status == "ACTIVE" || p.Status == null);
        var escrowBalance  = db.Wallets.Sum(w => (decimal?)w.EscrowBalance) ?? 0;
        var newUsers       = db.Users.Count();

        // Sales chart — group theo ngày
        var salesChart = paid
            .GroupBy(o => o.CreatedAt.Date)
            .OrderBy(g => g.Key)
            .Select(g => new { name = g.Key.ToString("dd/MM"), uv = g.Sum(o => o.TotalAmount) })
            .ToList();

        // Top categories
        var catGroups = paid
            .SelectMany(o => o.Items)
            .Where(i => i.Product?.Category?.Name != null)
            .GroupBy(i => i.Product!.Category!.Name)
            .Select(g => new { name = g.Key, orders = g.Count() })
            .OrderByDescending(g => g.orders)
            .Take(5)
            .ToList();
        var maxCat = catGroups.Count > 0 ? catGroups[0].orders : 1;
        var topCategories = catGroups
            .Select(c => new { c.name, c.orders, percent = (int)Math.Round((double)c.orders / maxCat * 100) })
            .ToList();

        var totalAllCount   = orders.Count;
        var completedCount  = orders.Count(o => o.Status == OrderStatus.COMPLETED);

        // Attention orders — pending chưa thanh toán hoặc disputed
        var attentionOrders = orders
            .Where(o => o.Status == OrderStatus.DISPUTED ||
                       (o.Status == OrderStatus.PENDING && o.PaymentStatus == PaymentStatus.SUCCESS))
            .OrderByDescending(o => o.CreatedAt)
            .Take(5)
            .Select(o => new
            {
                code     = o.Code,
                customer = o.CustomerName,
                issue    = o.Status == OrderStatus.DISPUTED ? "Khiếu nại" : "Chờ xử lý",
                shipper  = o.Shipper?.DisplayName ?? "Chưa gán",
                status   = o.Status.ToString()
            })
            .ToList();

        return new
        {
            metrics = new
            {
                totalRevenue,
                revenueTrend    = "—",
                totalOrders,
                ordersTrend     = "—",
                ordersSuccess   = orders.Count(o => o.Status == OrderStatus.COMPLETED),
                ordersShipping  = orders.Count(o => o.Status == OrderStatus.ASSIGNED || o.Status == OrderStatus.PICKED_UP || o.Status == OrderStatus.DELIVERED),
                ordersPending   = orders.Count(o => o.Status == OrderStatus.PENDING),
                ordersCancelled = orders.Count(o => o.Status == OrderStatus.CANCELED),
                newUsers,
                usersTrend      = "—",
                newUsersToday   = 0,
                activeProducts
            },
            finance = new
            {
                escrowBalance,
                platformCommission = commission,
                readyToPay         = escrowBalance
            },
            salesChart,
            topCategories,
            shipping = new
            {
                successRate        = totalAllCount > 0 ? $"{(int)Math.Round((double)completedCount / totalAllCount * 100)}%" : "—",
                avgDeliveryDays    = "1 ngày",
                delayedOrdersCount = 0,
                returnedOrdersCount = orders.Count(o => o.Status == OrderStatus.RETURNED)
            },
            attentionOrders
        };
    }

    [HttpGet("online-users")]
    public object OnlineUsers() => new { onlineUsers = 0 };
}
