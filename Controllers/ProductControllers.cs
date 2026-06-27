using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/products")]
public class ProductController(ProductService service) : ControllerBase
{
    [HttpGet]
    public async Task<PageResponse<ProductResponse>> Get()
    {
        var query = Request.Query.ToDictionary(k => k.Key, v => (string?)v.Value.ToString());
        return await service.GetProducts(query);
    }

    [HttpGet("{id:long}")]
    public async Task<ProductResponse> GetById(long id) => await service.GetById(id);

    [Authorize]
    [HttpPost]
    public async Task<ProductResponse> Create([FromBody] ProductRequest request) => await service.Create(request, false);

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPut("{id:long}")]
    public async Task<ProductResponse> Update(long id, [FromBody] ProductRequest request) => await service.Update(id, request);

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpPatch("{id:long}/status")]
    public async Task<ProductResponse> Status(long id, [FromQuery] string status) => await service.UpdateStatus(id, status);

    [Authorize(Roles = "ADMIN,STAFF")]
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id) { await service.Delete(id); return NoContent(); }

    [Authorize]
    [HttpPost("images")]
    public async Task<List<string>> Images([FromForm] IFormFileCollection files) => await service.UploadImages(files);
}

[ApiController]
[Route("api/v1/seller")]
[Authorize]
public class SellerProductController(ProductService products, OrderService orders, WalletService wallet) : ControllerBase
{
    [HttpGet("products")]
    public async Task<PageResponse<ProductResponse>> Products([FromQuery] int page = 0, [FromQuery] int sizePage = 10) =>
        await products.GetSellerProducts(page, sizePage);

    [HttpPost("products")]
    public async Task<ProductResponse> Create([FromBody] ProductRequest request) => await products.Create(request, true);

    [HttpGet("orders")]
    public async Task<PageResponse<OrderResponse>> Orders([FromQuery] int page = 0, [FromQuery] int sizePage = 10) =>
        await orders.GetSellerOrders(page, sizePage);

    [HttpGet("statistics")]
    public async Task<SellerStatisticsResponse> Statistics() => await wallet.GetSellerStatistics();
}
