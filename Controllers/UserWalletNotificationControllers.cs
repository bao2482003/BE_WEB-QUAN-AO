using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UserController(UserService service) : ControllerBase
{
    [HttpGet("me")]
    public async Task<UserResponse> Me() => await service.Me();

    [HttpPut("me")]
    public async Task<UserResponse> UpdateMe([FromBody] UpdateProfileRequest request) =>
        await service.UpdateMe(request);

    // Fix: nhận IFormFile thật sự thay vì bỏ qua
    [HttpPost("me/avatar")]
    public async Task<UserResponse> Avatar([FromForm] IFormFile file) =>
        await service.UpdateAvatar(file);

    [HttpPut("me/password")]
    public async Task<IActionResult> Password([FromBody] ChangePasswordRequest request)
    {
        await service.ChangePassword(request);
        return Ok();
    }

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpGet]
    public async Task<List<UserResponse>> All() => await service.GetAll();

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPost]
    public async Task<UserResponse> Create([FromBody] CreateUserRequest request) =>
        await service.Create(request);

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPut("{id:long}")]
    public async Task<UserResponse> Update(long id, [FromBody] UpdateUserRequest request) =>
        await service.Update(id, request);

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPatch("{id:long}/status")]
    public async Task<UserResponse> Status(long id, [FromBody] UpdateUserStatusRequest request) =>
        await service.SetStatus(id, request);
}

[ApiController]
[Route("api/v1/wallet")]
[Authorize]
public class WalletController(WalletService service) : ControllerBase
{
    [HttpGet("me")]
    public async Task<WalletResponse> Me() => await service.GetMyWallet();

    [HttpPut("bank")]
    public async Task<IActionResult> Bank([FromBody] BankUpdateRequest request)
    {
        await service.UpdateBank(request);
        return Ok();
    }
}

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public class NotificationController(NotificationService service, CurrentUserService currentUser, IConfiguration config) : ControllerBase
{
    [HttpGet]
    public async Task<List<NotificationResponse>> Get() =>
        await service.Get(await currentUser.GetAsync());

    [HttpGet("unread-count")]
    public async Task<long> Unread() =>
        await service.Unread(await currentUser.GetAsync());

    [HttpPut("{id:long}/read")]
    public async Task<IActionResult> Read(long id)
    {
        await service.MarkRead(await currentUser.GetAsync(), id);
        return Ok();
    }

    // SSE endpoint — FE dùng EventSource không gửi được Authorization header nên truyền token qua query
    [HttpGet("stream")]
    [AllowAnonymous]
    public async Task Stream([FromQuery] string token, CancellationToken ct)
    {
        // Validate JWT thủ công vì endpoint AllowAnonymous
        var secret = config["Jwt:Secret"]!;
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        Microsoft.IdentityModel.Tokens.SecurityToken? validated;
        System.Security.Claims.ClaimsPrincipal? principal;
        try
        {
            principal = handler.ValidateToken(token, new Microsoft.IdentityModel.Tokens.TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(secret)),
                ValidateIssuer = false,
                ValidateAudience = false,
                ClockSkew = TimeSpan.Zero
            }, out validated);
        }
        catch
        {
            Response.StatusCode = 401;
            return;
        }

        var userIdStr = principal.FindFirst("userId")?.Value;
        if (!long.TryParse(userIdStr, out var userId))
        {
            Response.StatusCode = 401;
            return;
        }

        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("X-Accel-Buffering", "no");

        var channel = service.Subscribe(userId);
        try
        {
            // Gửi heartbeat mỗi 20s để giữ kết nối
            using var heartbeatTimer = new PeriodicTimer(TimeSpan.FromSeconds(20));
            var heartbeatTask = Task.Run(async () =>
            {
                try
                {
                    while (await heartbeatTimer.WaitForNextTickAsync(ct))
                        await channel.Writer.WriteAsync(null, ct);
                }
                catch { /* client đã ngắt */ }
            }, ct);

            await foreach (var json in channel.Reader.ReadAllAsync(ct))
            {
                if (ct.IsCancellationRequested) break;
                string line;
                if (json == null)
                    line = ": heartbeat\n\n"; // comment SSE — giữ kết nối
                else
                    line = $"event: notification\ndata: {json}\n\n";

                await Response.WriteAsync(line, ct);
                await Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException) { /* client ngắt kết nối — bình thường */ }
        finally
        {
            service.Unsubscribe(userId, channel);
        }
    }
}

[ApiController]
[Route("api/contact")]
public class ContactController(AppDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<ContactResponse> Create([FromBody] ContactRequest request)
    {
        // Fix: lưu Phone vào entity
        var entity = new ContactMessage
        {
            Name    = request.Name,
            Email   = request.Email,
            Phone   = request.Phone,
            Subject = request.Subject,
            Message = request.Message
        };
        db.ContactMessages.Add(entity);
        await db.SaveChangesAsync();
        return new ContactResponse(entity.Id, entity.Name, entity.Email, entity.Phone, entity.Subject, entity.Message, entity.CreatedAt);
    }
}
