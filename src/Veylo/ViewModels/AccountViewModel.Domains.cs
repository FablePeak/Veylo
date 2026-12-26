using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.ViewModels;

public sealed partial class AccountViewModel
{
    DomainRules? _savedRules;

    /// <summary>The rules as edited here; null until read.</summary>
    public DomainRules? Rules { get; private set; }

    public bool RulesChanged => Rules is { } rules && !rules.Equals(_savedRules);

    async Task LoadDomainsAsync()
    {
        Problem = "";
        var rules = await ReadAsync(Session.ReadDomainRulesAsync);
        _savedRules = Rules = rules is null ? null : rules with { Custom = DomainRules.Cleaned(rules.Custom) };
        Touch();
    }

    /// <summary>The sites in a line someone typed, or null when one of them is not a site address.</summary>
    public static IReadOnlyList<string>? Sites(string text)
    {
        var sites = new List<string>();
        foreach (var part in text.Split([' ', ',', ';', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (DomainRules.NormalizedHost(part) is not { } host) return null;
            if (!sites.Contains(host, StringComparer.Ordinal)) sites.Add(host);
        }

        return sites;
    }

    /// <param name="index">The group to replace, or -1 to add one.</param>
    /// <returns>False when the line is not at least two sites.</returns>
    public bool SetGroup(int index, string text)
    {
        if (Rules is not { } rules) return false;
        if (Sites(text) is not { } sites)
        {
            Problem = T.NotASite;
            Touch();
            return false;
        }

        if (sites.Count < 2)
        {
            Problem = T.GroupNeedsTwo;
            Touch();
            return false;
        }

        var custom = rules.Custom.ToList();
        if (index >= 0 && index < custom.Count) custom[index] = sites;
        else custom.Add(sites);
        Rules = rules with { Custom = custom };
        Problem = "";
        Done = "";
        Touch();
        return true;
    }

    public void AskRemoveGroup(int index)
    {
        if (Rules is not { } rules || index < 0 || index >= rules.Custom.Count) return;
        var sites = rules.Custom[index];
        Open(new AccountDialog.Confirm(T.RemoveGroup, T.RemoveGroupMessage(string.Join(", ", sites)), T.Remove, () =>
        {
            Rules = Rules! with { Custom = [.. Rules.Custom.Where(group => !ReferenceEquals(group, sites))] };
            return Task.CompletedTask;
        }) { Deletes = true });
    }

    public void SetBuiltIn(int type, bool on)
    {
        if (Rules is not { } rules) return;
        Rules = rules with
        {
            BuiltIn = [.. rules.BuiltIn.Select(group => group.Type == type ? group with { Excluded = !on } : group)],
        };
        Done = "";
        Touch();
    }

    public void TurnAllOn()
    {
        if (Rules is not { } rules) return;
        Rules = rules with { BuiltIn = [.. rules.BuiltIn.Select(group => group with { Excluded = false })] };
        Done = "";
        Touch();
    }

    public async Task SaveRulesAsync()
    {
        if (Rules is not { } rules || !RulesChanged) return;
        Problem = "";
        var synced = true;
        if (!await RunAsync(async () => synced = await Session.SaveDomainRulesAsync(rules)))
        {
            Problem = Error;
        }
        else if (!IsGone)
        {
            _savedRules = rules;
            Done = synced ? T.RulesSaved : T.RulesSavedNotSynced;
        }

        Touch();
    }
}
