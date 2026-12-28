using System.Globalization;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>Starts an SSH client in a window of its own. The arguments are passed one by one, never as one command line.</summary>
public interface ISshLauncher
{
    /// <returns>False when there is no SSH client.</returns>
    bool Start(IReadOnlyList<string> arguments);
}

public static class SshCommand
{
    /// <summary>
    /// The arguments for <c>ssh</c> from a saved <c>ssh://</c> address, or null when it holds more than a plain user,
    /// host and port. The address is read again with <see cref="WebAddress.Link"/>, so that nothing else gets through.
    /// </summary>
    public static IReadOnlyList<string>? Arguments(string address)
    {
        if (WebAddress.Link(address) is not { Scheme: "ssh" } link) return null;

        // Uri keeps an IPv6 host in brackets; ssh takes it bare.
        var host = link.DnsSafeHost;
        var user = link.UserInfo;
        List<string> arguments = [];
        if (!link.IsDefaultPort && link.Port > 0)
        {
            arguments.Add("-p");
            arguments.Add(link.Port.ToString(CultureInfo.InvariantCulture));
        }

        arguments.Add("--");
        arguments.Add(user.Length == 0 ? host : $"{user}@{host}");
        return arguments;
    }

    /// <summary>
    /// What <c>cmd.exe</c> gets to run <c>ssh</c> and wait for a key when it could not connect: it ends with 255 then,
    /// and its window would take the reason with it. Null when a part could mean more to <c>cmd.exe</c> than itself.
    /// </summary>
    public static string? KeepingErrors(string program, IReadOnlyList<string> arguments)
    {
        if (program.AsSpan().IndexOfAny('"', '%') >= 0) return null;
        if (!arguments.All(argument => argument.All(c => char.IsAsciiLetterOrDigit(c) || ".-_:@".Contains(c)))) return null;
        return $"/d /s /c \"\"{program}\" {string.Join(' ', arguments)} & if errorlevel 255 pause\"";
    }
}
