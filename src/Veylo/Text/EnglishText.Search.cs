namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string Filters => "Filters";
    public override string ClearFilters => "Clear filters";
    public override string RemoveFilter(string name) => $"Remove filter {name}";
    public override string AddFilter(string name) => $"Add filter {name}";
    public override string AnyType => "Any type";
    public override string HasOneTimeCode => "Has a one-time code";
    public override string HasPasskeyFilter => "Has a passkey";
    public override string WeakOrReused => "Password needing attention";
    public override string AnyFolder => "Any folder";
}
