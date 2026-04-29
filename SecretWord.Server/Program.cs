using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

const int Port = 5050;

var words = new[]
{
    "лев",
    "тигр",
    "жираф",
    "олівець",
    "телефон",
    "канада",
    "україна",
    "польща",
    "кавун",
    "літак"
};

var listener = new TcpListener(IPAddress.Any, Port);
listener.Start();

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine($"Сервер гри \"Секретне слово\" запущено на порту {Port}.");
Console.WriteLine("Очікую клієнтів...");

while (true)
{
    var client = await listener.AcceptTcpClientAsync();
    _ = Task.Run(() => HandleClientAsync(client));
}

async Task HandleClientAsync(TcpClient client)
{
    var remoteEndPoint = client.Client.RemoteEndPoint?.ToString() ?? "невідомий клієнт";
    Console.WriteLine($"Підключився: {remoteEndPoint}");

    await using var stream = client.GetStream();
    using var reader = new StreamReader(stream, Encoding.UTF8);
    await using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

    var game = NewGame();
    await SendStateAsync(writer, game, "Нова гра почалась. Введіть букву.");

    try
    {
        while (true)
        {
            var line = await reader.ReadLineAsync();
            if (line is null)
            {
                break;
            }

            var command = line.Trim();
            if (command.Equals("NEW", StringComparison.OrdinalIgnoreCase))
            {
                game = NewGame();
                await SendStateAsync(writer, game, "Нова гра почалась. Введіть букву.");
                continue;
            }

            if (game.IsFinished)
            {
                await SendStateAsync(writer, game, "Гру завершено. Натисніть \"Нова гра\".");
                continue;
            }

            if (!command.StartsWith("GUESS:", StringComparison.OrdinalIgnoreCase))
            {
                await SendStateAsync(writer, game, "Невідома команда.");
                continue;
            }

            var guessText = command["GUESS:".Length..].Trim().ToLowerInvariant();
            var message = guessText.Length == 1 && char.IsLetter(guessText[0])
                ? game.Guess(guessText[0])
                : "Введіть рівно одну букву.";

            await SendStateAsync(writer, game, message);
        }
    }
    catch (IOException)
    {
        Console.WriteLine($"Клієнт відключився: {remoteEndPoint}");
    }
    finally
    {
        client.Close();
    }
}

GameSession NewGame() => GameSession.Create(words[Random.Shared.Next(words.Length)]);

static Task SendStateAsync(StreamWriter writer, GameSession game, string message)
{
    var response = new GameResponse(
        game.Board,
        game.AttemptsLeft,
        game.MaxAttempts,
        game.History,
        message,
        game.IsFinished,
        game.IsWon,
        game.IsFinished ? game.SecretWord : null);

    return writer.WriteLineAsync(JsonSerializer.Serialize(response));
}

sealed class GameSession
{
    private readonly HashSet<char> _guessedLetters = [];
    private readonly List<string> _history = [];

    private GameSession(string secretWord, int maxAttempts)
    {
        SecretWord = secretWord.ToLowerInvariant();
        MaxAttempts = maxAttempts;
        AttemptsLeft = maxAttempts;
    }

    public string SecretWord { get; }

    public int MaxAttempts { get; }

    public int AttemptsLeft { get; private set; }

    public bool IsWon => SecretWord.All(_guessedLetters.Contains);

    public bool IsFinished => IsWon || AttemptsLeft <= 0;

    public IReadOnlyList<string> History => _history;

    public string Board => string.Join(" ", SecretWord.Select(letter => _guessedLetters.Contains(letter) ? letter : '_'));

    public static GameSession Create(string secretWord) => new(secretWord, maxAttempts: 7);

    public string Guess(char letter)
    {
        if (IsFinished)
        {
            return IsWon ? "Ви вже виграли!" : $"Гру завершено. Слово було: {SecretWord}";
        }

        if (!_guessedLetters.Add(letter))
        {
            _history.Add($"{letter} - вже була");
            return $"Буква \"{letter}\" вже була.";
        }

        if (SecretWord.Contains(letter))
        {
            _history.Add($"{letter} - є у слові");

            return IsWon
                ? "Ви виграли!"
                : $"Правильно! Буква \"{letter}\" є у слові.";
        }

        AttemptsLeft--;
        _history.Add($"{letter} - немає");

        return AttemptsLeft <= 0
            ? $"Спроби закінчились. Слово було: {SecretWord}"
            : $"Немає такої букви. Залишилось спроб: {AttemptsLeft}.";
    }
}

sealed record GameResponse(
    string Board,
    int AttemptsLeft,
    int MaxAttempts,
    IReadOnlyList<string> History,
    string Message,
    bool IsFinished,
    bool IsWon,
    string? SecretWord);
