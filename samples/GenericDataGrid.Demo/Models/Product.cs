using System.ComponentModel.DataAnnotations;

namespace GenericDataGrid.Demo.Models;

public sealed class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool Active { get; set; }
    public ProductStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum ProductStatus
{
    [Display(Name = "موجود")]
    Available,

    [Display(Name = "ناموجود")]
    OutOfStock,

    [Display(Name = "به‌زودی")]
    ComingSoon
}

public static class ProductStatusExtensions
{
    public static string GetDisplayName(this ProductStatus status)
    {
        var field = typeof(ProductStatus).GetField(status.ToString());
        return field?.GetCustomAttributes(typeof(DisplayAttribute), false)
            .Cast<DisplayAttribute>()
            .FirstOrDefault()?.GetName() ?? status.ToString();
    }
}
