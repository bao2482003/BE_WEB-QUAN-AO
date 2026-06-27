using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/admin/orders")]
[Authorize(Roles = "ADMIN")]
public class AdminOrderController(OrderService service, PaymentService payment) : ControllerBase
{
    [HttpGet]
    public async Task<PageResponse<OrderResponse>> Get([FromQuery] int page = 0, [FromQuery] int sizePage = 10) =>
        await service.GetAll(page, sizePage);

    // Dùng khi webhook SePay không đến được (localhost / dev) — Admin xác nhận thủ công
    [HttpPost("{code}/mark-paid")]
    public async Task<IActionResult> MarkPaid(string code)
    {
        await payment.MarkPaid(code);
        return Ok(new { message = "Đã xác nhận thanh toán." });
    }
}

[ApiController]
[Route("api/staff/orders")]
[Authorize(Roles = "ADMIN,STAFF")]
public class StaffOrderController(OrderService service, PaymentService payment) : ControllerBase
{
    [HttpGet]
    public async Task<PageResponse<OrderResponse>> Get([FromQuery] int page = 0, [FromQuery] int sizePage = 10) =>
        await service.GetAll(page, sizePage);

    [HttpPost("{code}/mark-paid")]
    public async Task<IActionResult> MarkPaid(string code)
    {
        await payment.MarkPaid(code);
        return Ok(new { message = "Đã xác nhận thanh toán." });
    }
}

[ApiController]
public class ShipperOrderController(OrderService service) : ControllerBase
{
    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPost("api/v1/orders/{orderId:long}/assign")]
    public async Task<OrderResponse> Assign(long orderId, [FromBody] AssignShipperRequest request) =>
        await service.AssignShipper(orderId, request.ShipperId);

    [Authorize(Roles = "SHIPPER")]
    [HttpGet("api/v1/shipper/orders")]
    public async Task<PageResponse<OrderResponse>> ShipperOrders([FromQuery] int page = 0, [FromQuery] int sizePage = 10) =>
        await service.GetShipperOrders(page, sizePage);

    [Authorize(Roles = "SHIPPER")]
    [HttpPut("api/v1/shipper/orders/{orderId:long}/status")]
    public async Task<OrderResponse> UpdateStatus(long orderId, [FromBody] UpdateOrderStatusRequest request) =>
        await service.UpdateByShipper(orderId, request);
}
