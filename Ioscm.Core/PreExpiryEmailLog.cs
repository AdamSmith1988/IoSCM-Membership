namespace Ioscm.Core.Entities;

public class PreExpiryEmailLog
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public DateTimeOffset SentAt { get; set; }
}