using System.Text.Json.Serialization;

namespace OphelionModpackManager;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModHashAlgorithm
{
	sha1,
	sha512
}

public class Mod(string id, string version, string hash, string? filename = null, bool? shouldNotExist = false)
{
	public string Id { get; } = id;
	public string Version { get; } = version;
	public string Hash { get; } = hash;
	public string? Filename { get; } = filename;
	public bool? ShouldNotExist { get; } = shouldNotExist;
}

public class ModsManifest(string manifestVersion, string mcVersion, ModHashAlgorithm hashAlgorithm, List<Mod> mods)
{
	public string ManifestVersion { get; } = manifestVersion;
	public string McVersion { get; } = mcVersion;
	public ModHashAlgorithm HashAlgorithm { get; } = hashAlgorithm;
	public List<Mod> Mods { get; } = mods;
}