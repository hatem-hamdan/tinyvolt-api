using System.ComponentModel.DataAnnotations;

namespace TinyVolt.Business.DTOs;

public class TikTokBrowserEvent
{
    [Required]
    [RegularExpression("ViewContent|AddToCart|InitiateCheckout")]
    public string Event { get; set; } = "";

    [Required]
    [StringLength(80, MinimumLength = 8)]
    public string EventId { get; set; } = "";

    [StringLength(300)]
    public string? Url { get; set; }

    [RegularExpression("USD|GBP|SAR")]
    public string? Currency { get; set; }

    [Range(0, 10000)]
    public decimal? Value { get; set; }

    [StringLength(30)]
    public string? Phone { get; set; }

    [StringLength(200)]
    public string? Ttclid { get; set; }

    [StringLength(200)]
    public string? Ttp { get; set; }

    [MaxLength(8)]
    public List<TikTokContent> Contents { get; set; } = new();
}

public class TikTokContent
{
    [Required]
    [StringLength(80, MinimumLength = 1)]
    public string Id { get; set; } = "";

    [Required]
    [StringLength(120, MinimumLength = 1)]
    public string Name { get; set; } = "";

    [Range(1, 10)]
    public int Quantity { get; set; }

    [Range(0, 10000)]
    public decimal Price { get; set; }
}
