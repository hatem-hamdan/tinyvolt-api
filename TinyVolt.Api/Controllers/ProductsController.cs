using Microsoft.AspNetCore.Mvc;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly ProductService _products;

    public ProductsController(ProductService products)
    {
        _products = products;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        return Ok(await _products.GetAllAsync());
    }
}
