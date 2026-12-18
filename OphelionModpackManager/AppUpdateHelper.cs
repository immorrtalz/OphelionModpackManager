using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace OphelionModpackManager;

/* Some contents of this class were generated with AI */
public class AppUpdateHelper
{
	private const string ApplyUpdateArg = "--apply-update";

	public static async Task OnStartup(string[] args)
	{
		if (args.Length == 3 && args[0] == ApplyUpdateArg)
			ApplyUpdate(args[1], args[2]);
	}

	public static async Task CheckForAppUpdate()
	{
		Logger.Line("Проверка обновлений программы...");

		GitHubReleaseAsset? releaseAsset = await GetAppUpdateInfo();

		if (releaseAsset is null)
		{
			Logger.Line("Обновлений не найдено", ConsoleColor.DarkGreen);
			return;
		}

		Logger.Line("Доступно обновление, продолжить? [Y/n]", ConsoleColor.DarkYellow);

		ConsoleKey pressedKey = Console.ReadKey(intercept: true).Key;

		if (pressedKey != ConsoleKey.Enter && pressedKey != ConsoleKey.Y)
		{
			Logger.Line("Обновление отменено", ConsoleColor.DarkGreen);
			return;
		}

		using var httpClient = new HttpClient();
		byte[] updateFileBytes = await httpClient.GetByteArrayAsync(releaseAsset.BrowserDownloadUrl);

		if (updateFileBytes.Length != releaseAsset.Size)
		{
			Logger.Error($"Размер скачанного `{releaseAsset.Name}` не совпал: ожидалось {releaseAsset.Size} байт, получено {updateFileBytes.Length} байт. Обновление отменено");
			return;
		}

		string hash = Convert.ToHexStringLower(SHA256.HashData(updateFileBytes));

		if (hash != releaseAsset.Digest)
		{
			Logger.Error($"Хэш скачанного `{releaseAsset.Name}` не совпал: ожидалось `{releaseAsset.Digest}`, получено `{hash}`. Обновление отменено");
			return;
		}

		string newFilePath = Path.Combine(AppContext.BaseDirectory, "new_" + releaseAsset.Name);
		await File.WriteAllBytesAsync(newFilePath, updateFileBytes);
		Logger.Line($"Файл обновления `{releaseAsset.Name}` загружен", ConsoleColor.DarkGreen);

		Process.Start(new ProcessStartInfo(newFilePath, [ApplyUpdateArg, Environment.ProcessPath!, newFilePath]) { UseShellExecute = true });
		Environment.Exit(0);
	}

	private static async Task<GitHubReleaseAsset?> GetAppUpdateInfo()
	{
		char[] alphabet = ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z'];

		try
		{
			using var httpClient = new HttpClient();

			for (int page = 1;; page++)
			{
				string githubApiUrl = $"https://api.github.com/repos/immorrtalz/{Program.GitHubRepoName}/releases";

				httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OphelionModpackManager", Program.GetAppVersion()));
				httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
				httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2026-03-10");

				GitHubRelease[]? releases = await httpClient.GetFromJsonAsync<GitHubRelease[]>(githubApiUrl);
				if (releases is null || releases.Length == 0) return null;

				for (int i = 0; i < releases.Length; i++)
				{
					GitHubRelease release = releases[i];

					bool isStable = !release.Prerelease && !release.TagName.Substring(1).ContainsAny(alphabet);
					if (!isStable) continue;

					Version releaseVersion = Version.Parse(new string([..release.TagName.Where(c => !alphabet.Contains(c))]));
					Version currentVersion = Version.Parse(Program.GetAppVersion().Replace("v", "").TrimEnd('.'));

					if (releaseVersion > currentVersion)
					{
						GitHubReleaseAsset? releaseAsset = null;

						for (int j = 0; j < release.Assets.Length; j++)
						{
							if (release.Assets[j].Name.EndsWith(".exe"))
							{
								releaseAsset = release.Assets[j];
								break;
							}
						}

						return releaseAsset;
					}
				}

				if (releases.Length <= 5) return null;
			}
		}
		catch (Exception e)
		{
			Logger.Error(e.Message);
			return null;
		}
	}

	private static void ApplyUpdate(string oldFilePath, string newFilePath)
	{
		// The previous process may still be shutting down, so retry every 200ms for 10 times
		for (int i = 0; i < 10 && File.Exists(oldFilePath); i++)
		{
			try
			{
				if (newFilePath.StartsWith("new_") && File.Exists(oldFilePath)) // running a new exe with "new_" prefix to add "old_" prefix to old exe
				{
					File.Move(oldFilePath, "old_" + oldFilePath);
					Process.Start(new ProcessStartInfo("old_" + oldFilePath, [ApplyUpdateArg, "old_" + oldFilePath, newFilePath]) { UseShellExecute = true });
					Environment.Exit(0);
				}
				else if (oldFilePath.StartsWith("old_") && newFilePath.StartsWith("new_"))
				{
					if (newFilePath.StartsWith("new_") && File.Exists(newFilePath)) // running an old exe with "old_" prefix to remove "new_" prefix from new exe
					{
						File.Move(newFilePath, newFilePath[4..]);
						Process.Start(new ProcessStartInfo(newFilePath[4..], [ApplyUpdateArg, oldFilePath, newFilePath[4..]]));
						Environment.Exit(0);
					}
					else if (File.Exists(oldFilePath)) // running a new exe without prefix to remove old exe
						File.Delete(oldFilePath);
				}
			}
			catch (Exception) { Thread.Sleep(200); }
		}
	}
}