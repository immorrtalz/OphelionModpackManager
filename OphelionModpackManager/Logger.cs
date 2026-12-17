namespace OphelionModpackManager;

public static class Logger
{
	public static void Line(string message = "", ConsoleColor foregroundColor = ConsoleColor.White, ConsoleColor backgroundColor = ConsoleColor.Black)
	{
		Console.ForegroundColor = foregroundColor;
		Console.BackgroundColor = backgroundColor;
		Console.WriteLine(message);
		Console.ForegroundColor = ConsoleColor.White;
		Console.BackgroundColor = ConsoleColor.Black;
	}

	public static void Error(string message = "") => Line($"[ОШИБКА] {message}", ConsoleColor.Red);
}