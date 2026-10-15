using Microsoft.EntityFrameworkCore;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class ProductService
{
    private readonly TinyVoltContext _db;

    public ProductService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task<List<ProductDto>> GetAllAsync()
    {
        return await _db.Products
            .AsNoTracking()
            .OrderBy(p => p.ProductID)
            .Select(p => new ProductDto
            {
                ProductID = p.ProductID,
                Name = p.Name,
                Description = p.Description,
                Variants = p.Variants
                    .OrderBy(v => v.VariantID)
                    .Select(v => new VariantDto
                    {
                        VariantID = v.VariantID,
                        Color = v.Color,
                        Capacity = v.Capacity,
                        PriceUSD = v.PriceUSD,
                        PriceGBP = v.PriceGBP,
                        Stock = v.Stock
                    })
                    .ToList()
            })
            .ToListAsync();
    }
}
