namespace Ioscm.Core.Entities;

public class Member
{
    public string UserId { get; set; } = "";   // FK to AspNetUsers.Id
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? MembershipNumber { get; set; }
    public Grade? Grade { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? MembershipStart { get; set; }
    public int? OriginalProductId { get; set; }
    public string? JobTitle { get; set; }
    public string? SalaryBand { get; set; }
    public string? Industry { get; set; }
    public string? Location { get; set; }
    public string? LetterPath { get; set; }
    public string? CertificatePath { get; set; }

    // Define "active" once: a member is active on their expiry date.
    public bool IsActive(DateOnly today) => Expiry is null || Expiry >= today;
}