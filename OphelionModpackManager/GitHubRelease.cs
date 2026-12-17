using System.Text.Json.Serialization;

namespace OphelionModpackManager;

public class GitHubRelease(string tagName, bool prerelease, GitHubReleaseAsset[] assets)
{
	[JsonPropertyName("tag_name")]
	public string TagName { get; } = tagName;

	[JsonPropertyName("prerelease")]
	public bool Prerelease { get; } = prerelease;

	[JsonPropertyName("assets")]
	public GitHubReleaseAsset[] Assets { get; } = assets;
}

public class GitHubReleaseAsset(string browserDownloadUrl, string name, int size, string digest)
{
	[JsonPropertyName("browser_download_url")]
	public string BrowserDownloadUrl { get; } = browserDownloadUrl;

	[JsonPropertyName("name")]
	public string Name { get; } = name;

	[JsonPropertyName("size")]
	public int Size { get; } = size;

	[JsonPropertyName("digest")]
	public string Digest { get; } = digest.StartsWith("sha256:") ? digest[7..] : digest;
}