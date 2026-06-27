using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/cart")]
[Authorize]
public class CartController(CartService service) : ControllerBase
{
    [HttpGet]
    public async Task<CartResponse> Get() => await service.GetCart();

    [HttpPost("items")]
    public async Task<CartResponse> Add([FromBody] AddCartItemRequest request) => await service.AddItem(request);

    [HttpPut("items/{itemId:long}")]
    public async Task<CartResponse> Update(long itemId, [FromBody] UpdateCartItemRequest request) => await service.UpdateItem(itemId, request);

    [HttpDelete("items/{itemId:long}")]
    public async Task<CartResponse> Remove(long itemId) => await service.RemoveItem(itemId);

    [HttpDelete]
    public async Task<CartResponse> Clear() => await service.Clear();
}

[ApiController]
[Route("api/payments")]
[Authorize]
public class PaymentController(PaymentService service) : ControllerBase
{
    [HttpPost("vnpay/create")]
    public async Task<PaymentCreateResponse> CreateVnpay() => await service.CreatePayment(PaymentMethod.VNPAY);

    [HttpPost("sepay/create")]
    public async Task<PaymentCreateResponse> CreateSepay() => await service.CreatePayment(PaymentMethod.SEPAY);

    [AllowAnonymous]
    [HttpGet("vnpay/return")]
    public async Task<VnpayReturnResponse> Return([FromQuery] string? vnp_TxnRef, [FromQuery] string? orderCode) =>
        await service.MarkPaid(vnp_TxnRef ?? orderCode ?? "");

    [AllowAnonymous]
    [HttpGet("vnpay/ipn")]
    public async Task<VnpayIpnResponse> Ipn([FromQuery] string? vnp_TxnRef)
    {
        await service.MarkPaid(vnp_TxnRef ?? "");
        return new VnpayIpnResponse("00", "Confirm Success");
    }

    [AllowAnonymous]
    [HttpGet("mock-success")]
    public async Task<VnpayReturnResponse> MockSuccess([FromQuery] string orderCode) => await service.MarkPaid(orderCode);
}

[ApiController]
[Route("api/v1/payment")]
public class SepayWebhookController(PaymentService service) : ControllerBase
{
    [HttpPost("sepay-webhook")]
    public async Task<IActionResult> Webhook([FromBody] Dictionary<string, object> body)
    {
        var content = body.TryGetValue("content", out var c) ? c?.ToString() ?? "" : "";
        var match = System.Text.RegularExpressions.Regex.Match(content, "(TWINL\\d+)");
        if (match.Success) await service.MarkPaid(match.Value, body.TryGetValue("referenceCode", out var r) ? r?.ToString() : null);
        return Ok();
    }
}

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrderController(OrderService service) : ControllerBase
{
    [HttpGet]
    public async Task<PageResponse<OrderResponse>> Get([FromQuery] int page = 0, [FromQuery] int sizePage = 10, [FromQuery] string? status = null) =>
        await service.GetMyOrders(page, sizePage, status);

    [HttpGet("{code}")]
    public async Task<OrderResponse> GetByCode(string code) => await service.GetMyOrderByCode(code);

    [HttpPost("{id:long}/confirm-receipt")]
    public async Task<OrderResponse> Confirm(long id) => await service.ConfirmReceipt(id);

    [HttpPost("{id:long}/report-missing")]
    public async Task<OrderResponse> Report(long id, [FromBody] Dictionary<string, string>? body) =>
        await service.ReportMissing(id, body != null && body.TryGetValue("reason", out var reason) ? reason : null);
}
