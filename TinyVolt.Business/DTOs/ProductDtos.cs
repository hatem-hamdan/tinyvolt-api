namespace TinyVolt.Business.DTOs;

public class ProductDto
{
    public int ProductID { get; set; }

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public List<VariantDto> Variants { get; set; } = new();
}

public class VariantDto
{
    public int VariantID { get; set; }

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public decimal PriceUSD { get; set; }

    public decimal PriceGBP { get; set; }

    public int Stock { get; set; }
}
