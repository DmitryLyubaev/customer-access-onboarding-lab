internal sealed record Organisation(string Key, string Name, string DirectoryToken, string DemoPassword);

internal static class Fixtures
{
    public const string OrganisationClaim = "organisation";
    public const string UserName = "avery@staff.example";

    public static readonly Organisation Morrow =
        new("morrow", "Morrow Dispatch", "morrow-directory-local", "morrow-demo-pass");
    public static readonly Organisation Clover =
        new("clover", "Clover Repairs", "clover-directory-local", "clover-demo-pass");
    public static readonly IReadOnlyList<Organisation> Organisations = [Morrow, Clover];
}
