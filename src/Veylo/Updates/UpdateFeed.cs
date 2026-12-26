using System.Buffers;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Veylo.Updates;

public enum UpdateProblem
{
    /// <summary>GitHub could not be reached, or did not answer as it should.</summary>
    NoConnection,

    /// <summary>There is no release this user can see.</summary>
    NoRelease,

    /// <summary>The release has no program for this computer, or the download is not what the release names.</summary>
    BadDownload,

    /// <summary>The program's folder does not let its file be replaced.</summary>
    NotReplaced,
}

public sealed class UpdateException(UpdateProblem problem) : Exception(problem.ToString())
{
    public UpdateProblem Problem => problem;
}

/// <summary>A newer version, and the one file it consists of.</summary>
public sealed record UpdateRelease(AppVersion Version, Uri Program, int Size, string Sha256);

/// <summary>
/// The releases of Veylo on GitHub. A request names the app and nothing else: no account, no identifier, not even the
/// version that runs.
/// </summary>
public sealed class UpdateFeed(HttpMessageHandler handler)
{
    public static readonly Uri Latest = new("https://api.github.com/repos/FablePeak/Veylo/releases/latest");

    /// <summary>Where a person finds the same files.</summary>
    public static readonly Uri Page = new("https://github.com/FablePeak/Veylo/releases");

    /// <summary>A program is only taken from here, whatever the answer says.</summary>
    const string Downloads = "https://github.com/FablePeak/Veylo/releases/download/";

    const int LargestAnswer = 4 * 1024 * 1024;
    const int LargestProgram = 300 * 1024 * 1024;

    static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);

    /// <returns>The latest release, or null when it is not newer than <paramref name="current"/>.</returns>
    /// <exception cref="UpdateException">There was no usable answer.</exception>
    public async Task<UpdateRelease?> CheckAsync(AppVersion current)
    {
        try
        {
            using var http = new HttpClient(handler, disposeHandler: false)
            {
                Timeout = Silence,
                MaxResponseContentBufferSize = LargestAnswer,
            };
            using var request = Request(Latest);
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotFound) throw new UpdateException(UpdateProblem.NoRelease);
            if (!response.IsSuccessStatusCode) throw new UpdateException(UpdateProblem.NoConnection);
            return Read(await response.Content.ReadAsByteArrayAsync(), current);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new UpdateException(UpdateProblem.NoConnection);
        }
    }

    static UpdateRelease? Read(byte[] answer, AppVersion current)
    {
        try
        {
            using var document = JsonDocument.Parse(answer);
            var release = document.RootElement;
            if (AppVersion.Parse(release.GetProperty("tag_name").GetString()) is not { } version)
            {
                throw new UpdateException(UpdateProblem.NoConnection);
            }

            if (version.CompareTo(current) <= 0) return null;

            const string Digest = "sha256:";
            foreach (var file in release.GetProperty("assets").EnumerateArray())
            {
                if (file.GetProperty("name").GetString() != $"Veylo-{version}-win-x64.exe") continue;
                if (file.GetProperty("browser_download_url").GetString() is { } address
                    && Uri.TryCreate(address, UriKind.Absolute, out var url)
                    && url.AbsoluteUri.StartsWith(Downloads, StringComparison.Ordinal)
                    && file.GetProperty("size").TryGetInt32(out var size) && size is > 0 and <= LargestProgram
                    && file.TryGetProperty("digest", out var digest) && digest.GetString() is { } hash
                    && hash.StartsWith(Digest, StringComparison.Ordinal))
                {
                    return new(version, url, size, hash[Digest.Length..]);
                }
            }

            throw new UpdateException(UpdateProblem.BadDownload);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            // Not an answer of GitHub, such as the sign-in page of a hotel network.
            throw new UpdateException(UpdateProblem.NoConnection);
        }
    }

    /// <summary>Downloads the program into memory and compares it with the SHA-256 that GitHub names for it.</summary>
    /// <param name="progress">Gets the percentage each time it changes.</param>
    /// <exception cref="UpdateException">The download failed, or is another file.</exception>
    public async Task<byte[]> DownloadAsync(UpdateRelease release, Action<int> progress)
    {
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        // The limit is for silence, not for the whole download, which may be slow.
        using var silence = new CancellationTokenSource(Silence);
        var chunk = ArrayPool<byte>.Shared.Rent(256 * 1024);
        try
        {
            using var request = Request(release.Program);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token);
            if (!response.IsSuccessStatusCode) throw new UpdateException(UpdateProblem.NoConnection);

            await using var body = await response.Content.ReadAsStreamAsync(silence.Token);
            var program = new byte[release.Size];
            var (length, percent) = (0, 0);
            while (await body.ReadAsync(chunk, silence.Token) is > 0 and var read)
            {
                if (read > program.Length - length) throw new UpdateException(UpdateProblem.BadDownload);
                chunk.AsSpan(0, read).CopyTo(program.AsSpan(length));
                length += read;
                silence.CancelAfter(Silence);
                var now = (int)(100L * length / program.Length);
                if (now != percent) progress(percent = now);
            }

            if (length != program.Length) throw new UpdateException(UpdateProblem.NoConnection);
            var hash = await Task.Run(() => Convert.ToHexString(SHA256.HashData(program)));
            return string.Equals(hash, release.Sha256, StringComparison.OrdinalIgnoreCase)
                ? program
                : throw new UpdateException(UpdateProblem.BadDownload);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new UpdateException(UpdateProblem.NoConnection);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    static HttpRequestMessage Request(Uri address)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        // GitHub refuses a request without a name.
        request.Headers.TryAddWithoutValidation("User-Agent", "Veylo");
        return request;
    }
}
