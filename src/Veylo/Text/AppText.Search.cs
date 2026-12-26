namespace Veylo.Text;

/// <summary>Texts of the search field and its filters.</summary>
public abstract partial class AppText
{
    public abstract string Filters { get; }
    public abstract string ClearFilters { get; }
    public abstract string RemoveFilter(string name);
    public abstract string AddFilter(string name);
    public abstract string AnyType { get; }
    public abstract string HasOneTimeCode { get; }
    public abstract string HasPasskeyFilter { get; }
    public abstract string WeakOrReused { get; }
    public abstract string AnyFolder { get; }
}
