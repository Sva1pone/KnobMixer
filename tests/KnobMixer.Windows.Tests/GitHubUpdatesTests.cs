using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using KnobMixer.Windows;
using Xunit;

namespace KnobMixer.Windows.Tests;

public sealed class GitHubUpdatesTests
{
    private sealed class ResponseHandler(Func<Uri, HttpContent> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = respond(request.RequestUri!) });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectsCorrectReleaseAssetAndVerifiesDownload(bool portable)
    {
        byte[] payload = [1, 2, 3];
        var filename = portable ? "KnobMixer-0.3.5-win-x64.exe" : "KnobMixer-0.3.5-Setup.exe";
        using var http = new HttpClient(new ResponseHandler(uri => uri.Host == "api.github.com"
            ? Manifest(filename, payload)
            : new ByteArrayContent(payload)));
        var updates = new GitHubUpdates(http);
        var update = await updates.CheckAsync(new Version(0, 3, 4, 0), portable, TestContextToken);
        Assert.NotNull(update);
        Assert.Equal(new Version(0, 3, 5), update.Version);
        Assert.Equal(portable, update.Portable);
        Assert.Null(await updates.CheckAsync(new Version(0, 3, 5, 0), portable, TestContextToken));

        var directory = Directory.CreateTempSubdirectory("KnobMixer.Updates");
        try
        {
            var path = await updates.DownloadAsync(update, directory.FullName, TestContextToken);
            Assert.Equal(payload, await File.ReadAllBytesAsync(path, TestContextToken));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                updates.DownloadAsync(update with { Sha256 = new('0', 64) }, directory.FullName, TestContextToken));
            Assert.Single(directory.GetFiles());
        }
        finally
        {
            foreach (var file in directory.GetFiles()) file.Delete();
            directory.Delete();
        }
    }

    [Fact]
    public async Task RejectsInstallerFromAnUnexpectedRepository()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            Manifest("KnobMixer-0.3.5-Setup.exe", [1, 2, 3], "Someone/Other")));
        var updates = new GitHubUpdates(http);
        await Assert.ThrowsAsync<InvalidDataException>(() => updates.CheckAsync(new Version(0, 3, 4), false, TestContextToken));
    }

    private static CancellationToken TestContextToken => CancellationToken.None;

    private static StringContent Manifest(string filename, byte[] payload, string repository = "Sva1pone/KnobMixer") => new(
        JsonSerializer.Serialize(new
        {
            tag_name = "v0.3.5",
            draft = false,
            prerelease = false,
            assets = new[]
            {
                new
                {
                    name = filename, state = "uploaded", size = payload.Length,
                    digest = "sha256:" + Convert.ToHexString(SHA256.HashData(payload)),
                    browser_download_url = $"https://github.com/{repository}/releases/download/v0.3.5/{filename}"
                }
            }
        }));
}
