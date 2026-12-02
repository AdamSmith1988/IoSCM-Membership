namespace Ioscm.Core.Entities;

public class Order
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string? StripeSessionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? MembershipProcessedAt { get; set; }
    public List<OrderItem> Items { get; set; } = new();
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
}