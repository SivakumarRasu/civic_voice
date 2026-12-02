namespace CivicVoice.Infrastructure.Identity;

public static class CivicVoiceRoles
{
    public const string Citizen = "Citizen";
    public const string DepartmentOfficer = "DepartmentOfficer";
    public const string Commissioner = "Commissioner";

    public static IReadOnlyList<string> All =>
        [Citizen, DepartmentOfficer, Commissioner];
}
