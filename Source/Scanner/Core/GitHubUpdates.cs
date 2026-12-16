
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Scanner.Core;

internal sealed record DiskMapRelease(Version Version,string Notes,string FileName,Uri DownloadUri,long Length,byte[] Digest);

internal sealed class GitHubUpdates(HttpClient client,string repository)
{
    internal const long MaxZipBytes=256*1024*1024;
    internal static bool IsRepository(string value) =>
        Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z")
        && !value.EndsWith(".git",StringComparison.OrdinalIgnoreCase);

    internal async Task<DiskMapRelease?> CheckAsync(Version current,CancellationToken cancel, bool installed = false)
    {
        if(!IsRepository(repository))throw new InvalidOperationException("GitHub repository is not configured.");
        using var request=new HttpRequestMessage(HttpMethod.Get,$"https://api.github.com/repos/{repository}/releases/latest");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(1024*1024,cancel);
        await using var stream=await response.Content.ReadAsStreamAsync(cancel);
        var release=await JsonSerializer.DeserializeAsync<ReleaseResponse>(stream,cancellationToken:cancel)
            ?? throw new InvalidDataException("No release metadata was returned.");
        if(release.Draft||release.Prerelease)return null;
        string tag=release.Tag??"";
        if(!Regex.IsMatch(tag,@"\Av[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+\z")
            || !Version.TryParse(tag[1..],out var version))
            throw new InvalidDataException("The release tag must contain four version components.");
        if(version<=current)return null;

        string standardName = $"tka-DiskMap-{tag}-{(installed ? "Setup-x64.exe" : "Portable-x64.zip")}";
        var files = release.Assets ?? [];
        var assets = files.Where(asset => asset.Name == standardName).ToArray();
        if (assets.Length == 0 && !installed)
        {
            var legacy = $@"\Atka-DiskMap-{Regex.Escape(tag)}-[0-9]{{8}}-[0-9]{{4}}-CE(?:S)?T-win-x64\.zip\z";
            assets = files.Where(asset => Regex.IsMatch(asset.Name ?? "", legacy)).ToArray();
        }
        if (assets.Length != 1) throw new InvalidDataException("Expected one Windows x64 release asset.");
        var file=assets[0];
        if(file.Size<=0||file.Size>MaxZipBytes||!Regex.IsMatch(file.Digest??"", @"\Asha256:[0-9a-fA-F]{64}\z")
            || !Uri.TryCreate(file.Url,UriKind.Absolute,out var url) || !IsHttps(url,"github.com")
            || !url.AbsolutePath.Equals($"/{repository}/releases/download/{tag}/{file.Name}",StringComparison.OrdinalIgnoreCase)
            || url.Query.Length!=0 || url.Fragment.Length!=0)
            throw new InvalidDataException("The release file has invalid GitHub metadata.");

        string notes=release.Body??"";
        return new(version,notes.Length<=12000?notes:notes[..12000],file.Name!,url,file.Size,Convert.FromHexString(file.Digest![7..]));
    }

    internal async Task DownloadAsync(DiskMapRelease release,string destination,CancellationToken cancel)
    {
        string target=Path.GetFullPath(destination);
        string temporary=Path.Combine(Path.GetDirectoryName(target)!,$".diskmap-{Guid.NewGuid():N}.part");
        try
        {
            using var response=await GetDownloadAsync(release.DownloadUri,cancel);
            if(response.Content.Headers.ContentLength is long length && length!=release.Length)
                throw new InvalidDataException("Unexpected download length.");
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using(var content=await response.Content.ReadAsStreamAsync(cancel))
            await using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
            {
                var buffer=new byte[65536];
                long total=0;
                int read;
                while((read=await content.ReadAsync(buffer,cancel))!=0)
                {
                    total+=read;
                    if(total>release.Length)throw new InvalidDataException("Unexpected download length.");
                    hash.AppendData(buffer.AsSpan(0,read));
                    await output.WriteAsync(buffer.AsMemory(0,read),cancel);
                }
                if(total!=release.Length||!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(),release.Digest))
                    throw new InvalidDataException("The SHA-256 digest or length differs from the release metadata.");
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(temporary,target,overwrite:false);
        }
        finally
        {
            try{File.Delete(temporary);}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
    }

    private async Task<HttpResponseMessage> GetDownloadAsync(Uri url,CancellationToken cancel)
    {
        for(int hops=0;hops<5;hops++)
        {
            if(!IsHttps(url,"github.com") && !IsHttps(url,"release-assets.githubusercontent.com") &&
                !IsHttps(url,"objects.githubusercontent.com"))
                throw new InvalidDataException("Unexpected GitHub download host.");
            var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,cancel);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                using(response)
                {
                    if(response.Headers.Location is not Uri location)throw new InvalidDataException("Missing download redirect.");
                    url=location.IsAbsoluteUri?location:new Uri(url,location);
                }
                continue;
            }
            if(response.IsSuccessStatusCode)return response;
            using(response) response.EnsureSuccessStatusCode();
        }
        throw new InvalidDataException("Too many download redirects.");
    }

    private static bool IsHttps(Uri uri,string host)=>uri.Scheme==Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.UserInfo.Length==0 && string.Equals(uri.Host,host,StringComparison.OrdinalIgnoreCase);

    private sealed record ReleaseResponse(
        [property:JsonPropertyName("tag_name")] string? Tag,[property:JsonPropertyName("draft")] bool Draft,
        [property:JsonPropertyName("prerelease")] bool Prerelease,[property:JsonPropertyName("body")] string? Body,
        [property:JsonPropertyName("assets")] ReleaseAsset[]? Assets);
    private sealed record ReleaseAsset([property:JsonPropertyName("name")] string? Name,
        [property:JsonPropertyName("browser_download_url")] string? Url,[property:JsonPropertyName("size")] long Size,
        [property:JsonPropertyName("digest")] string? Digest);
}

