using System.ComponentModel.DataAnnotations;

namespace TinyVolt.Business.DTOs;

public class CreateReviewRequest
{
    [Required]
    [RegularExpression("main|mini")]
    public string Storefront { get; set; } = "mini";

    [Range(1, 5)]
    public int Stars { get; set; } = 5;

    [Required]
    [StringLength(400, MinimumLength = 8)]
    public string Text { get; set; } = "";
}

public class ReviewDto
{
    public int ReviewId { get; set; }

    public string Name { get; set; } = "";

    public string Letter { get; set; } = "";

    public int Stars { get; set; }

    public string Text { get; set; } = "";

    public bool Mine { get; set; }
}
