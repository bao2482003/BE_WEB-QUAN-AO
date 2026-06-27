using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BACKEND.Controllers;

[ApiController]
[Route("api/categories")]
public class CategoryController(LookupService service) : ControllerBase
{
    [HttpGet]
    public async Task<List<CategoryResponse>> Get() => await service.GetCategories();

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    public async Task<CategoryResponse> Create([FromBody] CategoryRequest request) => await service.CreateCategory(request);

    [Authorize(Roles = "ADMIN")]
    [HttpPut("{id:long}")]
    public async Task<CategoryResponse> Update(long id, [FromBody] CategoryRequest request) => await service.UpdateCategory(id, request);

    [Authorize(Roles = "ADMIN")]
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id) { await service.DeleteCategory(id); return NoContent(); }
}

[ApiController]
[Route("api/colors")]
public class ColorController(LookupService service) : ControllerBase
{
    [HttpGet]
    public async Task<List<ColorResponse>> Get() => await service.GetColors();
}
