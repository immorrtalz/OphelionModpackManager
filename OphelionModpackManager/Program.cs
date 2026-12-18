using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Tomlyn;
using Tomlyn.Model;

namespace OphelionModpackManager;

public static class Program
{
	private static readonly string StaticUrl = "http://static.ophelionmc.immorrtalz.com:38890/";
	private static readonly string StaticHttpUser = "ophelion-modpack-manager";
	private static readonly string StaticHttpPassword = "ophelion-modpack-manager-ub278c!b773!3f77f";

	private static readonly string StaticManifestPath = "modsManifest.json";
	private static readonly string StaticModsDirPath = "mods/";
	private static readonly string ModrinthHashesToVersionsEndpoint = "https://api.modrinth.com/v2/version_files"; // POST

	public static readonly string AuthorGitHub = "https://github.com/immorrtalz";
	public static readonly string GitHubRepoName = "OphelionModpackManager";

	private record VersionFilesRequest(
		[property: JsonPropertyName("hashes")] List<string> Hashes,
		[property: JsonPropertyName("algorithm")] string Algorithm);

	private record ModrinthFile(
		[property: JsonPropertyName("hashes")] Dictionary<string, string> Hashes,
		[property: JsonPropertyName("url")] string Url,
		[property: JsonPropertyName("filename")] string Filename);

	private record ModrinthVersion(
		[property: JsonPropertyName("files")] List<ModrinthFile> Files);

	private class KeyCode(ConsoleKey key, string keyString,  string description, Func<Task> callback)
	{
		public ConsoleKey Key = key;
		public string KeyString = keyString;
		public string Description = description;
		public Func<Task> Callback = callback;
	}

	private static readonly List<KeyCode> KeyCodes = new()
	{
		{ new(ConsoleKey.D1, "1", "Синхронизировать моды", SyncMods) },
		// { new(ConsoleKey.D2, "2", "Составить манифест из присутствующих модов", CreateManifest) },
		{ new(ConsoleKey.D0, "0", "Проверить наличие обновлений программы", AppUpdateHelper.CheckForAppUpdate) },
		{ new(ConsoleKey.Escape, "ESC", "Выход", Exit) }
	};

	private static async Task Exit() => Environment.Exit(0);

	public static async Task Main(string[] args)
	{
		await AppUpdateHelper.OnStartup(args);

		Console.Clear();
		Console.Title = "Ophelion - менеджер модов";
		Logger.Line($"Ophelion - менеджер модов, {GetAppVersion()}\n");
		Logger.Line("P. S. Программа управляет ТОЛЬКО теми модами, которые есть в манифесте, поэтому ваши клиентские моды не будут затронуты.\n\n---\n", ConsoleColor.Gray);

		PrintKeyCodes();

		ConsoleKey pressedKey = Console.ReadKey(intercept: true).Key;

		foreach (KeyCode keyCode in KeyCodes)
		{
			if (pressedKey == keyCode.Key)
			{
				try { await keyCode.Callback.Invoke(); }
				catch (Exception e) { Logger.Error($"Произошла неизвестная ошибка: {e.Message}"); }
				break;
			}
		}

		Logger.Line("\nНажмите любую клавишу для выхода...");
		_ = Console.ReadKey(intercept: true).Key;
	}

	private static async Task SyncMods()
	{
		Logger.Line("Загрузка манифеста...");

		using var modrinthHttpClient = new HttpClient();
		using var ophelionStaticHttpClient = new HttpClient();

		ophelionStaticHttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
			Convert.ToBase64String(Encoding.UTF8.GetBytes($"{StaticHttpUser}:{StaticHttpPassword}")));

		ModsManifest? manifest = null;
		string errorMessage = "";

		try { manifest = await ophelionStaticHttpClient.GetFromJsonAsync<ModsManifest>(StaticUrl + StaticManifestPath); }
		catch (Exception e)
		{
			manifest = null;
			errorMessage = e.Message;
		}

		if (manifest is null)
		{
			Logger.Error("Не удалось загрузить манифест модов" + (errorMessage.Length > 0 ? $": {errorMessage}" : ""));
			return;
		}

		Logger.Line($"Сопоставление локальных файлов модов с манифестом v{manifest.ManifestVersion}...");

		List<Mod> localMods = ScanLocalMods(manifest.HashAlgorithm.ToString());
		List<Mod> missingMods = [];
		bool deletedAnyModFiles = false;

		foreach (Mod manifestMod in manifest.Mods)
		{
			List<Mod> localModEntries = localMods.FindAll(m => m.Id == manifestMod.Id);
			bool validLocalModExists = false;

			while (localModEntries.Count > 0)
			{
				if (manifestMod.ShouldNotExist == true || validLocalModExists || localModEntries[0].Hash != manifestMod.Hash)
				{
					Logger.Line($"Удаление мода `{localModEntries[0].Id}` {localModEntries[0].Version} (" +
						(manifestMod.ShouldNotExist == true ? "удалён из модпака"
							: validLocalModExists ? "дубликат"
							: "несовпадающий хэш - вероятно, мод имеет другую версию")
						+ ")...", ConsoleColor.DarkYellow);

					try { File.Delete(Path.Combine(AppContext.BaseDirectory, localModEntries[0].Filename!)); }
					catch (Exception e) { Logger.Error($"Не удалось удалить файл `{localModEntries[0].Filename}`: {e.Message}\n\nУдалите этот файл самостоятельно"); }

					deletedAnyModFiles = true;
				}
				else
				{
					validLocalModExists = true;
					Logger.Line($"Найден существующий подходящий файл мода `{localModEntries[0].Id}` {localModEntries[0].Version}", ConsoleColor.DarkGreen);
				}

				localModEntries.RemoveAt(0);
			}

			if (!validLocalModExists && manifestMod.ShouldNotExist != true)
				missingMods.Add(manifestMod);
		}

		if (missingMods.Count > 0)
		{
			Logger.Line("\nНедостающие моды:", ConsoleColor.DarkYellow);

			foreach (Mod missingMod in missingMods)
				Logger.Line($"  `{missingMod.Id}` {missingMod.Version}", ConsoleColor.DarkYellow);

			Logger.Line();
		}
		else
		{
			Logger.Line($"\nСинхронизация {(deletedAnyModFiles ? "завершена" : "не требуется")}", ConsoleColor.Green);
			return;
		}

		Logger.Line("Получение информации о недостающих модах с Modrinth...");

		modrinthHttpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"OphelionModpackManager/{GetAppVersion()} ({AuthorGitHub})");
		VersionFilesRequest request = new([..missingMods.Select(m => m.Hash)], manifest.HashAlgorithm.ToString());
		HttpResponseMessage? response = null;

		try { response = await modrinthHttpClient.PostAsJsonAsync(ModrinthHashesToVersionsEndpoint, request); }
		catch (Exception e)
		{
			response = null;
			errorMessage = e.Message;
		}

		if (response is not null && !response.IsSuccessStatusCode)
			errorMessage = $"[{(int)response.StatusCode}] `{response.ReasonPhrase}`";

		if (response is null || !response.IsSuccessStatusCode)
		{
			Logger.Error("Не удалось получить информацию о недостающих модах с Modrinth" + (errorMessage.Length > 0 ? $": {errorMessage}" : ""));
			return;
		}

		await DownloadMods();

		Logger.Line("\nСинхронизация завершена", ConsoleColor.Green);

		async Task DownloadMods()
		{
			Logger.Line("Загрузка модов...\n");

			List<ModrinthFile> modrinthFiles = [..(await response.Content.ReadFromJsonAsync<Dictionary<string, ModrinthVersion>>() ?? [])
				.SelectMany(version => version.Value.Files)];

			foreach (Mod mod in missingMods)
			{
				ModrinthFile? file = modrinthFiles.FirstOrDefault(f => f.Hashes[manifest.HashAlgorithm.ToString()] == mod.Hash);
				byte[] modFileBytes = [];
				string filename = file is null ? mod.Filename! : file.Filename;

				if (file is null)
				{
					Logger.Line($"Мод `{mod.Id}` {mod.Version} не был найден на Modrinth, загрузка с сервера Ophelion...", ConsoleColor.DarkYellow);
					filename = mod.Filename!;
					modFileBytes = await ophelionStaticHttpClient.GetByteArrayAsync(StaticUrl + StaticModsDirPath + mod.Filename);
				}
				else
				{
					Logger.Line($"Загрузка `{mod.Id}` {mod.Version} с Modrinth...");
					filename = file.Filename;
					modFileBytes = await modrinthHttpClient.GetByteArrayAsync(file.Url);
				}

				string hash = Convert.ToHexStringLower(manifest.HashAlgorithm == ModHashAlgorithm.sha1 ? SHA1.HashData(modFileBytes) : SHA512.HashData(modFileBytes));

				if (hash != mod.Hash)
				{
					Logger.Error($"Хэш скачанного `{filename}` не совпал: ожидалось `{mod.Hash}`, получено `{hash}`. Файл пропущен");
					continue;
				}

				await File.WriteAllBytesAsync(Path.Combine(AppContext.BaseDirectory, filename), modFileBytes);
				Logger.Line($"Мод `{mod.Id}` {mod.Version} загружен", ConsoleColor.DarkGreen);
			}
		}
	}

	private static List<Mod> ScanLocalMods(string hashAlgorithm)
	{
		List<string> modFilePaths = [..Directory.EnumerateFiles(AppContext.BaseDirectory, "*.jar", SearchOption.TopDirectoryOnly)];
		List<Mod> localMods = [];

		foreach (string modFilePath in modFilePaths)
		{
			Mod? mod = ParseModFile(modFilePath, hashAlgorithm);
			if (mod is not null) localMods.Add(mod);
		}

		return localMods;
	}

	/* This method was generated with AI */
	private static Mod? ParseModFile(string filePath, string hashAlgorithm)
	{
		try
		{
			using var archive = ZipFile.OpenRead(filePath);

			var tomlEntry = archive.GetEntry("META-INF/neoforge.mods.toml") ?? archive.GetEntry("META-INF/mods.toml");

			if (tomlEntry is null) return null;

			using var tomlReader = new StreamReader(tomlEntry.Open());
			var model = TomlSerializer.Deserialize<TomlTable>(tomlReader.ReadToEnd())!;

			if (model["mods"] is not TomlTableArray { Count: > 0 } modsArray)
				return null;

			var firstMod = modsArray[0]!;
			string modId = (string)firstMod["modId"];
			string version = (string)firstMod["version"];

			if (version.Contains("${file.jarVersion}"))
				version = ReadJarManifestVersion(archive) ?? version;

			return new Mod(modId, version, ComputeHash(filePath, hashAlgorithm), Path.GetFileName(filePath));
		}
		catch { return null; }
	}

	/* This method was generated with AI */
	private static string? ReadJarManifestVersion(ZipArchive archive)
	{
		var entry = archive.GetEntry("META-INF/MANIFEST.MF");
		if (entry is null) return null;

		using var reader = new StreamReader(entry.Open());

		while (reader.ReadLine() is {} line)
		{
			if (line.StartsWith("Implementation-Version:", StringComparison.OrdinalIgnoreCase))
				return line["Implementation-Version:".Length..].Trim();
		}

		return null;
	}

	private static string ComputeHash(string filePath, string algorithm)
	{
		using var stream = File.OpenRead(filePath);
		using HashAlgorithm hasher = algorithm == "sha1" ? SHA1.Create() : SHA512.Create();
		return Convert.ToHexStringLower(hasher.ComputeHash(stream));
	}

	public static string GetAppVersion()
	{
		Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;
		return appVersion is null ? "unknown_version" : $"v{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}.";
	}

	private static void PrintKeyCodes()
	{
		foreach (KeyCode keyCode in KeyCodes)
			Logger.Line($"[{keyCode.KeyString}] - {keyCode.Description}", ConsoleColor.Gray);

		Logger.Line();
	}
}