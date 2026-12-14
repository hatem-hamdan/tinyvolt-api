using System.ComponentModel.DataAnnotations;

namespace TinyVolt.Business.DTOs;

public class CartEventRequest
{
    [Range(1, int.MaxValue)]
    public int VariantID { get; set; }

    [Range(1, 99)]
    public int Quantity { get; set; }
}

public class VisitDto
{
    public int VisitID { get; set; }

    public string IpAddress { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    public bool Mine { get; set; }
}

public class CartEventDto
{
    public int CartEventID { get; set; }

    public string? Email { get; set; }

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public int Quantity { get; set; }

    public string? IpAddress { get; set; }

    public DateTime CreatedAt { get; set; }

    public bool Mine { get; set; }
}

public class ActivityDto
{
    public List<VisitDto> Visits { get; set; } = new();

    public List<CartEventDto> CartEvents { get; set; } = new();
}
