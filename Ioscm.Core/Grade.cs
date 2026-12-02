namespace Ioscm.Core.Entities;

public enum Grade { Member, Associate, Expert, Professional, Fellow, Certified, GlobalMember }

public static class GradeInfo
{
    public static readonly Dictionary<Grade, string> PostNominals = new()
    {
        [Grade.Member] = "MSCM",
        [Grade.Associate] = "ASCM",
        [Grade.Expert] = "ESCM",
        [Grade.Professional] = "PSCM",
        [Grade.Fellow] = "FSCM",
        [Grade.Certified] = "CExASCI",
        [Grade.GlobalMember] = "GSCM",
    };

    public static string Display(Grade g) =>
        g == Grade.GlobalMember ? "Global Member" : g.ToString();
}