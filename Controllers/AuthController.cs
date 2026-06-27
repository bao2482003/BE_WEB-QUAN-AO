using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService service) : ControllerBase
{
    [HttpPost("send-otp")]
    public async Task<IActionResult> SendOtp([FromBody] SendOtpRequest request)
    {
        await service.SendOtp(request);
        return Ok();
    }

    [HttpPost("forgot-password/send-otp")]
    public async Task<IActionResult> ForgotPasswordOtp([FromBody] ForgotPasswordRequest request)
    {
        await service.SendForgotPasswordOtp(request);
        return Ok();
    }

    [HttpPost("forgot-password/reset")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        await service.ResetPasswordWithOtp(request);
        return Ok();
    }

    [HttpPost("register")]
    public async Task<AuthResponse> Register([FromBody] RegisterRequest request) =>
        await service.Register(request);

    [HttpPost("login")]
    public async Task<AuthResponse> Login([FromBody] LoginRequest request) =>
        await service.Login(request);

    [HttpPost("google")]
    public async Task<AuthResponse> Google([FromBody] GoogleLoginRequest request) =>
        await service.GoogleLogin(request);

    [Authorize]
    [HttpPost("logout")]
    public IActionResult Logout() => Ok();
}
