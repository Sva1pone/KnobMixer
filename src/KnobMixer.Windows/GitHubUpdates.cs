using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace KnobMixer.Windows;

public sealed record GitHubUpdate(Version Version, long Size, string Sha256, bool Portable);

public sealed class GitHubUpdates(HttpClient http)
{
    private const string Repository = "Sva1pone/KnobMixer";
    private const long MaximumInstallerSize = 256 * 1024 * 1024;
    private sealed record Release(string Tag_Name, bool Draft, bool Prerelease, Asset[] Assets);
    private sealed record Asset(string Name, string State, long Size, string? Digest, string Browser_Download_Url);

    private static string FileName(Version version, bool portable)
        => $"KnobMixer-{version.ToString(3)}-{(portable ? "win-x64" : "Setup")}.exe";
    private static Uri DownloadUri(Version version, bool portable)
        => new($"https://github.com/{Repository}/releases/download/v{version.ToString(3)}/{FileName(version, portable)}");

    public async Task<GitHubUpdate?> CheckAsync(Version installedVersion, bool portable, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("KnobMixer/" + installedVersion);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>(cancellationToken: token).ConfigureAwait(false);
        if (release is null || release.Draft || release.Prerelease || string.IsNullOrEmpty(release.Tag_Name)
            || release.Tag_Name[0] != 'v' || !Version.TryParse(release.Tag_Name[1..], out var version)
            || version.Build < 0 || version.Revision >= 0
            || version <= new Version(installedVersion.Major, installedVersion.Minor, Math.Max(0, installedVersion.Build)))
            return null;
        var asset = release.Assets?.FirstOrDefault(item => item.Name == FileName(version, portable) && item.State == "uploaded"
            && item.Browser_Download_Url == DownloadUri(version, portable).AbsoluteUri);
        if (asset is null || asset.Size is <= 0 or > MaximumInstallerSize || asset.Digest is not { Length: 71 } digest
            || !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("GitHub release has no verifiable x64 asset.");
        return new(version, asset.Size, digest[7..], portable);
    }

    public async Task<string> DownloadAsync(GitHubUpdate update, string directory, CancellationToken token)
    {
        if (update.Size is <= 0 or > MaximumInstallerSize) throw new InvalidDataException("Invalid installer size.");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + "-" + FileName(update.Version, update.Portable));
        try
        {
            using var response = await http.GetAsync(DownloadUri(update.Version, update.Portable), HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                var buffer = new byte[65536];
                long size = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    size += count;
                    if (size > update.Size) throw new InvalidDataException("Installer exceeds the release asset size.");
                    hash.AppendData(buffer, 0, count);
                    await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                }
                if (size != update.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Installer failed SHA-256 verification.");
            }
            return path;
        }
        catch
        {
            try { File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
