namespace Ioscm.Core.Entities;

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public Grade Grade { get; set; }
    public bool IsPublished { get; set; }
    public bool IsMembershipProduct { get; set; }
}