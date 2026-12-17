using System.Diagnostics;
using System.Security.Cryptography;

namespace OphelionModpackManager;

/* Contents of this class were generated with AI */
public class AppUpdateHelper
{
	private const string UpdateOldSuffix = ".old";
	private const string ApplyUpdateArg = "--apply-update";

	public static async Task OnStartup(string[] args)
	{
		// Elevated helper mode: swap the files and exit, no UI
		if (args.Length == 2 && args[0] == ApplyUpdateArg)
			Environment.Exit(TrySwapExecutable(args[1]) ? 0 : 1);

		CleanUpOldExecutable();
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

		string newFilePath = Path.Combine(AppContext.BaseDirectory, releaseAsset.Name);
		await File.WriteAllBytesAsync(newFilePath, updateFileBytes);
		Logger.Line($"Файл обновления `{releaseAsset.Name}` загружен", ConsoleColor.DarkGreen);

		await AppUpdateHelper.FinishUpdate(newFilePath);
	}

	private static async Task<GitHubReleaseAsset?> GetAppUpdateInfo()
	{
		char[] alphabet = ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z'];

		try
		{
			using var httpClient = new HttpClient();

			for (int page = 1;; page++)
			{
				string githubApiUrl = $"{Program.AuthorGitHub}/{Program.GitHubRepoName}/releases?per_page=5&page={page}";
				GitHubRelease[]? releases = await httpClient.GetFromJsonAsync<GitHubRelease[]>(githubApiUrl);
				if (releases is null || releases.Length == 0) return null;

				for (int i = 0; i < releases.Length; i++)
				{
					GitHubRelease release = releases[i];

					bool isStable = !release.Prerelease && !release.TagName.ContainsAny(alphabet);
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

	public static async Task FinishUpdate(string newFilePath)
	{
		if (!TrySwapExecutable(newFilePath))
		{
			try
			{
				using Process? helper = Process.Start(new ProcessStartInfo
				{
					FileName = Environment.ProcessPath,
					Arguments = $"{ApplyUpdateArg} \"{newFilePath}\"",
					UseShellExecute = true,
					Verb = "runas"
				});

				helper?.WaitForExit();

				if (helper is null || helper.ExitCode != 0)
				{
					Logger.Error("Не удалось заменить текущий файл программы. Удалите его и запустите новый самостоятельно");
					return;
				}
			}
			catch (Exception) { return; } // User declined the UAC prompt
		}

		Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
		Environment.Exit(0);
	}

	private static bool TrySwapExecutable(string newFilePath)
	{
		string currentPath = Environment.ProcessPath!;
		string oldPath = currentPath + UpdateOldSuffix;

		try
		{
			if (File.Exists(oldPath)) File.Delete(oldPath);
			File.Move(currentPath, oldPath);
			File.Move(newFilePath, currentPath);
			return true;
		}
		catch (Exception e) when (e is UnauthorizedAccessException or IOException)
		{
			try
			{
				// Roll back if only the first move went through
				if (!File.Exists(currentPath) && File.Exists(oldPath))
					File.Move(oldPath, currentPath);
			}
			catch {}

			return false;
		}
	}

	private static void CleanUpOldExecutable()
	{
		string oldPath = Environment.ProcessPath + UpdateOldSuffix;

		// The previous process may still be shutting down, so retry every 200ms for 10 times
		for (int i = 0; i < 10 && File.Exists(oldPath); i++)
		{
			try { File.Delete(oldPath); }
			catch { Thread.Sleep(200); }
		}
	}
}